import json
from datetime import UTC, datetime

import httpx
import pytest

from app.integrations import registry
from app.integrations.base import JobSourceAdapter, SourceConfig
from app.integrations.feeds import CareerPageAdapter, KariyerNetAdapter, RssAdapter, parse_job_xml
from app.integrations.http import Fetcher, FetchError, RobotsRules
from app.integrations.open_apis import JobicyAdapter, JoobleAdapter, RemotiveAdapter

NOW = datetime(2026, 12, 24, tzinfo=UTC)


def fetcher(routes: dict[str, object]) -> Fetcher:
    def handle(request: httpx.Request) -> httpx.Response:
        answer = routes.get(str(request.url).split("?")[0])
        if answer is None:
            return httpx.Response(404)
        if isinstance(answer, int):
            return httpx.Response(answer, headers={"retry-after": "0"})
        return httpx.Response(200, content=answer) if isinstance(answer, str | bytes) else httpx.Response(200, json=answer)

    return Fetcher("RoTamKariyerBot/1.0", min_interval=0, transport=httpx.MockTransport(handle))


def make(kind: str, hosts: list[str], **config) -> JobSourceAdapter:
    return registry.ADAPTERS[kind](SourceConfig("test", hosts, config))


ATS = {
    "smartrecruiters": (
        {
            "https://api.smartrecruiters.com/v1/companies/acme/postings": {"content": [{"id": "7"}]},
            "https://api.smartrecruiters.com/v1/companies/acme/postings/7": {
                "id": "7",
                "name": "Mühendis",
                "postingUrl": "https://x.com/7",
                "releasedDate": "2026-12-01T00:00:00.000Z",
                "location": {"city": "İstanbul", "country": "tr", "hybrid": True},
                "typeOfEmployment": {"label": "Full-time"},
                "jobAd": {"sections": {"jobDescription": {"text": "<p>Görev</p>"}}},
            },
        },
        "7",
        "hybrid",
    ),
    "lever": (
        {
            "https://api.lever.co/v0/postings/acme": [
                {
                    "id": "7",
                    "text": "Mühendis",
                    "hostedUrl": "https://x.com/7",
                    "country": "TR",
                    "workplaceType": "remote",
                    "categories": {"location": "Istanbul"},
                    "description": "a",
                },
                {"id": "8", "text": "Engineer", "hostedUrl": "https://x.com/8", "country": "US", "categories": {"location": "Austin"}},
            ]
        },
        "7",
        "remote",
    ),
    "greenhouse": (
        {
            "https://boards-api.greenhouse.io/v1/boards/acme/jobs": {
                "jobs": [{"id": 7, "location": {"name": "Istanbul, Turkey"}}, {"id": 8, "location": {"name": "Paris"}}]
            },
            "https://boards-api.greenhouse.io/v1/boards/acme/jobs/7": {
                "id": 7,
                "title": "Mühendis",
                "location": {"name": "Istanbul, Turkey"},
                "content": "&lt;p&gt;Görev&lt;/p&gt;",
            },
        },
        "acme-7",
        None,
    ),
    "ashby": (
        {
            "https://api.ashbyhq.com/posting-api/job-board/acme": {
                "jobs": [
                    {"id": "7", "title": "Mühendis", "jobUrl": "https://x.com/7", "location": "Istanbul", "workplaceType": "OnSite"},
                    {"id": "8", "title": "Gizli", "jobUrl": "https://x.com/8", "location": "Istanbul", "isListed": False},
                ]
            }
        },
        "7",
        "onsite",
    ),
    "workable": (
        {
            "https://apply.workable.com/api/v1/widget/accounts/acme": {
                "name": "Acme",
                "jobs": [
                    {
                        "shortcode": "7",
                        "title": "Mühendis",
                        "url": "https://x.com/7",
                        "locations": [{"city": "Istanbul", "countryCode": "TR"}],
                        "telecommuting": True,
                    },
                    {"shortcode": "8", "title": "Engineer", "url": "https://x.com/8", "locations": [{"city": "Athens", "countryCode": "GR"}]},
                ],
            }
        },
        "7",
        "remote",
    ),
    "recruitee": (
        {
            "https://acme.recruitee.com/api/offers/": {
                "offers": [{"id": 7, "title": "Mühendis", "careers_url": "https://x.com/7", "city": "Istanbul", "country_code": "TR", "hybrid": True}]
            }
        },
        "7",
        "hybrid",
    ),
}


