"""Kaynak eşitleme motoru: her kaynak ayrı çalışır, birinin hatası diğerlerini durdurmaz."""

import asyncio
import logging
import uuid
from collections import Counter
from collections.abc import Sequence
from datetime import datetime, timedelta

from sqlalchemy import delete, func, or_, select, update
from sqlalchemy.dialects.postgresql import insert
from sqlalchemy.orm import aliased

from app.core.config import get_settings
from app.core.db import get_sessionmaker, lock_writes
from app.integrations.base import FetchResult, JobSourceAdapter
from app.integrations.http import Fetcher, FetchError
from app.integrations.registry import SEEDS, build_adapter
from app.models import Job, JobSource, JobSourceLink, ScrapingLog, SourceSyncHistory, utcnow
from app.schemas.job import NormalizedJob, RawJob
from app.services.ingestion import close_links, content_hash, save_job, touch_seen, touch_unchanged

logger = logging.getLogger("jobhub.sync")
RUN_LIMIT = timedelta(minutes=30)
BATCH = 50
# Dolu bir liste birden boşalırsa kaynak arızası olabilir; ilanlar hemen kapatılmaz.
SUSPICIOUS_EMPTY = 10


class SyncBusyError(Exception):
    pass


class SourceUnavailableError(Exception):
    pass


def _log(source_id: uuid.UUID, sync_id: uuid.UUID | None, level: str, code: str, message: str) -> ScrapingLog:
    return ScrapingLog(source_id=source_id, sync_id=sync_id, level=level, code=code[:40], message=message[:500])


async def ensure_sources() -> None:
    """Koddaki kaynaklardan veritabanında olmayanları ekler; var olanların panel ayarlarına dokunmaz."""
    rows = [
        {
            "id": uuid.uuid4(),
            "code": s.code,
            "name": s.name,
            "adapter": s.adapter,
            "allowed_hosts": s.hosts,
            "config": s.config,
            "is_enabled": s.enabled,
            "interval_minutes": s.interval_minutes,
            "priority": s.priority,
            "stale_after_days": s.stale_after_days,
            "cursor": 0,
            "consecutive_failures": 0,
            "created_at": utcnow(),
        }
        for s in SEEDS
    ]
    async with get_sessionmaker()() as session, session.begin():
        query = insert(JobSource).values(rows)
        # Alan adları güvenlik sınırıdır ve kodda tutulur; diğer ayarlar panele aittir.
        await session.execute(query.on_conflict_do_update(index_elements=["code"], set_={"allowed_hosts": query.excluded.allowed_hosts}))


async def claim(code: str, trigger: str) -> tuple[JobSource, uuid.UUID]:
    """Kaynağı tek çalıştırmaya ayırır. Yarım kalan (30 dakikayı aşan) çalıştırma devralınır."""
    now = utcnow()
    async with get_sessionmaker()() as session, session.begin():
        source = await session.scalar(select(JobSource).where(JobSource.code == code).with_for_update())
        if source is None:
            raise LookupError(code)
        status = build_adapter(source).get_source_status()
        if not source.is_enabled or status.access != "active":
            raise SourceUnavailableError(status.note if status.access != "active" else "Kaynak kapalı.")
        if source.running_since and source.running_since > now - RUN_LIMIT:
            raise SyncBusyError(code)
        await session.execute(
            update(SourceSyncHistory)
            .where(SourceSyncHistory.source_id == source.id, SourceSyncHistory.status == "running")
            .values(status="failed", finished_at=now, error="Servis yeniden başladığı için yarıda kaldı.")
        )
        source.running_since = now
        history = SourceSyncHistory(source_id=source.id, trigger=trigger, started_at=now)
        session.add(history)
        await session.flush()
        return source, history.id


def prepare(adapter: JobSourceAdapter, raws: Sequence[RawJob], now: datetime) -> tuple[list[tuple[NormalizedJob, str]], Counter[str]]:
    """Dönüştürür ve doğrular. Bozuk tek ilan bütün eşitlemeyi düşürmez."""
    prepared: dict[str, tuple[NormalizedJob, str]] = {}
    rejected: Counter[str] = Counter()
    for raw in raws:
        try:
            job = adapter.normalize_job(raw, now)
        except (ValueError, ArithmeticError, TypeError):
            rejected["ilan alanları okunamadı"] += 1
            continue
        problems = adapter.validate_job(job, now)
        if problems:
            rejected[problems[0]] += 1
            continue
        prepared[job.external_id] = (job, content_hash(job, dated=raw.published_at is not None and not raw.published_estimated))
    return list(prepared.values()), rejected


async def store(source: JobSource, items: list[tuple[NormalizedJob, str]], now: datetime) -> tuple[Counter[str], int]:
    counts: Counter[str] = Counter()
    failed = 0
    maker = get_sessionmaker()
    async with maker() as session, session.begin():
        await lock_writes(session)
        same = await touch_unchanged(session, source, items, now)
    counts["unchanged"] = len(same)
    pending = [x for x in items if x[0].external_id not in same]
    for start in range(0, len(pending), BATCH):
        async with maker() as session, session.begin():
            await lock_writes(session)
            for job, digest in pending[start : start + BATCH]:
                try:
                    async with session.begin_nested():
                        outcome = await save_job(session, source, job, digest, now)
                except Exception:
                    logger.exception("ilan kaydedilemedi source=%s external_id=%s", source.code, job.external_id)
                    failed += 1
                    continue
                counts[outcome] += 1
    return counts, failed


