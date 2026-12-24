"""Normalize edilmiş ilanları kaydeder, kopyaları tek ilanda birleştirir ve değişiklik imlecini ilerletir."""

import uuid
from collections.abc import Iterable, Sequence
from datetime import datetime
from typing import Any

from sqlalchemy import Select, func, or_, select, text, update
from sqlalchemy.dialects.postgresql import insert
from sqlalchemy.ext.asyncio import AsyncSession
from sqlalchemy.orm import selectinload

from app.core.db import SCHEMA
from app.models import Company, CompanyAlias, DuplicateCandidate, Job, JobSource, JobSourceLink, Skill, utcnow
from app.schemas.job import NormalizedJob
from app.services.dedupe import Fingerprint, Match, compare
from app.services.normalization import company_key, title_key
from app.utils.text import fold, short_hash, url_key

_OPTIONAL = ("employment_type", "work_model", "seniority", "experience_months", "education_level", "sector", "category_hint")


def content_hash(job: NormalizedJob, *, dated: bool) -> str:
    # Kaynak tarih vermiyorsa yayın tarihi "şimdi" olur; her eşitlemede değişmiş görünmesin.
    return short_hash(job.model_dump_json(exclude=None if dated else {"published_at"}))


def with_details(query: Select[tuple[Job]]) -> Select[tuple[Job]]:
    return query.options(selectinload(Job.links).selectinload(JobSourceLink.source), selectinload(Job.company), selectinload(Job.skills)).execution_options(
        populate_existing=True
    )


async def next_revision(session: AsyncSession) -> int:
    return int((await session.execute(text(f"SELECT nextval('{SCHEMA}.job_revision')"))).scalar_one())


async def resolve_company(session: AsyncSession, name: str | None, logo: str | None) -> Company | None:
    key = company_key(name)
    if key is None or name is None:
        return None
    company = await session.scalar(select(Company).join(CompanyAlias).where(CompanyAlias.key == key))
    if company is None:
        company = Company(name=name, logo_url=logo)
        session.add(company)
        await session.flush()
        session.add(CompanyAlias(key=key, company_id=company.id))
        await session.flush()
    elif logo and not company.logo_url:
        company.logo_url = logo
    return company


async def resolve_skills(session: AsyncSession, names: Iterable[str]) -> list[Skill]:
    wanted = {fold(n)[:100]: n[:100] for n in names if n.strip()}
    if not wanted:
        return []
    await session.execute(insert(Skill).values([{"slug": s, "name": n} for s, n in wanted.items()]).on_conflict_do_nothing(index_elements=["slug"]))
    return list(await session.scalars(select(Skill).where(Skill.slug.in_(wanted)).order_by(Skill.name)))


def fingerprint(job: Job) -> Fingerprint:
    return Fingerprint(
        company_id=job.company_id,
        company_key=company_key(job.company.name) if job.company else None,
        title_key=job.title_key,
        city=job.city,
        district=job.district,
        in_turkey=job.in_turkey,
        work_model=job.work_model,
        seniority=job.seniority,
        employment_type=job.employment_type,
        description=job.description,
        published_at=job.published_at,
        url_keys=frozenset(link.url_key for link in job.links),
    )


