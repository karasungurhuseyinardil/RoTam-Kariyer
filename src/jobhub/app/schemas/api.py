"""Servisin dış sözleşmesi. Alan adları JSON'da camelCase'tir."""

import uuid
from datetime import datetime
from decimal import Decimal
from typing import Any, Literal

from pydantic import Field

from app.schemas.job import CamelModel, EducationLevel, EmploymentType, RawJob, Seniority, WorkModel

JobState = Literal["active", "closed", "hidden", "deleted", "merged"]


class JobSourceOut(CamelModel):
    link_id: uuid.UUID
    code: str
    name: str
    url: str
    external_id: str
    is_active: bool
    is_primary: bool
    published_at: datetime
    last_seen_at: datetime


class CompanyOut(CamelModel):
    id: uuid.UUID
    name: str
    logo_url: str | None
    is_verified: bool


class JobSummary(CamelModel):
    id: uuid.UUID
    revision: int
    state: JobState
    merged_into_id: uuid.UUID | None
    title: str
    company: CompanyOut | None
    location: str
    city: str | None
    district: str | None
    in_turkey: bool
    employment_type: EmploymentType | None
    work_model: WorkModel | None
    seniority: Seniority | None
    published_at: datetime
    first_seen_at: datetime
    last_seen_at: datetime
    sources: list[JobSourceOut]


class JobOut(JobSummary):
    description: str
    salary_min: Decimal | None
    salary_max: Decimal | None
    currency: str | None
    salary_text: str | None
    experience_months: int | None
    education_level: EducationLevel | None
    skills: list[str]
    sector: str | None
    category_hint: str | None
    expires_at: datetime | None
    is_verified: bool


class JobChanges(CamelModel):
    epoch: uuid.UUID
    cursor: int = Field(description="Sonraki istekte gönderilecek imleç.")
    has_more: bool
    items: list[JobOut]


class HeartbeatItem(CamelModel):
    id: uuid.UUID
    revision: int
    last_seen_at: datetime


class Heartbeat(CamelModel):
    epoch: uuid.UUID
    items: list[HeartbeatItem]


class JobPatch(CamelModel):
    is_hidden: bool


class SourceOut(CamelModel):
    code: str
    name: str
    adapter: str
    allowed_hosts: list[str]
    config: dict[str, Any]
    is_enabled: bool
    interval_minutes: int
    priority: int
    stale_after_days: int
    access_status: str
    access_note: str
    alternative: str
    is_running: bool
    next_sync_at: datetime | None
    last_success_at: datetime | None
    last_failure_at: datetime | None
    last_error: str | None
    consecutive_failures: int
    active_jobs: int = 0


class SourceCreate(CamelModel):
    code: str = Field(pattern=r"^[a-z0-9]+(?:-[a-z0-9]+)*$", max_length=80)
    name: str = Field(min_length=2, max_length=250)
    adapter: Literal["career_page", "rss", "push"]
    allowed_hosts: list[str] = Field(min_length=1, max_length=20)
    config: dict[str, Any] = {}
    interval_minutes: int = Field(default=480, ge=30, le=10080)
    priority: int = Field(default=60, ge=1, le=100)


class SourcePatch(CamelModel):
    name: str | None = Field(default=None, min_length=2, max_length=250)
    is_enabled: bool | None = None
    interval_minutes: int | None = Field(default=None, ge=30, le=10080)
    priority: int | None = Field(default=None, ge=1, le=100)
    stale_after_days: int | None = Field(default=None, ge=1, le=90)
    config: dict[str, Any] | None = None


class PushItem(CamelModel):
    external_id: str = Field(min_length=1, max_length=200)
    url: str = Field(max_length=2048)
    title: str = Field(min_length=2, max_length=500)
    company: str | None = Field(default=None, max_length=250)
    description: str = Field(max_length=60000)
    location: str | None = Field(default=None, max_length=250)
    in_turkey: bool | None = None
    employment_type: str | None = Field(default=None, max_length=100)
    work_model: str | None = Field(default=None, max_length=100)
    seniority: str | None = Field(default=None, max_length=100)
    salary_text: str | None = Field(default=None, max_length=250)
    salary_min: Decimal | None = Field(default=None, ge=0, lt=10**12)
    salary_max: Decimal | None = Field(default=None, ge=0, lt=10**12)
    currency: str | None = Field(default=None, max_length=3)
    skills: list[str] = Field(default=[], max_length=60)
    category_hint: str | None = Field(default=None, max_length=40)
    published_at: datetime | None = None
    expires_at: datetime | None = None

    def raw(self) -> RawJob:
        return RawJob(**self.model_dump())


class PushRequest(CamelModel):
    jobs: list[PushItem] = Field(max_length=200)
    started_at: datetime
    complete: bool = Field(default=False, description="Son parça. startedAt'ten beri gönderilmeyen ilanlar kapanır.")


class PushResult(CamelModel):
    created: int
    updated: int
    unchanged: int
    merged: int
    rejected: int
    deactivated: int


class DuplicateOut(CamelModel):
    id: uuid.UUID
    score: float
    reasons: dict[str, Any]
    status: str
    created_at: datetime
    job_a: JobSummary
    job_b: JobSummary


class MergeRequest(CamelModel):
    keep_id: uuid.UUID


class CompanyRow(CompanyOut):
    active_jobs: int
    total_jobs: int


class CompanyPatch(CamelModel):
    name: str | None = Field(default=None, min_length=2, max_length=250)
    logo_url: str | None = Field(default=None, max_length=1000, description="Boş metin logoyu kaldırır.")
    is_verified: bool | None = None


class SyncRow(CamelModel):
    id: uuid.UUID
    source_code: str
    source_name: str
    trigger: str
    status: str
    started_at: datetime
    finished_at: datetime | None
    fetched: int
    created: int
    updated: int
    unchanged: int
    merged: int
    rejected: int
    deactivated: int
    error: str | None


class LogRow(CamelModel):
    id: int
    source_code: str
    source_name: str
    sync_id: uuid.UUID | None
    level: str
    code: str
    message: str
    created_at: datetime


class Page[T](CamelModel):
    items: list[T]
    total: int
    page: int
    page_size: int


class SourceCount(CamelModel):
    code: str
    name: str
    active_jobs: int
    new_today: int


class DayCount(CamelModel):
    day: str
    created: int


class Stats(CamelModel):
    total_jobs: int
    active_jobs: int
    new_today: int
    multi_source_jobs: int
    pending_duplicates: int
    errors_last_24h: int = Field(alias="errorsLast24h")
    companies: int
    sources: list[SourceCount]
    daily: list[DayCount]
