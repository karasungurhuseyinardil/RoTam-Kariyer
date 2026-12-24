import uuid
from datetime import UTC, datetime
from decimal import Decimal
from typing import Any

from sqlalchemy import (
    BigInteger,
    DateTime,
    Float,
    ForeignKey,
    Index,
    Integer,
    MetaData,
    Numeric,
    String,
    Text,
    UniqueConstraint,
    text,
)
from sqlalchemy.dialects.postgresql import ARRAY, JSONB
from sqlalchemy.orm import DeclarativeBase, Mapped, mapped_column, relationship

from app.core.db import SCHEMA


def utcnow() -> datetime:
    return datetime.now(UTC)


class Base(DeclarativeBase):
    metadata = MetaData(
        schema=SCHEMA,
        naming_convention={
            "ix": "ix_%(table_name)s_%(column_0_N_name)s",
            "uq": "uq_%(table_name)s_%(column_0_N_name)s",
            "fk": "fk_%(table_name)s_%(column_0_name)s",
            "pk": "pk_%(table_name)s",
        },
    )
    type_annotation_map = {
        datetime: DateTime(timezone=True),
        dict[str, Any]: JSONB,
        list[str]: ARRAY(String(253)),
    }


class HubState(Base):
    """Veritabanı sıfırlanırsa epoch değişir ve tüketici baştan eşitler."""

    __tablename__ = "hub_state"
    id: Mapped[int] = mapped_column(primary_key=True)
    epoch: Mapped[uuid.UUID] = mapped_column(default=uuid.uuid4)


class JobSource(Base):
    __tablename__ = "job_sources"
    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    code: Mapped[str] = mapped_column(String(80), unique=True)
    name: Mapped[str] = mapped_column(String(250))
    adapter: Mapped[str] = mapped_column(String(40))
    allowed_hosts: Mapped[list[str]]
    config: Mapped[dict[str, Any]] = mapped_column(default=dict)
    is_enabled: Mapped[bool] = mapped_column(default=False)
    interval_minutes: Mapped[int] = mapped_column(default=480)
    # Aynı ilan birden fazla kaynaktaysa içerik, önceliği en yüksek kaynaktan alınır.
    priority: Mapped[int] = mapped_column(default=50)
    stale_after_days: Mapped[int] = mapped_column(default=14)
    # Bölüm bölüm okunan kaynaklarda kalınan yer (bkz. SourceConfig.cursor).
    cursor: Mapped[int] = mapped_column(default=0, server_default="0")
    next_sync_at: Mapped[datetime | None]
    running_since: Mapped[datetime | None]
    last_success_at: Mapped[datetime | None]
    last_failure_at: Mapped[datetime | None]
    last_error: Mapped[str | None] = mapped_column(String(500))
    consecutive_failures: Mapped[int] = mapped_column(default=0)
    created_at: Mapped[datetime] = mapped_column(default=utcnow)


class Company(Base):
    __tablename__ = "companies"
    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    name: Mapped[str] = mapped_column(String(250), index=True)
    logo_url: Mapped[str | None] = mapped_column(String(1000))
    is_verified: Mapped[bool] = mapped_column(default=False)
    created_at: Mapped[datetime] = mapped_column(default=utcnow)


class CompanyAlias(Base):
    __tablename__ = "company_aliases"
    key: Mapped[str] = mapped_column(String(250), primary_key=True)
    company_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(Company.id, ondelete="CASCADE"), index=True)


class Skill(Base):
    __tablename__ = "skills"
    id: Mapped[int] = mapped_column(primary_key=True)
    slug: Mapped[str] = mapped_column(String(100), unique=True)
    name: Mapped[str] = mapped_column(String(100))


class Job(Base):
    __tablename__ = "jobs"
    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    company_id: Mapped[uuid.UUID | None] = mapped_column(ForeignKey(Company.id), index=True)
    primary_link_id: Mapped[uuid.UUID | None]
    title: Mapped[str] = mapped_column(String(250))
    title_key: Mapped[str] = mapped_column(String(250), index=True)
    description: Mapped[str] = mapped_column(Text)
    location: Mapped[str] = mapped_column(String(250))
    city: Mapped[str | None] = mapped_column(String(60))
    district: Mapped[str | None] = mapped_column(String(60))
    in_turkey: Mapped[bool] = mapped_column(default=False)
    employment_type: Mapped[str | None] = mapped_column(String(20))
    work_model: Mapped[str | None] = mapped_column(String(20))
    seniority: Mapped[str | None] = mapped_column(String(20))
    salary_min: Mapped[Decimal | None] = mapped_column(Numeric(18, 2))
    salary_max: Mapped[Decimal | None] = mapped_column(Numeric(18, 2))
    currency: Mapped[str | None] = mapped_column(String(3))
    salary_text: Mapped[str | None] = mapped_column(String(120))
    experience_months: Mapped[int | None]
    education_level: Mapped[str | None] = mapped_column(String(20))
    sector: Mapped[str | None] = mapped_column(String(100))
    category_hint: Mapped[str | None] = mapped_column(String(40))
    published_at: Mapped[datetime]
    expires_at: Mapped[datetime | None]
    first_seen_at: Mapped[datetime] = mapped_column(default=utcnow, index=True)
    last_seen_at: Mapped[datetime] = mapped_column(default=utcnow)
    is_active: Mapped[bool] = mapped_column(default=True)
    is_verified: Mapped[bool] = mapped_column(default=False)
    is_hidden: Mapped[bool] = mapped_column(default=False)
    deleted_at: Mapped[datetime | None]
    merged_into_id: Mapped[uuid.UUID | None] = mapped_column(ForeignKey("jobs.id"), index=True)
    revision: Mapped[int] = mapped_column(BigInteger, unique=True, server_default=text(f"nextval('{SCHEMA}.job_revision')"))

    company: Mapped[Company | None] = relationship(lazy="raise")
    links: Mapped[list["JobSourceLink"]] = relationship(back_populates="job", lazy="raise", passive_deletes=True)
    skills: Mapped[list[Skill]] = relationship(secondary=lambda: JobSkill.__table__, lazy="raise", order_by=Skill.name)

    __table_args__ = (
        Index("ix_jobs_active_published", "is_active", "in_turkey", "published_at"),
        Index("ix_jobs_active_city", "is_active", "city"),
        Index("ix_jobs_active_employment", "is_active", "employment_type"),
    )


