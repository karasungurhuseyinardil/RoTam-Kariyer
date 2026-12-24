"""Kimlik bilgisi gerektirmeyen açık ilan API'leri ve ücretsiz anahtarlı Jooble."""

from typing import Any, ClassVar

from app.core.config import get_settings
from app.integrations.base import FetchResult, JobSourceAdapter, SourceStatus, as_dict, as_list, parse_date, text_of
from app.integrations.http import Fetcher, FetchError
from app.schemas.job import RawJob


class RemotiveAdapter(JobSourceAdapter):
    kind: ClassVar[str] = "remotive"

    def get_source_status(self) -> SourceStatus:
        if self.source.config.get("license_confirmed") is True:
            return SourceStatus("active", "Remotive ile ayrı anlaşma yapıldığı yönetici tarafından onaylandı.")
        return SourceStatus(
            "blocked_by_terms",
            "Remotive API koşulları, ilanı göstermek için kayıt veya e-posta istenmesini ihlal sayıyor. RoTam'da ilanlar üyelere açık.",
            "Remotive'in ücretli özel API'si için yazılı izin alın (hello@remotive.com).",
        )

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        data = await http.json("https://remotive.com/api/remote-jobs?limit=100")
        return FetchResult([j for j in map(self.parse, as_list(as_dict(data).get("jobs"))) if j])

    @staticmethod
    def parse(item: dict[str, Any]) -> RawJob | None:
        job_id, title, url = text_of(item, "id"), text_of(item, "title"), text_of(item, "url")
        if not (job_id and title and url):
            return None
        return RawJob(
            external_id=job_id,
            url=url,
            title=title,
            company=text_of(item, "company_name"),
            company_logo=text_of(item, "company_logo"),
            description=text_of(item, "description"),
            location=text_of(item, "candidate_required_location") or "Uzaktan / Küresel",
            employment_type=text_of(item, "job_type"),
            work_model="remote",
            salary_text=text_of(item, "salary"),
            skills=[t for t in as_list(item.get("tags")) if isinstance(t, str)],
            sector=text_of(item, "category"),
            published_at=parse_date(item.get("publication_date")),
        )


class OpenApiAdapter(JobSourceAdapter):
    def get_source_status(self) -> SourceStatus:
        return SourceStatus("active", "Kaynağın herkese açık API'si. Kaynak adı ve özgün bağlantı gösterilir.")


class ArbeitnowAdapter(OpenApiAdapter):
    kind: ClassVar[str] = "arbeitnow"

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        data = await http.json("https://www.arbeitnow.com/api/job-board-api")
        return FetchResult([j for j in map(self.parse, as_list(as_dict(data).get("data"))) if j])

    @staticmethod
    def parse(item: dict[str, Any]) -> RawJob | None:
        slug, title, url = text_of(item, "slug"), text_of(item, "title"), text_of(item, "url")
        if not (slug and title and url):
            return None
        remote = item.get("remote") is True
        return RawJob(
            external_id=slug,
            url=url,
            title=title,
            company=text_of(item, "company_name"),
            description=text_of(item, "description"),
            location=text_of(item, "location") or ("Uzaktan" if remote else "Avrupa"),
            work_model="remote" if remote else None,
            employment_type=", ".join(t for t in as_list(item.get("job_types")) if isinstance(t, str)),
            skills=[t for t in as_list(item.get("tags")) if isinstance(t, str)],
            published_at=parse_date(item.get("created_at")),
        )


class JobicyAdapter(OpenApiAdapter):
    kind: ClassVar[str] = "jobicy"

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        data = await http.json("https://jobicy.com/api/v2/remote-jobs?count=50")
        return FetchResult([j for j in map(self.parse, as_list(as_dict(data).get("jobs"))) if j])

    @staticmethod
    def parse(item: dict[str, Any]) -> RawJob | None:
        job_id, title, url = text_of(item, "id"), text_of(item, "jobTitle"), text_of(item, "url")
        if not (job_id and title and url):
            return None
        return RawJob(
            external_id=job_id,
            url=url,
            title=title,
            company=text_of(item, "companyName"),
            company_logo=text_of(item, "companyLogo"),
            description=text_of(item, "jobDescription", "jobExcerpt"),
            location=text_of(item, "jobGeo") or "Uzaktan / Küresel",
            employment_type=", ".join(map(str, as_list(item.get("jobType")))),
            work_model="remote",
            seniority=text_of(item, "jobLevel"),
            salary_min=item.get("salaryMin"),
            salary_max=item.get("salaryMax"),
            currency=text_of(item, "salaryCurrency"),
            salary_period="month" if text_of(item, "salaryPeriod") == "monthly" else "year",
            sector=next((str(x) for x in as_list(item.get("jobIndustry"))), None),
            published_at=parse_date(item.get("pubDate")),
        )


