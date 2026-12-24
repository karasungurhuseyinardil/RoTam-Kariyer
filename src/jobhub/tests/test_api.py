from datetime import UTC, datetime, timedelta

import httpx
import pytest
from sqlalchemy import func, select, text

from app.integrations.http import Fetcher
from app.models import Job, JobSource, JobSourceLink, utcnow
from app.services import sync

TEXT = "Ekibimize katılacak, Python ve PostgreSQL ile servis geliştirecek, testlerini yazacak bir mühendis arıyoruz. Bulut deneyimi artıdır."


def item(number: int, **values) -> dict:
    return {
        "externalId": str(number),
        "url": f"https://rotam-web.onrender.com/ilan/{number}",
        "title": "Backend Developer",
        "company": "Örnek Yazılım A.Ş.",
        "description": TEXT,
        "location": "Kadıköy, İstanbul",
        "publishedAt": "2026-12-20T10:00:00Z",
        **values,
    }


async def push(api, jobs, code="isveren", complete=False, started=None):
    return await api("POST", f"/sources/{code}/jobs", {"jobs": jobs, "startedAt": (started or datetime.now(UTC)).isoformat(), "complete": complete})


async def add_platform(api, code="platform", host="platform.com"):
    body = {"code": code, "name": "Platform", "adapter": "push", "allowedHosts": [host], "priority": 40}
    assert (await api("POST", "/sources", body)).status_code == 201


async def test_unsigned_and_forged_requests_are_refused(api):
    assert (await api.http.get("/internal/v1/stats")).status_code == 401
    assert (await api("GET", "/stats", key="x" * 40)).status_code == 401
    assert (await api("GET", "/stats", stamp="1000000000")).status_code == 401
    assert (await api("GET", "/jobs?page=2", signed="/internal/v1/jobs?page=1")).status_code == 401
    assert (await api("GET", "/stats", nonce="a" * 32)).status_code == 200
    assert (await api("GET", "/stats", nonce="a" * 32)).status_code == 401


async def test_health(api):
    assert (await api.http.get("/health/ready")).json() == {"status": "ready"}


async def test_push_is_idempotent(api):
    assert (await push(api, [item(1), item(2, title="Muhasebe Uzmanı")])).json()["created"] == 2
    before = (await api("GET", "/jobs/changes")).json()
    assert (await push(api, [item(1), item(2, title="Muhasebe Uzmanı")])).json()["unchanged"] == 2
    after = (await api("GET", f"/jobs/changes?cursor={before['cursor']}")).json()
    assert len(before["items"]) == 2 and after["items"] == []


async def test_same_job_from_two_sources_is_one_listing(api):
    await add_platform(api)
    await push(api, [item(1)])
    result = await push(api, [item(5, url="https://platform.com/5", company="ÖRNEK YAZILIM", location="İstanbul")], "platform")
    assert result.json()["merged"] == 1
    [job] = (await api("GET", "/jobs")).json()["items"]
    assert [s["code"] for s in job["sources"]] == ["isveren", "platform"]
    assert job["sources"][0]["isPrimary"] and job["district"] == "Kadıköy"

    split = (await api("POST", f"/links/{job['sources'][1]['linkId']}/split")).json()
    assert split["id"] != job["id"]
    assert (await api("GET", "/jobs")).json()["total"] == 2
    await push(api, [item(5, url="https://platform.com/5", company="ÖRNEK YAZILIM", location="İstanbul", title="Backend Developer Python")], "platform")
    assert (await api("GET", "/jobs")).json()["total"] == 2


async def test_one_source_closing_keeps_the_job_open(api):
    await add_platform(api)
    await push(api, [item(1)])
    await push(api, [item(5, url="https://platform.com/5")], "platform")
    assert (await push(api, [], "platform", complete=True)).json()["deactivated"] == 1
    [job] = (await api("GET", "/jobs?state=active")).json()["items"]
    assert [s["isActive"] for s in job["sources"]] == [True, False]
    await push(api, [], complete=True)
    assert (await api("GET", "/jobs?state=active")).json()["total"] == 0
    assert (await api("GET", "/jobs?state=closed")).json()["total"] == 1


async def test_deleted_job_never_returns(api):
    await add_platform(api)
    await push(api, [item(1)])
    [job] = (await api("GET", "/jobs")).json()["items"]
    assert (await api("DELETE", f"/jobs/{job['id']}")).status_code == 204
    await push(api, [item(1, title="Backend Developer II")])
    await push(api, [item(1)])
    await push(api, [item(5, url="https://platform.com/5")], "platform")
    assert (await api("GET", "/jobs")).json()["total"] == 0
    assert (await api("GET", f"/jobs/{job['id']}")).json()["state"] == "deleted"