@pytest.mark.parametrize("kind", ATS)
async def test_ats_keeps_only_turkey_jobs(kind):
    routes, external_id, model = ATS[kind]
    adapter = make(kind, ["x.com", "job-boards.greenhouse.io"], companies={"acme": "Acme"})
    async with fetcher(routes) as http:
        result = await adapter.fetch_jobs(http)
    assert [j.external_id for j in result.jobs] == [external_id]
    assert result.complete_scopes == {"acme"}
    job = adapter.normalize_job(result.jobs[0], NOW)
    assert (job.title, job.company, job.city, job.work_model) == ("Mühendis", "Acme", "İstanbul", model)
    assert adapter.validate_job(job, NOW) == []


async def test_one_broken_company_does_not_stop_the_others():
    routes = {"https://api.lever.co/v0/postings/iyi": []}
    async with fetcher(routes) as http:
        result = await make("lever", ["x.com"], companies={"yok": "Yok", "iyi": "İyi"}).fetch_jobs(http)
    assert result.complete_scopes == {"iyi"}
    assert [p.code for p in result.problems] == ["not_found"]


async def test_jobs_with_foreign_links_are_rejected():
    routes, *_ = ATS["ashby"]
    adapter = make("ashby", ["jobs.ashbyhq.com"], companies={"acme": "Acme"})
    async with fetcher(routes) as http:
        result = await adapter.fetch_jobs(http)
    assert adapter.validate_job(adapter.normalize_job(result.jobs[0], NOW), NOW)


async def test_jobicy():
    payload = {
        "jobs": [
            {
                "id": 5,
                "jobTitle": "Dev",
                "url": "https://jobicy.com/5",
                "companyName": "Acme",
                "jobGeo": "Anywhere",
                "salaryMin": 12000,
                "salaryCurrency": "USD",
            }
        ]
    }
    async with fetcher({"https://jobicy.com/api/v2/remote-jobs": payload}) as http:
        adapter = JobicyAdapter(SourceConfig("jobicy", ["jobicy.com"], {}))
        job = adapter.normalize_job((await adapter.fetch_jobs(http)).jobs[0], NOW)
    assert (job.work_model, job.salary_min, job.in_turkey) == ("remote", 1000, False)


def test_sources_without_access_are_reported_honestly():
    assert RemotiveAdapter(SourceConfig("remotive", [], {})).get_source_status().access == "blocked_by_terms"
    assert JoobleAdapter(SourceConfig("jooble-tr", [], {})).get_source_status().access == "not_configured"
    for seed in registry.SEEDS:
        status = registry.ADAPTERS[seed.adapter](SourceConfig(seed.code, seed.hosts, seed.config)).get_source_status()
        if not status.ready:
            assert status.note and status.alternative, seed.code


async def test_partner_source_sends_nothing_until_configured(monkeypatch):
    adapter = KariyerNetAdapter(SourceConfig("kariyer-net", ["www.kariyer.net"], {}))
    async with fetcher({}) as http:
        with pytest.raises(FetchError, match="yapılandırılmadı"):
            await adapter.fetch_jobs(http)
    monkeypatch.setenv("JOBHUB_PARTNER_KARIYER_NET_FEED_URL", "https://feed.kariyer.net/rotam.xml")
    assert adapter.get_source_status().ready
    feed = "<source><job><title>Muhasebeci</title><url>https://www.kariyer.net/is-ilani/1</url><referencenumber>1</referencenumber><company>Acme</company><city>Ankara</city><country>TR</country></job></source>"
    async with fetcher({"https://feed.kariyer.net/rotam.xml": feed}) as http:
        result = await adapter.fetch_jobs(http)
    job = adapter.normalize_job(result.jobs[0], NOW)
    assert (job.title, job.city, job.company) == ("Muhasebeci", "Ankara", "Acme") and adapter.validate_job(job, NOW) == []