async def rebuild(session: AsyncSession, job: Job, now: datetime, *, force: bool = False) -> bool:
    """İlanın görünen içeriğini etkin bağlantılardan yeniden kurar. Değişiklik varsa revizyonu ilerletir."""
    live = [x for x in job.links if x.is_active and not (x.expires_at and x.expires_at <= now)]
    live.sort(key=lambda x: (x.source.priority, len(x.payload["description"]), str(x.id)), reverse=True)
    if live:
        items = [NormalizedJob.model_validate(x.payload) for x in live]
        best = items[0]
        job.primary_link_id = live[0].id
        job.title, job.title_key = best.title, title_key(best.title)
        job.description = best.description if len(best.description) >= 300 else max((i.description for i in items), key=len)
        placed = next((i for i in items if i.city), best)
        job.location, job.city, job.district, job.in_turkey = placed.location, placed.city, placed.district, placed.in_turkey
        for name in _OPTIONAL:
            setattr(job, name, next((v for v in (getattr(i, name) for i in items) if v is not None), None))
        paid = next((i for i in items if i.salary_min is not None or i.salary_max is not None), None)
        job.salary_min, job.salary_max = (paid.salary_min, paid.salary_max) if paid else (None, None)
        job.currency = paid.currency if paid else None
        job.salary_text = (paid or best).salary_text
        job.published_at = min(x.published_at for x in live)
        expiries = [x.expires_at for x in live]
        job.expires_at = None if None in expiries else max(e for e in expiries if e)
        company = None
        for item in items:
            company = company or await resolve_company(session, item.company, item.company_logo)
        if company is not None and (job.company_id is None or company.id != job.company_id):
            job.company_id, job.company = company.id, company
        skills = await resolve_skills(session, dict.fromkeys(s for i in items for s in i.skills))
        if {s.id for s in skills} != {s.id for s in job.skills}:
            job.skills, force = skills, True
    job.is_verified = bool(job.company and job.company.is_verified)
    job.is_active = bool(live) and not job.is_hidden and job.deleted_at is None and job.merged_into_id is None
    if not force and not session.is_modified(job):
        return False
    job.revision = await next_revision(session)
    await session.flush()
    return True


async def load_job(session: AsyncSession, job_id: uuid.UUID) -> Job | None:
    await session.flush()
    return await session.scalar(with_details(select(Job).where(Job.id == job_id)))


async def find_match(session: AsyncSession, probe: Fingerprint, source_id: uuid.UUID) -> tuple[Job | None, list[tuple[Job, Match]]]:
    """Otomatik birleştirilecek ilan ve incelemeye gidecek adaylar."""
    same_url = select(JobSourceLink.job_id).where(JobSourceLink.url_key.in_(probe.url_keys))
    conditions = [Job.id.in_(same_url)]
    if probe.company_id:
        conditions.append(Job.company_id == probe.company_id)
    if probe.city:
        conditions.append((Job.title_key == probe.title_key) & (Job.city == probe.city))
    # Aynı kaynak kendi içinde ayrı kimlik verdiyse ayrı ilandır; yalnızca bağlantısı aynıysa eşleşir.
    from_same_source = select(JobSourceLink.job_id).where(JobSourceLink.source_id == source_id, JobSourceLink.is_active)
    query = (
        select(Job)
        .where(
            Job.merged_into_id.is_(None),
            or_(*conditions),
            or_(Job.id.in_(same_url), Job.id.not_in(from_same_source)),
            # Yöneticinin sildiği veya gizlediği ilan başka kaynaktan geri gelmesin diye onlar da adaydır.
            or_(Job.is_active, Job.is_hidden, Job.deleted_at.is_not(None), Job.id.in_(same_url)),
        )
        .order_by((Job.title_key == probe.title_key).desc(), Job.published_at.desc())
        .limit(60)
    )
    found = [(job, compare(probe, fingerprint(job))) for job in await session.scalars(with_details(query))]
    found.sort(key=lambda x: x[1].score, reverse=True)
    best = next((job for job, match in found if match.auto), None)
    return best, [] if best else [x for x in found if x[1].review][:3]


async def add_candidate(session: AsyncSession, a: uuid.UUID, b: uuid.UUID, match: Match, status: str = "pending") -> None:
    first, second = sorted((a, b))
    row = {"id": uuid.uuid4(), "job_a_id": first, "job_b_id": second, "score": match.score, "reasons": match.reasons, "status": status, "created_at": utcnow()}
    await session.execute(insert(DuplicateCandidate).values(row).on_conflict_do_nothing(index_elements=["job_a_id", "job_b_id"]))


def _apply(link: JobSourceLink, item: NormalizedJob, digest: str, now: datetime) -> None:
    link.scope, link.url, link.url_key = item.scope, item.url, url_key(item.url)
    link.payload, link.content_hash = item.model_dump(mode="json"), digest
    link.published_at, link.expires_at, link.last_seen_at, link.is_active = item.published_at, item.expires_at, now, True