async def test_hide_and_show(api):
    await push(api, [item(1)])
    [job] = (await api("GET", "/jobs")).json()["items"]
    assert (await api("PATCH", f"/jobs/{job['id']}", {"isHidden": True})).json()["state"] == "hidden"
    assert (await api("PATCH", f"/jobs/{job['id']}", {"isHidden": False})).json()["state"] == "active"


async def test_review_queue_merge_and_reject(api):
    await add_platform(api)
    await push(api, [item(1), item(2, title="Muhasebe Uzmanı")])
    await push(
        api,
        [
            item(5, url="https://platform.com/5", title="Backend Software Developer", description="kısa"),
            item(6, url="https://platform.com/6", title="Kıdemli Muhasebe Uzmanı x", description="kısa"),
        ],
        "platform",
    )
    pending = (await api("GET", "/duplicates")).json()
    pair = next(d for d in pending["items"] if "Backend" in d["jobA"]["title"])
    keep = pair["jobA"]["id"]
    assert (await api("POST", f"/duplicates/{pair['id']}/merge", {"keepId": keep})).status_code == 200
    assert (await api("GET", f"/jobs/{pair['jobB']['id']}")).json()["mergedIntoId"] == keep
    assert (await api("POST", f"/duplicates/{pair['id']}/reject")).status_code == 409


async def test_company_edit_and_merge_reach_the_change_feed(api):
    await push(api, [item(1), item(2, company="Ornek Teknoloji", title="Satış Danışmanı")])
    rows = {c["name"]: c["id"] for c in (await api("GET", "/companies")).json()["items"]}
    cursor = (await api("GET", "/jobs/changes")).json()["cursor"]
    keep = rows["Örnek Yazılım A.Ş."]
    assert (await api("PATCH", f"/companies/{keep}", {"name": "Örnek", "isVerified": True})).json()["isVerified"]
    assert (await api("POST", f"/companies/{rows['Ornek Teknoloji']}/merge", {"keepId": keep})).status_code == 204
    changed = (await api("GET", f"/jobs/changes?cursor={cursor}")).json()["items"]
    assert {c["company"]["name"] for c in changed} == {"Örnek"} and len(changed) == 2 and all(c["isVerified"] for c in changed)
    await push(api, [item(3, company="Ornek Teknoloji", title="Kasiyer")])
    assert (await api("GET", "/companies")).json()["total"] == 1


async def test_unavailable_sources_cannot_be_enabled(api):
    for code in ("kariyer-net", "linkedin", "remotive", "jooble-tr"):
        if code != "jooble-tr":
            assert (await api("PATCH", f"/sources/{code}", {"isEnabled": True})).status_code == 409
        assert (await api("POST", f"/sources/{code}/sync")).status_code == 409
    assert (await api("POST", "/sources/yok/sync")).status_code == 404


async def test_source_settings_are_validated(api):
    assert (await api("PATCH", "/sources/lever-tr", {"config": {"companies": {"../x": "X"}}})).status_code == 422
    assert (await api("PATCH", "/sources/lever-tr", {"config": {"token": "x"}})).status_code == 422
    assert (await api("PATCH", "/sources/lever-tr", {"config": {"companies": {"acme": "Acme"}}, "intervalMinutes": 60})).json()["intervalMinutes"] == 60
    assert (await api("PATCH", "/sources/iskur", {"config": {"fresh_pages": 0}})).status_code == 422
    assert (await api("PATCH", "/sources/iskur", {"config": {"fresh_pages": 30, "archive_pages": 90}})).status_code == 200
    assert (await api("PATCH", "/sources/hrpeak-tr", {"config": {"companies": {"tei.hrpeak.com": "TEI"}}})).status_code == 200
    bad = {"code": "k", "name": "Kariyer", "adapter": "career_page", "allowedHosts": ["k.com"], "config": {"urls": ["https://baska.com/"]}}
    assert (await api("POST", "/sources", bad)).status_code == 422
    assert (await api("POST", "/sources", {**bad, "allowedHosts": ["localhost"]})).status_code == 422


def lever(jobs, status=200) -> Fetcher:
    def handle(_):
        return httpx.Response(
            status,
            json=[
                {
                    "id": str(i),
                    "text": f"Uzman {i}",
                    "hostedUrl": f"https://jobs.lever.co/a/{i}",
                    "country": "TR",
                    "categories": {"location": "Istanbul"},
                    "createdAt": 1766000000000,
                }
                for i in jobs
            ],
        )

    return Fetcher("test", min_interval=0, transport=httpx.MockTransport(handle))


async def only_lever(db):
    await db.execute(text('UPDATE jobhub.job_sources SET config=\'{"companies": {"a": "Acme"}}\' WHERE code=\'lever-tr\''))
    await db.commit()


