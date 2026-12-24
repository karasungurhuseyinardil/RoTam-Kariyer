import uuid
from typing import Annotated, Literal

from fastapi import APIRouter, Depends, HTTPException, Query
from sqlalchemy import select
from sqlalchemy.ext.asyncio import AsyncSession

from app.core.db import get_session, lock_writes
from app.models import Company, DuplicateCandidate, Job, utcnow
from app.repositories import jobs as repo
from app.schemas.api import (
    CompanyOut,
    CompanyPatch,
    CompanyRow,
    DuplicateOut,
    Heartbeat,
    HeartbeatItem,
    JobChanges,
    JobOut,
    JobPatch,
    JobState,
    JobSummary,
    LogRow,
    MergeRequest,
    Page,
    Stats,
    SyncRow,
)
from app.services import ingestion

router = APIRouter()
Session = Annotated[AsyncSession, Depends(get_session)]
PageNo = Annotated[int, Query(ge=1, le=100_000)]
PageSize = Annotated[int, Query(alias="pageSize", ge=1, le=100)]


@router.get("/jobs", response_model=Page[JobSummary], tags=["İlanlar"])
async def list_jobs(
    session: Session,
    q: Annotated[str | None, Query(max_length=120)] = None,
    source: str | None = None,
    state: JobState | None = None,
    city: str | None = None,
    page: PageNo = 1,
    page_size: PageSize = 20,
) -> Page[JobSummary]:
    rows, total = await repo.search(session, q=q, source=source, state=state, city=city, page=page, size=page_size)
    return Page(items=[repo.to_summary(j) for j in rows], total=total, page=page, page_size=page_size)


@router.get("/jobs/changes", response_model=JobChanges, tags=["Eşitleme"])
async def job_changes(session: Session, cursor: Annotated[int, Query(ge=0)] = 0, limit: Annotated[int, Query(ge=1, le=500)] = 200) -> JobChanges:
    """İmleçten sonra değişen ilanlar. epoch değiştiyse tüketici imleci sıfırlamalıdır."""
    rows, more = await repo.changes(session, cursor, limit)
    return JobChanges(epoch=await repo.epoch(session), cursor=rows[-1].revision if rows else cursor, has_more=more, items=[repo.to_out(j) for j in rows])


@router.get("/jobs/heartbeat", response_model=Heartbeat, tags=["Eşitleme"])
async def heartbeat(session: Session) -> Heartbeat:
    """Bütün etkin ilanların kimliği, revizyonu ve son görülme zamanı."""
    rows = await session.execute(select(Job.id, Job.revision, Job.last_seen_at).where(Job.is_active))
    return Heartbeat(epoch=await repo.epoch(session), items=[HeartbeatItem(id=i, revision=r, last_seen_at=s) for i, r, s in rows])


async def _job(session: AsyncSession, job_id: uuid.UUID) -> Job:
    job = await ingestion.load_job(session, job_id)
    if job is None:
        raise HTTPException(404, "İlan bulunamadı.")
    return job


@router.get("/jobs/{job_id}", response_model=JobOut, tags=["İlanlar"])
async def get_job(job_id: uuid.UUID, session: Session) -> JobOut:
    return repo.to_out(await _job(session, job_id))


@router.patch("/jobs/{job_id}", response_model=JobOut, tags=["İlanlar"])
async def patch_job(job_id: uuid.UUID, body: JobPatch, session: Session) -> JobOut:
    await lock_writes(session)
    job = await _job(session, job_id)
    if job.deleted_at or job.merged_into_id:
        raise HTTPException(409, "Silinmiş veya birleştirilmiş ilan değiştirilemez.")
    job.is_hidden = body.is_hidden
    await ingestion.rebuild(session, job, utcnow())
    await session.commit()
    return repo.to_out(job)


@router.delete("/jobs/{job_id}", status_code=204, tags=["İlanlar"])
async def delete_job(job_id: uuid.UUID, session: Session) -> None:
    """İlanı kalıcı olarak yayından kaldırır. Kaynak yeniden gönderse de geri gelmez."""
    await lock_writes(session)
    job = await _job(session, job_id)
    job.deleted_at = job.deleted_at or utcnow()
    await ingestion.rebuild(session, job, utcnow())
    await session.commit()


@router.post("/links/{link_id}/split", response_model=JobOut, tags=["Kopyalar"])
async def split(link_id: uuid.UUID, session: Session) -> JobOut:
    await lock_writes(session)
    try:
        job = await ingestion.split_link(session, link_id, utcnow())
    except ValueError as exc:
        raise HTTPException(409, str(exc)) from exc
    await session.commit()
    return repo.to_out(job)