async def touch_unchanged(session: AsyncSession, source: JobSource, items: Sequence[tuple[NormalizedJob, str]], now: datetime) -> set[str]:
    """İçeriği değişmeyen etkin ilanlarda yalnızca son görülme zamanını topluca günceller."""
    known: dict[str, str] = {}
    rows = await session.execute(
        select(JobSourceLink.external_id, JobSourceLink.content_hash).where(JobSourceLink.source_id == source.id, JobSourceLink.is_active)
    )
    for external_id, digest in rows:
        known[external_id] = digest
    same = {item.external_id for item, digest in items if known.get(item.external_id) == digest}
    if same:
        await touch_seen(session, source, same, now)
    return same


async def touch_seen(session: AsyncSession, source: JobSource, external_ids: set[str], now: datetime) -> int:
    job_ids = (
        await session.scalars(
            update(JobSourceLink)
            .where(JobSourceLink.source_id == source.id, JobSourceLink.is_active, JobSourceLink.external_id.in_(external_ids))
            .values(last_seen_at=now)
            .returning(JobSourceLink.job_id)
        )
    ).all()
    await session.execute(update(Job).where(Job.id.in_(set(job_ids))).values(last_seen_at=now))
    return len(job_ids)


async def save_job(session: AsyncSession, source: JobSource, item: NormalizedJob, digest: str, now: datetime) -> str:
    """Tek ilanı kaydeder. Dönüş: created, updated veya merged."""
    link = await session.scalar(select(JobSourceLink).where(JobSourceLink.source_id == source.id, JobSourceLink.external_id == item.external_id))
    if link is not None:
        before = (link.url, link.is_active)
        if link.is_active and link.payload.get("published_at"):
            # Tarih vermeyen kaynakta ilk görülen tarih korunur.
            item = item.model_copy(update={"published_at": min(item.published_at, link.published_at)})
        _apply(link, item, digest, now)
        job = await load_job(session, link.job_id)
        assert job is not None  # noqa: S101 - yabancı anahtar garantisi
        job.last_seen_at = now
        await rebuild(session, job, now, force=before != (link.url, True))
        return "updated"

    company = await resolve_company(session, item.company, item.company_logo)
    probe = Fingerprint(
        company_id=company.id if company else None,
        company_key=company_key(item.company),
        title_key=title_key(item.title),
        city=item.city,
        district=item.district,
        in_turkey=item.in_turkey,
        work_model=item.work_model,
        seniority=item.seniority,
        employment_type=item.employment_type,
        description=item.description,
        published_at=item.published_at,
        url_keys=frozenset({url_key(item.url)}),
    )
    target, candidates = await find_match(session, probe, source.id)
    merged = target is not None
    if target is None:
        target = Job(
            title=item.title,
            title_key=title_key(item.title),
            description=item.description,
            location=item.location,
            company_id=company.id if company else None,
            published_at=item.published_at,
            first_seen_at=now,
        )
        session.add(target)
        await session.flush()
    link = JobSourceLink(job_id=target.id, source_id=source.id, external_id=item.external_id, first_seen_at=now)
    _apply(link, item, digest, now)
    session.add(link)
    job = await load_job(session, target.id)
    assert job is not None  # noqa: S101
    job.last_seen_at = now
    await rebuild(session, job, now, force=True)
    for other, match in candidates:
        await add_candidate(session, job.id, other.id, match)
    return "merged" if merged else "created"


async def close_links(session: AsyncSession, condition: Any, now: datetime) -> int:
    """Koşula uyan bağlantıları kapatır; başka etkin kaynağı kalmayan ilan yayından kalkar."""
    job_ids = list(
        (await session.scalars(update(JobSourceLink).where(JobSourceLink.is_active, condition).values(is_active=False).returning(JobSourceLink.job_id))).all()
    )
    unique = list(dict.fromkeys(job_ids))
    for start in range(0, len(unique), 100):
        for job in await session.scalars(with_details(select(Job).where(Job.id.in_(unique[start : start + 100])))):
            await rebuild(session, job, now, force=True)
    return len(job_ids)


