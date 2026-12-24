from abc import ABC, abstractmethod
from collections.abc import Mapping
from dataclasses import dataclass, field
from datetime import UTC, datetime
from email.utils import parsedate_to_datetime
from typing import Any, ClassVar, Literal

from app.integrations.http import Fetcher, FetchError
from app.schemas.job import NormalizedJob, RawJob
from app.services.normalization import normalize
from app.utils.text import is_allowed_url

AccessStatus = Literal["active", "not_configured", "pending_access", "blocked_by_terms", "push"]


@dataclass(frozen=True)
class SourceStatus:
    """Kaynağa erişim durumu. ready değilse kaynak açılamaz ve nedeni panelde görünür."""

    access: AccessStatus
    note: str = ""
    alternative: str = ""

    @property
    def ready(self) -> bool:
        return self.access in ("active", "push")


@dataclass
class FetchResult:
    jobs: list[RawJob] = field(default_factory=list)
    # Eksiksiz okunan kapsamlar. Yalnızca bunlarda artık bulunmayan ilanlar yayından kalkar.
    complete_scopes: set[str] = field(default_factory=set)
    problems: list[FetchError] = field(default_factory=list)
    # Kaynağın listesinde duran ama sayfası yeniden okunmayan ilanlar; yalnızca son görülme zamanı güncellenir.
    unchanged_ids: set[str] = field(default_factory=set)
    # Sonraki çalıştırmada SourceConfig.cursor olarak geri verilir. Boşsa her çalıştırmada bir artar.
    cursor: int | None = None


@dataclass(frozen=True)
class SourceConfig:
    code: str
    allowed_hosts: list[str]
    config: Mapping[str, Any]
    cursor: int = 0
    # Etkin ilanların kaynak kimliği ve son görülme zamanı; yalnızca needs_known olan adapter için doldurulur.
    known: Mapping[str, datetime] = field(default_factory=dict)


class JobSourceAdapter(ABC):
    """Bütün ilan kaynaklarının uyduğu sözleşme."""

    kind: ClassVar[str]
    needs_known: ClassVar[bool] = False

    def __init__(self, source: SourceConfig):
        self.source = source

    @abstractmethod
    async def fetch_jobs(self, http: Fetcher) -> FetchResult: ...

    @abstractmethod
    def get_source_status(self) -> SourceStatus: ...

    def normalize_job(self, raw: RawJob, now: datetime) -> NormalizedJob:
        return normalize(raw, now)

    def validate_job(self, job: NormalizedJob, now: datetime) -> list[str]:
        problems = []
        if not job.external_id:
            problems.append("ilan kimliği yok")
        if len(job.title) < 2:
            problems.append("başlık yok")
        if not is_allowed_url(job.url, self.source.allowed_hosts):
            problems.append("ilan bağlantısı kaynağın alan adıyla eşleşmiyor")
        if job.expires_at and job.expires_at <= now:
            problems.append("başvuru süresi geçmiş")
        return problems


def as_dict(value: Any) -> dict[str, Any]:
    return value if isinstance(value, dict) else {}


def as_list(value: Any) -> list[Any]:
    return value if isinstance(value, list) else [] if value is None else [value]


def text_of(item: Any, *names: str) -> str | None:
    """İlk dolu metin alanı. Sayısal kimlikler metne çevrilir."""
    for name in names:
        value = as_dict(item).get(name)
        if isinstance(value, bool):
            continue
        if isinstance(value, int | float | str) and str(value).strip():
            return str(value).strip()
    return None


def parse_date(value: Any) -> datetime | None:
    if isinstance(value, int | float) and not isinstance(value, bool) and value > 0:
        return datetime.fromtimestamp(value / 1000 if value > 1e11 else value, UTC)
    if not isinstance(value, str) or not value.strip():
        return None
    for parse in (datetime.fromisoformat, parsedate_to_datetime):
        try:
            parsed = parse(value.strip().replace(" UTC", "+00:00"))
            return parsed if parsed.tzinfo else parsed.replace(tzinfo=UTC)
        except (ValueError, TypeError):
            continue
    return None