async def known_links(source: JobSource) -> dict[str, datetime]:
    """Kaynağın etkin ilanları ve son görülme zamanları."""
    async with get_sessionmaker()() as session:
        rows = await session.execute(
            select(JobSourceLink.external_id, JobSourceLink.last_seen_at).where(JobSourceLink.source_id == source.id, JobSourceLink.is_active)
        )
        return {external_id: seen for external_id, seen in rows}


async def touch_links(source: JobSource, external_ids: set[str], now: datetime) -> int:
    if not external_ids:
        return 0
    async with get_sessionmaker()() as session, session.begin():
        await lock_writes(session)
        return await touch_seen(session, source, external_ids, now)


async def close_missing(source: JobSource, scope: str, seen_since: datetime) -> tuple[int, bool]:
    """Eksiksiz okunan kapsamda bu çalıştırmada görülmeyen ilanları kapatır. (kapatılan, şüpheli)"""
    in_scope = (JobSourceLink.source_id == source.id) & (JobSourceLink.scope == scope)
    async with get_sessionmaker()() as session, session.begin():
        await lock_writes(session)
        query = select(func.count(), func.count().filter(JobSourceLink.last_seen_at >= seen_since)).where(in_scope, JobSourceLink.is_active)
        active, seen = (await session.execute(query)).one()
        if seen == 0 and active >= SUSPICIOUS_EMPTY:
            return 0, True
        return await close_links(session, in_scope & (JobSourceLink.last_seen_at < seen_since), utcnow()), False


async def close_expired() -> int:
    """Süresi geçen ve kaynağında uzun süredir görülmeyen bağlantıları kapatır."""
    now = utcnow()
    closed = 0
    async with get_sessionmaker()() as session, session.begin():
        await lock_writes(session)
        closed += await close_links(session, JobSourceLink.expires_at <= now, now)
        for source in (await session.scalars(select(JobSource))).all():
            limit = now - timedelta(days=source.stale_after_days)
            closed += await close_links(session, (JobSourceLink.source_id == source.id) & (JobSourceLink.last_seen_at < limit), now)
    return closed


async def _finish(
    source: JobSource, sync_id: uuid.UUID, values: dict[str, object], logs: list[ScrapingLog], error: FetchError | None, cursor: int | None = None
) -> None:
    now = utcnow()
    async with get_sessionmaker()() as session, session.begin():
        session.add_all(logs)
        await session.execute(update(SourceSyncHistory).where(SourceSyncHistory.id == sync_id).values(finished_at=now, **values))
        row = await session.get(JobSource, source.id, with_for_update=True)
        if row is None:
            return
        row.running_since = None
        if error is None:
            row.last_success_at, row.last_error, row.consecutive_failures = now, None, 0
            row.cursor = cursor if cursor is not None else (row.cursor + 1) % 1_000_000
            row.next_sync_at = now + timedelta(minutes=row.interval_minutes)
        else:
            row.last_failure_at, row.last_error = now, str(error)[:500]
            row.consecutive_failures += 1
            retryable = error.code in ("network", "http_error", "timeout", "dns", "internal")
            wait = min(row.interval_minutes, 30 * 2 ** min(row.consecutive_failures - 1, 6)) if retryable else row.interval_minutes
            row.next_sync_at = now + timedelta(minutes=wait)