async def merge_jobs(session: AsyncSession, keep_id: uuid.UUID, drop_id: uuid.UUID, now: datetime) -> Job:
    keep, drop = await load_job(session, keep_id), await load_job(session, drop_id)
    if keep is None or drop is None or keep.id == drop.id or keep.merged_into_id or drop.merged_into_id:
        raise ValueError("Birleştirilecek ilanlar bulunamadı veya zaten birleştirilmiş.")
    await session.execute(update(JobSourceLink).where(JobSourceLink.job_id == drop.id).values(job_id=keep.id))
    await session.execute(update(Job).where(Job.merged_into_id == drop.id).values(merged_into_id=keep.id))
    drop.merged_into_id, drop.is_active, drop.revision = keep.id, False, await next_revision(session)
    await session.execute(
        update(DuplicateCandidate)
        .where(DuplicateCandidate.status == "pending", or_(DuplicateCandidate.job_a_id == drop.id, DuplicateCandidate.job_b_id == drop.id))
        .values(status="merged", reviewed_at=now)
    )
    session.expire_all()
    merged = await load_job(session, keep_id)
    assert merged is not None  # noqa: S101
    await rebuild(session, merged, now, force=True)
    return merged


async def split_link(session: AsyncSession, link_id: uuid.UUID, now: datetime) -> Job:
    """Yanlış birleştirilen kaynağı ayrı ilana çıkarır ve çifti bir daha önermez."""
    link = await session.get(JobSourceLink, link_id)
    count = await session.scalar(select(func.count()).select_from(JobSourceLink).where(JobSourceLink.job_id == link.job_id)) if link else 0
    if link is None or (count or 0) < 2:
        raise ValueError("Ayrılacak ikinci kaynak yok.")
    item, original_id = NormalizedJob.model_validate(link.payload), link.job_id
    created = Job(
        title=item.title,
        title_key=title_key(item.title),
        description=item.description,
        location=item.location,
        published_at=link.published_at,
        first_seen_at=link.first_seen_at,
        last_seen_at=link.last_seen_at,
    )
    session.add(created)
    await session.flush()
    created_id = created.id
    link.job_id = created_id
    await session.flush()
    session.expire_all()
    for job_id in (original_id, created_id):
        job = await load_job(session, job_id)
        assert job is not None  # noqa: S101
        await rebuild(session, job, now, force=True)
    first, second = sorted((original_id, created_id))
    values = {
        "id": uuid.uuid4(),
        "job_a_id": first,
        "job_b_id": second,
        "score": 0.0,
        "reasons": {"split": 1},
        "status": "rejected",
        "created_at": now,
        "reviewed_at": now,
    }
    await session.execute(insert(DuplicateCandidate).values(values).on_conflict_do_nothing(index_elements=["job_a_id", "job_b_id"]))
    result = await load_job(session, created_id)
    assert result is not None  # noqa: S101
    return result


async def merge_companies(session: AsyncSession, keep_id: uuid.UUID, drop_id: uuid.UUID, now: datetime) -> int:
    keep, drop = await session.get(Company, keep_id), await session.get(Company, drop_id)
    if keep is None or drop is None or keep is drop:
        raise ValueError("Birleştirilecek şirketler bulunamadı.")
    keep.logo_url = keep.logo_url or drop.logo_url
    await session.execute(update(CompanyAlias).where(CompanyAlias.company_id == drop.id).values(company_id=keep.id))
    ids = list((await session.scalars(update(Job).where(Job.company_id == drop.id).values(company_id=keep.id).returning(Job.id))).all())
    await session.flush()
    await session.delete(drop)
    await session.flush()
    await bump_company(session, keep_id, now)
    return len(ids)


async def bump_company(session: AsyncSession, company_id: uuid.UUID, now: datetime) -> None:
    await session.flush()
    session.expire_all()
    for job in await session.scalars(with_details(select(Job).where(Job.company_id == company_id, Job.merged_into_id.is_(None)))):
        await rebuild(session, job, now, force=True)