class JobSkill(Base):
    __tablename__ = "job_skills"
    job_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(Job.id, ondelete="CASCADE"), primary_key=True)
    skill_id: Mapped[int] = mapped_column(ForeignKey(Skill.id, ondelete="CASCADE"), primary_key=True, index=True)


class JobSourceLink(Base):
    """Bir ilanın tek bir kaynaktaki hali. payload, birleştirme geri alınabilsin diye saklanır."""

    __tablename__ = "job_source_links"
    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    job_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(Job.id, ondelete="CASCADE"), index=True)
    source_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(JobSource.id))
    external_id: Mapped[str] = mapped_column(String(200))
    # Kaynak içindeki bağımsız liste (örn. tek şirket panosu). Tam gelen kapsamda olmayan ilan kapanır.
    scope: Mapped[str] = mapped_column(String(120), default="")
    url: Mapped[str] = mapped_column(String(2048))
    url_key: Mapped[str] = mapped_column(String(64), index=True)
    payload: Mapped[dict[str, Any]]
    content_hash: Mapped[str] = mapped_column(String(64))
    published_at: Mapped[datetime]
    expires_at: Mapped[datetime | None]
    first_seen_at: Mapped[datetime] = mapped_column(default=utcnow)
    last_seen_at: Mapped[datetime] = mapped_column(default=utcnow)
    is_active: Mapped[bool] = mapped_column(default=True)

    job: Mapped[Job] = relationship(back_populates="links", lazy="raise")
    source: Mapped[JobSource] = relationship(lazy="raise")

    __table_args__ = (
        UniqueConstraint("source_id", "external_id"),
        Index("ix_job_source_links_source_active", "source_id", "is_active", "last_seen_at"),
    )


class DuplicateCandidate(Base):
    __tablename__ = "duplicate_candidates"
    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    job_a_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(Job.id, ondelete="CASCADE"))
    job_b_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(Job.id, ondelete="CASCADE"), index=True)
    score: Mapped[float] = mapped_column(Float)
    reasons: Mapped[dict[str, Any]]
    status: Mapped[str] = mapped_column(String(10), default="pending", index=True)
    created_at: Mapped[datetime] = mapped_column(default=utcnow)
    reviewed_at: Mapped[datetime | None]
    __table_args__ = (UniqueConstraint("job_a_id", "job_b_id"),)


class SourceSyncHistory(Base):
    __tablename__ = "source_sync_history"
    id: Mapped[uuid.UUID] = mapped_column(primary_key=True, default=uuid.uuid4)
    source_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(JobSource.id, ondelete="CASCADE"))
    trigger: Mapped[str] = mapped_column(String(20))
    status: Mapped[str] = mapped_column(String(20), default="running")
    started_at: Mapped[datetime] = mapped_column(default=utcnow, index=True)
    finished_at: Mapped[datetime | None]
    fetched: Mapped[int] = mapped_column(Integer, default=0)
    created: Mapped[int] = mapped_column(Integer, default=0)
    updated: Mapped[int] = mapped_column(Integer, default=0)
    unchanged: Mapped[int] = mapped_column(Integer, default=0)
    merged: Mapped[int] = mapped_column(Integer, default=0)
    rejected: Mapped[int] = mapped_column(Integer, default=0)
    deactivated: Mapped[int] = mapped_column(Integer, default=0)
    error: Mapped[str | None] = mapped_column(String(500))
    __table_args__ = (Index("ix_source_sync_history_source_started", "source_id", "started_at"),)


class ScrapingLog(Base):
    __tablename__ = "scraping_logs"
    id: Mapped[int] = mapped_column(BigInteger, primary_key=True)
    source_id: Mapped[uuid.UUID] = mapped_column(ForeignKey(JobSource.id, ondelete="CASCADE"), index=True)
    sync_id: Mapped[uuid.UUID | None] = mapped_column(ForeignKey(SourceSyncHistory.id, ondelete="CASCADE"), index=True)
    level: Mapped[str] = mapped_column(String(10))
    code: Mapped[str] = mapped_column(String(40))
    message: Mapped[str] = mapped_column(String(500))
    created_at: Mapped[datetime] = mapped_column(default=utcnow, index=True)


__all__ = [
    "Base",
    "Company",
    "CompanyAlias",
    "DuplicateCandidate",
    "HubState",
    "Job",
    "JobSkill",
    "JobSource",
    "JobSourceLink",
    "ScrapingLog",
    "Skill",
    "SourceSyncHistory",
    "utcnow",
]