def test_xml_with_entities_is_refused():
    with pytest.raises(FetchError):
        parse_job_xml('<!DOCTYPE x [<!ENTITY a "b">]><source><job><title>&a;</title></job></source>')


POSTING = {
    "@context": "https://schema.org",
    "@type": "JobPosting",
    "title": "Kasiyer",
    "identifier": {"value": "9"},
    "hiringOrganization": {"name": "Market"},
    "jobLocation": {"address": {"addressLocality": "Bornova", "addressRegion": "İzmir", "addressCountry": "TR"}},
    "employmentType": "PART_TIME",
    "datePosted": "2026-12-20",
}


async def test_career_page_follows_listed_pages():
    index = json.dumps(
        {"@type": "ItemList", "itemListElement": [{"@type": "ListItem", "url": "https://k.com/is/9"}, {"@type": "ListItem", "url": "https://k.com/gizli/1"}]}
    )
    page = '<script type="application/ld+json">%s</script>'
    routes = {
        "https://k.com/robots.txt": "User-agent: *\nDisallow: /gizli/",
        "https://k.com/kariyer": page % index,
        "https://k.com/is/9": page % json.dumps(POSTING),
    }
    adapter = CareerPageAdapter(SourceConfig("k", ["k.com"], {"urls": ["https://k.com/kariyer"]}))
    async with fetcher(routes) as http:
        result = await adapter.fetch_jobs(http)
    job = adapter.normalize_job(result.jobs[0], NOW)
    assert (job.external_id, job.city, job.district, job.employment_type, job.url) == ("9", "İzmir", "Bornova", "part_time", "https://k.com/is/9")
    assert [p.code for p in result.problems] == ["robots_denied"] and not result.complete_scopes


async def test_bot_check_pages_are_not_bypassed():
    async with fetcher({"https://k.com/robots.txt": "", "https://k.com/": "<title>Just a moment...</title>"}) as http:
        with pytest.raises(FetchError) as error:
            await http.crawl("https://k.com/")
    assert error.value.code == "bot_protection"


async def test_page_with_a_contact_form_is_not_a_bot_check():
    async with fetcher({"https://acme.com/jobs": "İlan metni <script>$('#g-recaptcha-response').val()</script>"}) as http:
        assert "İlan metni" in await http.crawl("https://acme.com/jobs")


async def test_unreadable_robots_means_no_crawl():
    async with fetcher({"https://k.com/robots.txt": 503}) as http:
        with pytest.raises(FetchError) as error:
            await http.crawl("https://k.com/")
    assert error.value.code == "robots_unavailable"


def test_rss():
    feed = "<rss><channel><item><title>Garson</title><link>https://k.com/1</link><guid>1</guid><pubDate>Wed, 23 Dec 2026 10:00:00 +0300</pubDate></item></channel></rss>"
    [job] = RssAdapter.parse(feed, {"company": "Otel", "location": "Antalya"})
    assert (job.title, job.company, job.published_at) == ("Garson", "Otel", datetime(2026, 12, 23, 7, tzinfo=UTC))


def test_robots_rules():
    rules = RobotsRules("User-agent: *\nDisallow: /a\nAllow: /a/b\nDisallow: /*.pdf$\n\nUser-agent: kotu\nDisallow: /", "RoTamKariyerBot/1.0")
    assert [rules.allows(p) for p in ("/", "/a", "/a/b", "/x.pdf", "/x.pdf?y")] == [True, False, True, False, True]
    assert not RobotsRules("User-agent: RoTamKariyerBot\nDisallow: /", "RoTamKariyerBot/1.0").allows("/x")


@pytest.mark.parametrize(("status", "code"), [(403, "forbidden"), (429, "rate_limited"), (500, "http_error"), (302, "http_error")])
async def test_http_errors_are_classified(status, code):
    async with fetcher({"https://k.com/x": status}) as http:
        with pytest.raises(FetchError) as error:
            await http.json("https://k.com/x")
    assert error.value.code == code


async def test_private_addresses_are_refused():
    async with Fetcher("x") as http:
        with pytest.raises(FetchError) as error:
            await http.json("https://localhost/")
    assert error.value.code in ("invalid_url", "dns")