@router.get("/duplicates", response_model=Page[DuplicateOut], tags=["Kopyalar"])
async def list_duplicates(
    session: Session, status: Literal["pending", "merged", "rejected"] = "pending", page: PageNo = 1, page_size: PageSize = 20
) -> Page[DuplicateOut]:
    rows, total = await repo.duplicates(session, status, page, page_size)
    items = [
        DuplicateOut(id=c.id, score=c.score, reasons=c.reasons, status=c.status, created_at=c.created_at, job_a=repo.to_summary(a), job_b=repo.to_summary(b))
        for c, a, b in rows
    ]
    return Page(items=items, total=total, page=page, page_size=page_size)


async def _pending(session: AsyncSession, candidate_id: uuid.UUID) -> DuplicateCandidate:
    candidate = await session.get(DuplicateCandidate, candidate_id)
    if candidate is None:
        raise HTTPException(404, "Aday bulunamadı.")
    if candidate.status != "pending":
        raise HTTPException(409, "Bu aday daha önce sonuçlandırıldı.")
    return candidate


@router.post("/duplicates/{candidate_id}/merge", response_model=JobOut, tags=["Kopyalar"])
async def merge_duplicate(candidate_id: uuid.UUID, body: MergeRequest, session: Session) -> JobOut:
    await lock_writes(session)
    candidate = await _pending(session, candidate_id)
    pair = {candidate.job_a_id, candidate.job_b_id}
    if body.keep_id not in pair:
        raise HTTPException(422, "Korunacak ilan bu adaya ait değil.")
    try:
        job = await ingestion.merge_jobs(session, body.keep_id, (pair - {body.keep_id}).pop(), utcnow())
    except ValueError as exc:
        raise HTTPException(409, str(exc)) from exc
    await session.commit()
    return repo.to_out(job)


@router.post("/duplicates/{candidate_id}/reject", status_code=204, tags=["Kopyalar"])
async def reject_duplicate(candidate_id: uuid.UUID, session: Session) -> None:
    candidate = await _pending(session, candidate_id)
    candidate.status, candidate.reviewed_at = "rejected", utcnow()
    await session.commit()


@router.get("/companies", response_model=Page[CompanyRow], tags=["Şirketler"])
async def list_companies(
    session: Session, q: Annotated[str | None, Query(max_length=120)] = None, page: PageNo = 1, page_size: PageSize = 20
) -> Page[CompanyRow]:
    rows, total = await repo.companies(session, q, page, page_size)
    return Page(items=rows, total=total, page=page, page_size=page_size)


@router.patch("/companies/{company_id}", response_model=CompanyOut, tags=["Şirketler"])
async def patch_company(company_id: uuid.UUID, body: CompanyPatch, session: Session) -> CompanyOut:
    await lock_writes(session)
    company = await session.get(Company, company_id)
    if company is None:
        raise HTTPException(404, "Şirket bulunamadı.")
    if body.name:
        company.name = body.name.strip()
    if body.logo_url is not None:
        if body.logo_url and not body.logo_url.startswith("https://"):
            raise HTTPException(422, "Logo adresi https:// ile başlamalıdır.")
        company.logo_url = body.logo_url or None
    if body.is_verified is not None:
        company.is_verified = body.is_verified
    result = CompanyOut.model_validate(company)
    await ingestion.bump_company(session, company_id, utcnow())
    await session.commit()
    return result


@router.post("/companies/{company_id}/merge", status_code=204, tags=["Şirketler"])
async def merge_company(company_id: uuid.UUID, body: MergeRequest, session: Session) -> None:
    """company_id, keepId şirketine taşınır; bundan sonra aynı adla gelen ilanlar da oraya yazılır."""
    await lock_writes(session)
    try:
        await ingestion.merge_companies(session, body.keep_id, company_id, utcnow())
    except ValueError as exc:
        raise HTTPException(409, str(exc)) from exc
    await session.commit()


@router.get("/sync-history", response_model=Page[SyncRow], tags=["Kayıtlar"])
async def sync_history(session: Session, source: str | None = None, status: str | None = None, page: PageNo = 1, page_size: PageSize = 20) -> Page[SyncRow]:
    rows, total = await repo.history(session, source, status, page, page_size)
    return Page(items=rows, total=total, page=page, page_size=page_size)


@router.get("/logs", response_model=Page[LogRow], tags=["Kayıtlar"])
async def list_logs(
    session: Session,
    source: str | None = None,
    level: Literal["error", "warning", "info"] | None = None,
    sync_id: Annotated[uuid.UUID | None, Query(alias="syncId")] = None,
    page: PageNo = 1,
    page_size: PageSize = 20,
) -> Page[LogRow]:
    rows, total = await repo.logs(session, source, level, sync_id, page, page_size)
    return Page(items=rows, total=total, page=page, page_size=page_size)


@router.get("/stats", response_model=Stats, tags=["Kayıtlar"])
async def get_stats(session: Session) -> Stats:
    return await repo.stats(session)
