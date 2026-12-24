import uuid
from datetime import datetime, timedelta
from zoneinfo import ZoneInfo

from sqlalchemy import ColumnElement, and_, func, or_, select
from sqlalchemy.ext.asyncio import AsyncSession

from app.models import Company, CompanyAlias, DuplicateCandidate, HubState, Job, JobSource, JobSourceLink, ScrapingLog, SourceSyncHistory, utcnow
from app.schemas.api import CompanyOut, CompanyRow, DayCount, JobOut, JobSourceOut, JobState, JobSummary, LogRow, SourceCount, Stats, SyncRow
from app.services.ingestion import with_details
from app.utils.text import fold

TURKEY = ZoneInfo("Europe/Istanbul")


def like(value: str) -> str:
    return "%" + value.replace("\\", "\\\\").replace("%", "\\%").replace("_", "\\_") + "%"


def state_of(job: Job) -> JobState:
    if job.merged_into_id:
        return "merged"
    if job.deleted_at:
        return "deleted"
    if job.is_hidden:
        return "hidden"
    return "active" if job.is_active else "closed"


def _common(job: Job) -> dict[str, object]:
    links = sorted(job.links, key=lambda x: (x.id != job.primary_link_id, not x.is_active, -x.source.priority))
    names = (
        "id",
        "revision",
        "merged_into_id",
        "title",
        "location",
        "city",
        "district",
        "in_turkey",
        "employment_type",
        "work_model",
        "seniority",
        "published_at",
        "first_seen_at",
        "last_seen_at",
    )
    return {name: getattr(job, name) for name in names} | {
        "state": state_of(job),
        "company": CompanyOut.model_validate(job.company) if job.company else None,
        "sources": [
            JobSourceOut(
                link_id=x.id,
                code=x.source.code,
                name=x.source.name,
                url=x.url,
                external_id=x.external_id,
                is_active=x.is_active,
                is_primary=x.id == job.primary_link_id,
                published_at=x.published_at,
                last_seen_at=x.last_seen_at,
            )
            for x in links
        ],
    }


def to_summary(job: Job) -> JobSummary:
    return JobSummary.model_validate(_common(job))


def to_out(job: Job) -> JobOut:
    names = (
        "description",
        "salary_min",
        "salary_max",
        "currency",
        "salary_text",
        "experience_months",
        "education_level",
        "sector",
        "category_hint",
        "expires_at",
        "is_verified",
    )
    return JobOut.model_validate(_common(job) | {name: getattr(job, name) for name in names} | {"skills": [s.name for s in job.skills]})


async def epoch(session: AsyncSession) -> uuid.UUID:
    return (await session.execute(select(HubState.epoch))).scalar_one()


async def changes(session: AsyncSession, cursor: int, limit: int) -> tuple[list[Job], bool]:
    rows = list(await session.scalars(with_details(select(Job).where(Job.revision > cursor).order_by(Job.revision).limit(limit + 1))))
    return rows[:limit], len(rows) > limit


async def search(
    session: AsyncSession, *, q: str | None, source: str | None, state: JobState | None, city: str | None, page: int, size: int
) -> tuple[list[Job], int]:
    where: list[ColumnElement[bool]] = []
    if q:
        company = Job.company_id.in_(select(Company.id).where(Company.name.ilike(like(q))))
        where.append(or_(Job.title.ilike(like(q)), Job.title_key.like(like(fold(q))), company))
    if source:
        where.append(Job.id.in_(select(JobSourceLink.job_id).join(JobSource).where(JobSource.code == source)))
    if city:
        where.append(Job.city == city)
    visible = and_(Job.merged_into_id.is_(None), Job.deleted_at.is_(None))
    where.append(
        {
            "active": Job.is_active,
            "closed": and_(visible, ~Job.is_active, ~Job.is_hidden),
            "hidden": and_(visible, Job.is_hidden),
            "deleted": Job.deleted_at.is_not(None),
            "merged": Job.merged_into_id.is_not(None),
            None: visible,
        }[state]
    )
    total = await session.scalar(select(func.count()).select_from(Job).where(*where)) or 0
    query = select(Job).where(*where).order_by(Job.published_at.desc(), Job.id).offset((page - 1) * size).limit(size)
    return list(await session.scalars(with_details(query))), total


async def duplicates(session: AsyncSession, status: str, page: int, size: int) -> tuple[list[tuple[DuplicateCandidate, Job, Job]], int]:
    where = DuplicateCandidate.status == status
    total = await session.scalar(select(func.count()).select_from(DuplicateCandidate).where(where)) or 0
    rows = list(
        await session.scalars(
            select(DuplicateCandidate).where(where).order_by(DuplicateCandidate.score.desc(), DuplicateCandidate.id).offset((page - 1) * size).limit(size)
        )
    )
    ids = {i for r in rows for i in (r.job_a_id, r.job_b_id)}
    jobs = {j.id: j for j in await session.scalars(with_details(select(Job).where(Job.id.in_(ids))))}
    return [(r, jobs[r.job_a_id], jobs[r.job_b_id]) for r in rows], total