async def test_sync_records_history_and_closes_missing_jobs(api, db):
    await only_lever(db)
    assert await sync.sync_source("lever-tr", "manual", lever(range(3))) == "succeeded"
    assert await sync.sync_source("lever-tr", "manual", lever(range(2))) == "succeeded"
    history = (await api("GET", "/sync-history?source=lever-tr")).json()["items"]
    assert [(h["fetched"], h["created"], h["unchanged"], h["deactivated"]) for h in history] == [(2, 0, 2, 1), (3, 3, 0, 0)]
    stats = (await api("GET", "/stats")).json()
    assert (stats["activeJobs"], stats["newToday"], stats["errorsLast24h"], stats["daily"][-1]["created"]) == (2, 3, 0, 3)


async def test_failing_source_keeps_its_jobs_and_reports_the_error(api, db):
    await only_lever(db)
    await sync.sync_source("lever-tr", "manual", lever(range(3)))
    assert await sync.sync_source("lever-tr", "manual", lever([], 403)) == "failed"
    source = next(s for s in (await api("GET", "/sources")).json() if s["code"] == "lever-tr")
    assert source["activeJobs"] == 3 and "403" in source["lastError"] and source["lastSuccessAt"] and not source["isRunning"]
    assert (await api("GET", "/logs?level=error")).json()["total"] == 1


async def test_suddenly_empty_list_is_not_trusted(api, db):
    await only_lever(db)
    await sync.sync_source("lever-tr", "manual", lever(range(12)))
    await sync.sync_source("lever-tr", "manual", lever([]))
    assert (await api("GET", "/jobs?state=active")).json()["total"] == 12
    assert (await api("GET", "/logs?level=warning")).json()["items"][0]["code"] == "suspicious_empty"


async def test_running_source_cannot_start_twice(db):
    await sync.claim("lever-tr", "manual")
    with pytest.raises(sync.SyncBusyError):
        await sync.claim("lever-tr", "schedule")


async def test_old_and_expired_links_close(api, db):
    await push(api, [item(1), item(2, title="Kasiyer", expiresAt=(utcnow() + timedelta(days=1)).isoformat())])
    await db.execute(text("UPDATE jobhub.job_source_links SET expires_at = now() - interval '1 hour' WHERE external_id='2'"))
    await db.execute(text("UPDATE jobhub.job_source_links SET last_seen_at = now() - interval '20 days' WHERE external_id='1'"))
    await db.commit()
    assert await sync.close_expired() == 2
    assert await db.scalar(select(func.count()).select_from(Job).where(Job.is_active)) == 0
    assert await db.scalar(select(func.count()).select_from(JobSourceLink)) == 2


async def test_heartbeat_lists_active_jobs(api):
    await push(api, [item(1)])
    beat = (await api("GET", "/jobs/heartbeat")).json()
    assert len(beat["items"]) == 1 and beat["epoch"] == (await api("GET", "/jobs/changes")).json()["epoch"]


async def test_seeding_keeps_admin_changes(db):
    await db.execute(text("UPDATE jobhub.job_sources SET is_enabled=false, name='Yeni' WHERE code='lever-tr'"))
    await db.commit()
    await sync.ensure_sources()
    source = await db.scalar(select(JobSource).where(JobSource.code == "lever-tr"))
    assert not source.is_enabled and source.name == "Yeni"


async def test_disabling_a_source_closes_only_its_own_jobs(api):
    await add_platform(api)
    await push(api, [item(1), item(2, title="Muhasebe Uzmanı")])
    await push(api, [item(5, url="https://platform.com/5")], "platform")
    assert (await api("PATCH", "/sources/isveren", {"isEnabled": False})).status_code == 200
    items = (await api("GET", "/jobs/changes")).json()["items"]
    assert {i["title"]: i["state"] for i in items} == {"Backend Developer": "active", "Muhasebe Uzmanı": "closed"}
    assert (await push(api, [item(1)])).status_code == 409
    assert (await api("PATCH", "/sources/isveren", {"isEnabled": True})).status_code == 200
    assert (await push(api, [item(2, title="Muhasebe Uzmanı")])).status_code == 200
    assert (await api("GET", "/stats")).json()["activeJobs"] == 2


async def test_cleanup_drops_only_long_closed_jobs(api, db):
    await push(api, [item(i, title=t) for i, t in enumerate(("Açık", "Yeni kapanan", "Eski kapanan", "Gizlenen"), 1)])
    await db.execute(text("UPDATE jobhub.jobs SET last_seen_at = now() - interval '40 days' WHERE title <> 'Yeni kapanan'"))
    await db.execute(text("UPDATE jobhub.jobs SET is_active = false WHERE title <> 'Açık'"))
    await db.execute(text("UPDATE jobhub.jobs SET is_hidden = true WHERE title = 'Gizlenen'"))
    await db.commit()
    await sync.cleanup()
    assert set(await db.scalars(select(Job.title))) == {"Açık", "Yeni kapanan", "Gizlenen"}
    assert await db.scalar(select(func.count()).select_from(JobSourceLink)) == 3