class HimalayasAdapter(OpenApiAdapter):
    kind: ClassVar[str] = "himalayas"

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        data = await http.json("https://himalayas.app/jobs/api?limit=100")
        return FetchResult([j for j in map(self.parse, as_list(as_dict(data).get("jobs"))) if j])

    @staticmethod
    def parse(item: dict[str, Any]) -> RawJob | None:
        url, title = text_of(item, "applicationLink"), text_of(item, "title")
        job_id = text_of(item, "guid") or url
        if not (url and title and job_id):
            return None
        places = [str(p) for p in as_list(item.get("locationRestrictions"))][:3]
        period = text_of(item, "salaryPeriod") or "annual"
        priced = period in ("annual", "monthly")
        return RawJob(
            external_id=job_id[-200:],
            url=url,
            title=title,
            company=text_of(item, "companyName"),
            company_logo=text_of(item, "companyLogo"),
            description=text_of(item, "description", "excerpt"),
            location=", ".join(places) or "Uzaktan / Küresel",
            employment_type=text_of(item, "employmentType"),
            work_model="remote",
            seniority=" ".join(str(s) for s in as_list(item.get("seniority"))),
            salary_min=item.get("minSalary") if priced else None,
            salary_max=item.get("maxSalary") if priced else None,
            currency=text_of(item, "currency"),
            salary_period="year" if period == "annual" else "month",
            sector=next((str(c) for c in as_list(item.get("parentCategories"))), None),
            published_at=parse_date(item.get("pubDate")),
            expires_at=parse_date(item.get("expiryDate")),
        )


class JoobleAdapter(JobSourceAdapter):
    """Resmî REST API. Ücretsiz anahtar günde 100 istek verir; her eşitleme arama başına bir istek kullanır."""

    kind: ClassVar[str] = "jooble"
    searches: ClassVar[tuple[tuple[str, str], ...]] = (
        ("yazilim", "yazılım geliştirici"),
        ("yazilim", "software developer"),
        ("asci-mutfak", "aşçı"),
        ("asci-mutfak", "mutfak personeli"),
        ("garson-otel", "garson"),
        ("garson-otel", "resepsiyonist"),
        ("satis-magaza", "satış danışmanı"),
        ("satis-magaza", "kasiyer"),
        ("surucu-lojistik", "şoför"),
        ("surucu-lojistik", "kurye"),
        ("surucu-lojistik", "depo elemanı"),
        ("muhasebe-finans", "muhasebe elemanı"),
        ("saglik", "hemşire"),
        ("guvenlik-temizlik", "güvenlik görevlisi"),
        ("guvenlik-temizlik", "temizlik personeli"),
        ("teknik-uretim", "teknisyen"),
        ("teknik-uretim", "üretim operatörü"),
        ("teknik-uretim", "mühendis"),
        ("egitim", "öğretmen"),
        ("ofis-idari", "ofis asistanı"),
        ("ofis-idari", "müşteri temsilcisi"),
        ("pazarlama-tasarim", "grafik tasarımcı"),
        ("kuafor-guzellik", "kuaför"),
        ("teknik-uretim", "kaynakçı"),
        ("ofis-idari", "çağrı merkezi"),
    )

    @staticmethod
    def _key() -> str | None:
        key = get_settings().jooble_api_key
        return key.get_secret_value().strip() or None if key else None

    def get_source_status(self) -> SourceStatus:
        if self._key():
            return SourceStatus("active", "Jooble Türkiye resmî REST API'si.")
        return SourceStatus("not_configured", "JOBHUB_JOOBLE_API_KEY girilmedi.", "Ücretsiz anahtar: https://tr.jooble.org/api/about")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        for category, keywords in self.searches:
            try:
                data = await http.json(
                    f"https://tr.jooble.org/api/{self._key()}", "POST", json={"keywords": keywords, "location": "Türkiye", "ResultOnPage": 50}
                )
            except FetchError as exc:
                if not result.jobs:
                    raise
                result.problems.append(exc)
                if exc.code == "rate_limited":  # günlük kota doldu; toplananlar kaydedilir
                    break
                continue
            result.jobs += [j for j in (self.parse(x, category) for x in as_list(as_dict(data).get("jobs"))) if j]
        return result

    @staticmethod
    def parse(item: dict[str, Any], category: str) -> RawJob | None:
        title, url = text_of(item, "title"), text_of(item, "link")
        if not (title and url):
            return None
        return RawJob(
            external_id=text_of(item, "id") or url[-200:],
            url=url,
            title=title,
            company=text_of(item, "company"),
            description=text_of(item, "snippet"),
            location=text_of(item, "location") or "Türkiye",
            in_turkey=True,
            employment_type=text_of(item, "type"),
            salary_text=text_of(item, "salary"),
            category_hint=category,
            published_at=parse_date(item.get("updated")),
        )
