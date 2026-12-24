import asyncio
import re
from typing import Annotated, Any

from fastapi import APIRouter, Depends, HTTPException
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.core.db import get_session, lock_writes
from app.integrations.registry import build_adapter
from app.models import JobSource, JobSourceLink, utcnow
from app.repositories import jobs as repo
from app.schemas.api import PushRequest, PushResult, SourceCreate, SourceOut, SourcePatch
from app.services import ingestion, sync
from app.utils.text import is_allowed_url

router = APIRouter(tags=["Kaynaklar"])
Session = Annotated[AsyncSession, Depends(get_session)]
_HOST = re.compile(r"^(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}$")
_COMPANY_ID = re.compile(r"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")
_background: set[asyncio.Task[Any]] = set()


def to_out(source: JobSource, active: int = 0) -> SourceOut:
    status = build_adapter(source).get_source_status()
    fields = {name: getattr(source, name) for name in SourceOut.model_fields if hasattr(source, name)}
    return SourceOut(
        **fields,
        access_status=status.access,
        access_note=status.note,
        alternative=status.alternative,
        is_running=source.running_since is not None,
        active_jobs=active,
    )


def _check_config(adapter: str, config: dict[str, Any], hosts: list[str]) -> dict[str, Any]:
    """Yalnızca bilinen anahtarlar kabul edilir; adresler kaynağın kendi alan adında olmalıdır."""
    allowed = {"career_page": {"urls", "company"}, "rss": {"urls", "company", "location", "in_turkey"}, "remotive": {"license_confirmed"}}.get(adapter)
    if allowed is None:
        allowed = (
            {"companies"} if adapter in ("smartrecruiters", "lever", "greenhouse", "ashby", "workable", "recruitee", "hrpeak", "successfactors") else set()
        )
    if adapter == "iskur":
        allowed = {"fresh_pages", "archive_pages"}
        if any(not isinstance(v, int) or isinstance(v, bool) or not 1 <= v <= 300 for v in config.values()):
            raise HTTPException(422, "Sayfa sayıları 1 ile 300 arasında olmalıdır.")
    if unknown := set(config) - allowed:
        raise HTTPException(422, f"Bilinmeyen ayar: {', '.join(sorted(unknown))}.")
    urls = config.get("urls", [])
    if not isinstance(urls, list) or len(urls) > 20 or not all(isinstance(u, str) and is_allowed_url(u, hosts) for u in urls):
        raise HTTPException(422, "Adresler HTTPS olmalı ve kaynağın izinli alan adlarıyla eşleşmeli.")
    companies = config.get("companies", {})
    if (
        not isinstance(companies, dict)
        or len(companies) > 200
        or not all(_COMPANY_ID.match(k) and isinstance(v, str) and 0 < len(v.strip()) <= 250 for k, v in companies.items())
    ):
        raise HTTPException(422, "Şirket listesi kimlik=ad biçiminde olmalı.")
    if any(not isinstance(config[k], str) or len(config[k]) > 250 for k in ("company", "location") if k in config):
        raise HTTPException(422, "Şirket ve konum metin olmalı.")
    if any(not isinstance(config[k], bool) for k in ("in_turkey", "license_confirmed") if k in config):
        raise HTTPException(422, "Ayar değeri doğru/yanlış olmalı.")
    return config


@router.get("/sources", response_model=list[SourceOut])
async def list_sources(session: Session) -> list[SourceOut]:
    counts = await repo.active_by_source(session)
    rows = await session.scalars(select(JobSource).order_by(JobSource.priority.desc(), JobSource.name))
    return [to_out(s, counts.get(s.id, (0, 0))[0]) for s in rows]


@router.post("/sources", response_model=SourceOut, status_code=201)
async def create_source(body: SourceCreate, session: Session) -> SourceOut:
    hosts = [h.strip().lower() for h in body.allowed_hosts]
    if not all(_HOST.match(h) for h in hosts):
        raise HTTPException(422, "Alan adları 'kariyer.ornek.com' biçiminde olmalı.")
    if await session.scalar(select(JobSource.id).where(JobSource.code == body.code)):
        raise HTTPException(409, "Bu kodla bir kaynak zaten var.")
    config = _check_config(body.adapter, body.config, hosts)
    if body.adapter != "push" and not config.get("urls"):
        raise HTTPException(422, "En az bir adres girilmeli.")
    source = JobSource(
        code=body.code,
        name=body.name.strip(),
        adapter=body.adapter,
        allowed_hosts=hosts,
        config=config,
        is_enabled=True,
        interval_minutes=body.interval_minutes,
        priority=body.priority,
    )
    session.add(source)
    await session.commit()
    return to_out(source)


@router.patch("/sources/{code}", response_model=SourceOut)
async def patch_source(code: str, body: SourcePatch, session: Session) -> SourceOut:
    source = await session.scalar(select(JobSource).where(JobSource.code == code).with_for_update())
    if source is None:
        raise HTTPException(404, "Kaynak bulunamadı.")
    values = body.model_dump(exclude_none=True)
    if "config" in values:
        _check_config(source.adapter, values["config"], source.allowed_hosts)
    turned_on = values.get("is_enabled") is True and not source.is_enabled
    turned_off = values.get("is_enabled") is False and source.is_enabled
    for name, value in values.items():
        setattr(source, name, value)
    status = build_adapter(source).get_source_status()
    if turned_on:
        if not status.ready:
            raise HTTPException(409, f"Kaynak açılamaz: {status.note}")
        source.next_sync_at = None
    elif turned_off:
        # Kapatılan kaynağın ilanları yayından kalkar; başka kaynağı olan ilan o kaynakla açık kalır.
        await lock_writes(session)
        await ingestion.close_links(session, JobSourceLink.source_id == source.id, utcnow())
    await session.commit()
    return to_out(source)


@router.post("/sources/{code}/sync", status_code=202)
async def sync_now(code: str) -> dict[str, str]:
    """Eşitlemeyi arka planda başlatır; sonuç sync-history içinde görünür."""
    try:
        source, sync_id = await sync.claim(code, "manual")
    except LookupError as exc:
        raise HTTPException(404, "Kaynak bulunamadı.") from exc
    except sync.SyncBusyError as exc:
        raise HTTPException(409, "Bu kaynak şu anda eşitleniyor.") from exc
    except sync.SourceUnavailableError as exc:
        raise HTTPException(409, f"Kaynak eşitlenemez: {exc}") from exc
    task = asyncio.create_task(sync.run_claimed(source, sync_id))
    _background.add(task)
    task.add_done_callback(_background.discard)
    return {"syncId": str(sync_id)}


@router.post("/sync/due", status_code=202)
async def sync_due_now() -> dict[str, list[str]]:
    """Zamanı gelen kaynakları başlatır. Servis uyuyorsa RoTam API'si uyandırmak için kullanır."""
    codes = await sync.due_sources()
    if codes and not _background:
        task = asyncio.create_task(sync.sync_due())
        _background.add(task)
        task.add_done_callback(_background.discard)
    return {"sources": codes}


@router.post("/sources/{code}/jobs", response_model=PushResult)
async def push(code: str, body: PushRequest) -> PushResult:
    if body.started_at.tzinfo is None:
        raise HTTPException(422, "startedAt saat dilimi içermeli.")
    try:
        return PushResult(**await sync.push_jobs(code, [j.raw() for j in body.jobs], body.started_at, body.complete))
    except LookupError as exc:
        raise HTTPException(404, "Kaynak bulunamadı.") from exc
    except sync.SourceUnavailableError as exc:
        raise HTTPException(409, str(exc)) from exc