async def companies(session: AsyncSession, q: str | None, page: int, size: int) -> tuple[list[CompanyRow], int]:
    where = []
    if q:
        where.append(or_(Company.name.ilike(like(q)), Company.id.in_(select(CompanyAlias.company_id).where(CompanyAlias.key.like(like(fold(q)))))))
    total = await session.scalar(select(func.count()).select_from(Company).where(*where)) or 0
    active = func.count(Job.id).filter(Job.is_active)
    rows = await session.execute(
        select(Company, active, func.count(Job.id))
        .outerjoin(Job, and_(Job.company_id == Company.id, Job.merged_into_id.is_(None)))
        .where(*where)
        .group_by(Company.id)
        .order_by(active.desc(), Company.name)
        .offset((page - 1) * size)
        .limit(size)
    )
    return [CompanyRow(id=c.id, name=c.name, logo_url=c.logo_url, is_verified=c.is_verified, active_jobs=a, total_jobs=t) for c, a, t in rows], total


async def history(session: AsyncSession, source: str | None, status: str | None, page: int, size: int) -> tuple[list[SyncRow], int]:
    where = [c for c in (JobSource.code == source if source else None, SourceSyncHistory.status == status if status else None) if c is not None]
    base = select(SourceSyncHistory, JobSource.code, JobSource.name).join(JobSource).where(*where)
    total = await session.scalar(select(func.count()).select_from(base.subquery())) or 0
    rows = await session.execute(base.order_by(SourceSyncHistory.started_at.desc()).offset((page - 1) * size).limit(size))
    fields = [f for f in SyncRow.model_fields if not f.startswith("source_")]
    return [SyncRow(source_code=code, source_name=name, **{f: getattr(h, f) for f in fields}) for h, code, name in rows], total


async def logs(session: AsyncSession, source: str | None, level: str | None, sync_id: uuid.UUID | None, page: int, size: int) -> tuple[list[LogRow], int]:
    checks = (JobSource.code == source if source else None, ScrapingLog.level == level if level else None, ScrapingLog.sync_id == sync_id if sync_id else None)
    base = select(ScrapingLog, JobSource.code, JobSource.name).join(JobSource).where(*(c for c in checks if c is not None))
    total = await session.scalar(select(func.count()).select_from(base.subquery())) or 0
    rows = await session.execute(base.order_by(ScrapingLog.id.desc()).offset((page - 1) * size).limit(size))
    fields = [f for f in LogRow.model_fields if not f.startswith("source_")]
    return [LogRow(source_code=code, source_name=name, **{f: getattr(x, f) for f in fields}) for x, code, name in rows], total


def _today() -> datetime:
    return datetime.now(TURKEY).replace(hour=0, minute=0, second=0, microsecond=0)


async def active_by_source(session: AsyncSession) -> dict[uuid.UUID, tuple[int, int]]:
    rows = await session.execute(
        select(JobSourceLink.source_id, func.count(), func.count().filter(JobSourceLink.first_seen_at >= _today()))
        .join(Job, Job.id == JobSourceLink.job_id)
        .where(JobSourceLink.is_active, Job.is_active)
        .group_by(JobSourceLink.source_id)
    )
    return {source_id: (active, new) for source_id, active, new in rows}


async def stats(session: AsyncSession) -> Stats:
    today = _today()
    visible = and_(Job.merged_into_id.is_(None), Job.deleted_at.is_(None))
    total, active, new = (
        await session.execute(select(func.count(), func.count().filter(Job.is_active), func.count().filter(Job.first_seen_at >= today)).where(visible))
    ).one()
    multi = (
        select(JobSourceLink.job_id).where(JobSourceLink.is_active).group_by(JobSourceLink.job_id).having(func.count(JobSourceLink.source_id.distinct()) > 1)
    )
    day = func.to_char(func.timezone("Europe/Istanbul", Job.first_seen_at), "YYYY-MM-DD")
    daily = dict((await session.execute(select(day, func.count()).where(visible, Job.first_seen_at >= today - timedelta(days=13)).group_by(day))).all())
    counts = await active_by_source(session)
    sources = await session.scalars(select(JobSource).order_by(JobSource.name))
    per_source = [SourceCount(code=s.code, name=s.name, active_jobs=counts[s.id][0], new_today=counts[s.id][1]) for s in sources if s.id in counts]
    days = [(today - timedelta(days=n)).strftime("%Y-%m-%d") for n in range(13, -1, -1)]

    async def count(model: type, *where: ColumnElement[bool]) -> int:
        return await session.scalar(select(func.count()).select_from(model).where(*where)) or 0

    return Stats(
        total_jobs=total,
        active_jobs=active,
        new_today=new,
        multi_source_jobs=await session.scalar(select(func.count()).select_from(multi.subquery())) or 0,
        pending_duplicates=await count(DuplicateCandidate, DuplicateCandidate.status == "pending"),
        errors_last_24h=await count(ScrapingLog, ScrapingLog.level == "error", ScrapingLog.created_at >= utcnow() - timedelta(days=1)),
        companies=await count(Company),
        sources=sorted(per_source, key=lambda s: -s.active_jobs),
        daily=[DayCount(day=d, created=daily.get(d, 0)) for d in days],
    )