async def run_claimed(source: JobSource, sync_id: uuid.UUID, http: Fetcher | None = None) -> str:
    started = utcnow()
    logs: list[ScrapingLog] = []
    values: dict[str, object] = {"status": "failed"}
    error: FetchError | None = None
    cursor: int | None = None
    try:
        adapter = build_adapter(source)
        if adapter.needs_known:
            adapter = build_adapter(source, await known_links(source))
        async with asyncio.timeout((RUN_LIMIT - timedelta(minutes=5)).total_seconds()):
            if http is None:
                async with Fetcher(get_settings().user_agent) as own:
                    result: FetchResult = await adapter.fetch_jobs(own)
            else:
                result = await adapter.fetch_jobs(http)
            items, rejected = prepare(adapter, result.jobs, started)
            kept = await touch_links(source, result.unchanged_ids, started)
            counts, failed = await store(source, items, started)
            cursor = result.cursor
            closed = 0
            for scope in sorted(result.complete_scopes) if not failed else []:
                count, suspicious = await close_missing(source, scope, started)
                closed += count
                if suspicious:
                    logs.append(_log(source.id, sync_id, "warning", "suspicious_empty", f"{scope or source.code}: liste boş geldi; mevcut ilanlar korunuyor."))
        logs += [_log(source.id, sync_id, "warning", p.code, str(p)) for p in result.problems[:50]]
        logs += [_log(source.id, sync_id, "info", "rejected", f"{n} ilan alınmadı: {reason}.") for reason, n in rejected.items()]
        if failed:
            logs.append(_log(source.id, sync_id, "error", "store_failed", f"{failed} ilan kaydedilemedi."))
        values = {
            "status": "partial" if result.problems or failed else "succeeded",
            "fetched": len(result.jobs) + kept,
            "created": counts["created"],
            "updated": counts["updated"],
            "unchanged": counts["unchanged"] + kept,
            "merged": counts["merged"],
            "rejected": sum(rejected.values()) + failed,
            "deactivated": closed,
        }
    except FetchError as exc:
        error = exc
    except TimeoutError:
        error = FetchError("timeout", "Eşitleme süre sınırını aştı.")
    except Exception as exc:
        logger.exception("eşitleme başarısız source=%s", source.code)
        error = FetchError("internal", f"Beklenmeyen hata ({type(exc).__name__}). Ayrıntı servis kayıtlarında.")
    if error is not None:
        values = {"status": "failed", "error": str(error)[:500]}
        logs.append(_log(source.id, sync_id, "error", error.code, str(error)))
    await _finish(source, sync_id, values, logs, error, cursor)
    logger.info("eşitleme bitti source=%s %s", source.code, {k: v for k, v in values.items() if k != "error"})
    return str(values["status"])


async def sync_source(code: str, trigger: str, http: Fetcher | None = None) -> str:
    source, sync_id = await claim(code, trigger)
    return await run_claimed(source, sync_id, http)


async def due_sources() -> list[str]:
    now = utcnow()
    async with get_sessionmaker()() as session:
        rows = await session.scalars(
            select(JobSource)
            .where(
                JobSource.is_enabled,
                or_(JobSource.next_sync_at.is_(None), JobSource.next_sync_at <= now),
                or_(JobSource.running_since.is_(None), JobSource.running_since < now - RUN_LIMIT),
            )
            .order_by(JobSource.next_sync_at.nulls_first(), JobSource.priority.desc())
        )
        return [s.code for s in rows if build_adapter(s).get_source_status().access == "active"]


async def sync_due(trigger: str = "schedule") -> list[str]:
    codes = await due_sources()
    gate = asyncio.Semaphore(get_settings().max_parallel_sources)

    async def run(code: str) -> None:
        async with gate:
            try:
                await sync_source(code, trigger)
            except (SyncBusyError, SourceUnavailableError, LookupError):
                logger.info("atlandı source=%s", code)

    await asyncio.gather(*(run(code) for code in codes))
    return codes


async def push_jobs(code: str, raws: list[RawJob], started_at: datetime, complete: bool) -> dict[str, int]:
    """RoTam API'sinin gönderdiği ilanlar. complete, startedAt'ten beri gönderilmeyenlerin kapandığı anlamına gelir."""
    async with get_sessionmaker()() as session:
        source = await session.scalar(select(JobSource).where(JobSource.code == code))
    if source is None:
        raise LookupError(code)
    adapter = build_adapter(source)
    if adapter.get_source_status().access != "push" or not source.is_enabled:
        raise SourceUnavailableError("Bu kaynak gönderim kabul etmiyor.")
    now = utcnow()
    items, rejected = prepare(adapter, [r.model_copy(update={"scope": ""}) for r in raws], now)
    counts, failed = await store(source, items, now)
    closed = 0
    if complete and not failed:
        closed, _ = await close_missing(source, "", min(started_at, now))
    async with get_sessionmaker()() as session, session.begin():
        await session.execute(update(JobSource).where(JobSource.id == source.id).values(last_success_at=now, last_error=None))
        session.add_all([_log(source.id, None, "info", "rejected", f"{n} ilan alınmadı: {reason}.") for reason, n in rejected.items()])
    return {**{k: counts[k] for k in ("created", "updated", "unchanged", "merged")}, "rejected": sum(rejected.values()) + failed, "deactivated": closed}


async def cleanup() -> None:
    """Eski kayıtları ve uzun süre önce kapanan ilanları siler.

    Favori ve başvurular RoTam API'sindeki kopyaya bağlıdır; o kopya orada korunur. Yöneticinin gizlediği veya sildiği
    ilan, kaynaktan yeniden gelmesin diye burada kalır.
    """
    now, settings = utcnow(), get_settings()
    async with get_sessionmaker()() as session, session.begin():
        await lock_writes(session)
        child = aliased(Job)
        await session.execute(
            delete(Job).where(
                Job.is_active.is_(False),
                Job.is_hidden.is_(False),
                Job.deleted_at.is_(None),
                Job.last_seen_at < now - timedelta(days=settings.closed_retention_days),
                ~select(child.id).where(child.merged_into_id == Job.id).exists(),
            )
        )
        await session.execute(delete(ScrapingLog).where(ScrapingLog.created_at < now - timedelta(days=settings.log_retention_days)))
        await session.execute(delete(SourceSyncHistory).where(SourceSyncHistory.started_at < now - timedelta(days=settings.history_retention_days)))
