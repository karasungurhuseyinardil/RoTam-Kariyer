"""Şirketlerin kendi kariyer sayfalarını besleyen herkese açık ATS API'leri. Yalnızca Türkiye ilanları alınır."""

import asyncio
from abc import abstractmethod
from typing import Any, ClassVar
from urllib.parse import quote

from app.integrations.base import FetchResult, JobSourceAdapter, SourceStatus, as_dict, as_list, parse_date, text_of
from app.integrations.http import Fetcher, FetchError
from app.schemas.job import RawJob
from app.utils.places import mentions_turkey

MAX_DETAILS_PER_COMPANY = 400


async def gather_limited(coroutines: list[Any], limit: int = 4) -> list[Any]:
    gate = asyncio.Semaphore(limit)

    async def run(coroutine: Any) -> Any:
        async with gate:
            return await coroutine

    return await asyncio.gather(*(run(c) for c in coroutines))


class AtsAdapter(JobSourceAdapter):
    """config["companies"]: {"kimlik": "Görünen ad"}. Bir şirketin hatası diğerlerini etkilemez."""

    def get_source_status(self) -> SourceStatus:
        if not self.source.config.get("companies"):
            return SourceStatus("not_configured", "Şirket listesi boş.", "Panelden en az bir şirket kimliği ekleyin.")
        return SourceStatus("active", "Şirketlerin herkese açık kariyer sayfası API'si.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        companies: dict[str, str] = dict(self.source.config.get("companies") or {})
        for slug, name in companies.items():
            try:
                jobs = await self.fetch_company(http, slug, name or slug)
            except FetchError as exc:
                result.problems.append(FetchError(exc.code, f"{slug}: {exc}"))
                continue
            for job in jobs:
                job.scope = slug
            result.jobs += jobs
            result.complete_scopes.add(slug)
        if companies and not result.complete_scopes:
            raise result.problems[0]
        return result

    @abstractmethod
    async def fetch_company(self, http: Fetcher, slug: str, name: str) -> list[RawJob]: ...


class SmartRecruitersAdapter(AtsAdapter):
    kind: ClassVar[str] = "smartrecruiters"
    api = "https://api.smartrecruiters.com/v1/companies/"

    async def fetch_company(self, http: Fetcher, slug: str, name: str) -> list[RawJob]:
        base, ids = f"{self.api}{quote(slug)}/postings", []
        for offset in range(0, MAX_DETAILS_PER_COMPANY, 100):
            data = await http.json(f"{base}?country=tr&limit=100&offset={offset}")
            page = [i for i in (text_of(x, "id") for x in as_list(as_dict(data).get("content"))) if i]
            ids += page
            if len(page) < 100:
                break

        async def detail(job_id: str) -> RawJob | None:
            try:
                return self.parse(await http.json(f"{base}/{quote(job_id)}"), name)
            except FetchError as exc:
                if exc.code == "not_found":  # liste ile detay arasında kapanmış
                    return None
                raise

        return [j for j in await gather_limited([detail(i) for i in dict.fromkeys(ids)]) if j]

    @staticmethod
    def parse(item: dict[str, Any], company: str) -> RawJob | None:
        job_id, title, url = text_of(item, "id"), text_of(item, "name"), text_of(item, "postingUrl")
        if not (job_id and title and url):
            return None
        place, sections = as_dict(item.get("location")), as_dict(as_dict(item.get("jobAd")).get("sections"))
        return RawJob(
            external_id=job_id,
            url=url,
            title=title,
            company=company,
            in_turkey=True,
            description="\n".join(t for t in (text_of(sections.get(s), "text") for s in ("jobDescription", "qualifications", "additionalInformation")) if t),
            location=text_of(place, "fullLocation", "city"),
            employment_type=text_of(item.get("typeOfEmployment"), "label"),
            work_model="remote" if place.get("remote") is True else "hybrid" if place.get("hybrid") is True else "onsite",
            seniority=text_of(item.get("experienceLevel"), "label"),
            published_at=parse_date(item.get("releasedDate")),
        )


class LeverAdapter(AtsAdapter):
    kind: ClassVar[str] = "lever"

    async def fetch_company(self, http: Fetcher, slug: str, name: str) -> list[RawJob]:
        data = await http.json(f"https://api.lever.co/v0/postings/{quote(slug)}?mode=json")
        return [j for j in (self.parse(x, name) for x in as_list(data)) if j]

    @staticmethod
    def parse(item: dict[str, Any], company: str) -> RawJob | None:
        categories = as_dict(item.get("categories"))
        location, country = text_of(categories, "location"), text_of(item, "country")
        if country != "TR" if country else not mentions_turkey(location or ""):
            return None
        job_id, title, url = text_of(item, "id"), text_of(item, "text"), text_of(item, "hostedUrl")
        if not (job_id and title and url):
            return None
        parts = [text_of(item, "description", "descriptionPlain")]
        parts += [f"<p>{text_of(x, 'text') or ''}</p>{text_of(x, 'content') or ''}" for x in as_list(item.get("lists"))]
        parts.append(text_of(item, "additional", "additionalPlain"))
        salary = as_dict(item.get("salaryRange"))
        return RawJob(
            external_id=job_id,
            url=url,
            title=title,
            company=company,
            in_turkey=True,
            location=location or "Türkiye",
            description="<br>".join(p for p in parts if p),
            employment_type=text_of(categories, "commitment"),
            work_model=text_of(item, "workplaceType"),
            sector=text_of(categories, "department", "team"),
            salary_min=salary.get("min"),
            salary_max=salary.get("max"),
            currency=text_of(salary, "currency"),
            salary_period="year" if "year" in (text_of(salary, "interval") or "") else "month",
            published_at=parse_date(item.get("createdAt")),
        )


class GreenhouseAdapter(AtsAdapter):
    kind: ClassVar[str] = "greenhouse"

    async def fetch_company(self, http: Fetcher, slug: str, name: str) -> list[RawJob]:
        # Açıklamalı tam liste büyük şirketlerde çok büyüktür; yalnızca Türkiye ilanlarının detayı okunur.
        board = f"https://boards-api.greenhouse.io/v1/boards/{quote(slug)}/jobs"
        listed = [x for x in as_list(as_dict(await http.json(board)).get("jobs")) if mentions_turkey(text_of(as_dict(x).get("location"), "name") or "")]
        ids = [i for i in (text_of(x, "id") for x in listed) if i][:MAX_DETAILS_PER_COMPANY]

        async def detail(job_id: str) -> RawJob | None:
            try:
                return self.parse(await http.json(f"{board}/{job_id}"), slug, name)
            except FetchError as exc:
                if exc.code == "not_found":
                    return None
                raise

        return [j for j in await gather_limited([detail(i) for i in ids]) if j]

    @staticmethod
    def parse(item: dict[str, Any], slug: str, company: str) -> RawJob | None:
        job_id, title = text_of(item, "id"), text_of(item, "title")
        location = text_of(item.get("location"), "name")
        if not (job_id and title and location):
            return None
        departments = as_list(item.get("departments"))
        return RawJob(
            external_id=f"{slug}-{job_id}",
            url=f"https://job-boards.greenhouse.io/{slug}/jobs/{job_id}",
            title=title,
            company=company,
            in_turkey=True,
            location=location,
            description=text_of(item, "content"),
            sector=text_of(departments[0], "name") if departments else None,
            published_at=parse_date(item.get("first_published") or item.get("updated_at")),
        )


class AshbyAdapter(AtsAdapter):
    kind: ClassVar[str] = "ashby"
    _employment = {"FullTime": "full time", "PartTime": "part time", "Intern": "intern", "Contract": "contract", "Temporary": "temporary"}

    async def fetch_company(self, http: Fetcher, slug: str, name: str) -> list[RawJob]:
        data = await http.json(f"https://api.ashbyhq.com/posting-api/job-board/{quote(slug)}")
        return [j for j in (self.parse(x, name) for x in as_list(as_dict(data).get("jobs"))) if j]

    @classmethod
    def parse(cls, item: dict[str, Any], company: str) -> RawJob | None:
        places = [text_of(item, "location"), *(text_of(x, "location") for x in as_list(item.get("secondaryLocations")))]
        location = next((p for p in places if p and mentions_turkey(p)), None)
        job_id, title, url = text_of(item, "id"), text_of(item, "title"), text_of(item, "jobUrl")
        if not (location and job_id and title and url) or item.get("isListed") is False:
            return None
        return RawJob(
            external_id=job_id,
            url=url,
            title=title,
            company=company,
            in_turkey=True,
            location=location,
            description=text_of(item, "descriptionHtml", "descriptionPlain"),
            employment_type=cls._employment.get(text_of(item, "employmentType") or ""),
            work_model={"OnSite": "onsite"}.get(text_of(item, "workplaceType") or "", text_of(item, "workplaceType")),
            sector=text_of(item, "department", "team"),
            published_at=parse_date(item.get("publishedAt")),
        )


class WorkableAdapter(AtsAdapter):
    kind: ClassVar[str] = "workable"

    async def fetch_company(self, http: Fetcher, slug: str, name: str) -> list[RawJob]:
        data = as_dict(await http.json(f"https://apply.workable.com/api/v1/widget/accounts/{quote(slug)}?details=true"))
        return [j for j in (self.parse(x, text_of(data, "name") or name) for x in as_list(data.get("jobs"))) if j]

    @staticmethod
    def parse(item: dict[str, Any], company: str) -> RawJob | None:
        places = [as_dict(x) for x in as_list(item.get("locations"))] or [as_dict(item.get("location")) or item]
        location = None
        for place in places:
            joined = ", ".join(p for p in (text_of(place, "city"), text_of(place, "region", "state"), text_of(place, "country")) if p)
            if (text_of(place, "countryCode", "country_code") or "").upper() == "TR" or mentions_turkey(joined):
                location = joined or "Türkiye"
                break
        title, url = text_of(item, "title"), text_of(item, "url", "application_url")
        job_id = text_of(item, "shortcode", "code") or url
        if not (location and title and url and job_id):
            return None
        return RawJob(
            external_id=job_id,
            url=url,
            title=title,
            company=company,
            in_turkey=True,
            location=location,
            description=text_of(item, "description"),
            employment_type=text_of(item, "employment_type"),
            work_model=text_of(item, "workplace_type") or ("remote" if item.get("telecommuting") is True else None),
            seniority=text_of(item, "experience"),
            sector=text_of(item, "industry", "department"),
            published_at=parse_date(item.get("published_on") or item.get("created_at")),
        )


class RecruiteeAdapter(AtsAdapter):
    kind: ClassVar[str] = "recruitee"

    async def fetch_company(self, http: Fetcher, slug: str, name: str) -> list[RawJob]:
        data = await http.json(f"https://{slug}.recruitee.com/api/offers/")
        return [j for j in (self.parse(x, name) for x in as_list(as_dict(data).get("offers"))) if j]

    @staticmethod
    def parse(item: dict[str, Any], company: str) -> RawJob | None:
        location = text_of(item, "location") or ", ".join(p for p in (text_of(item, "city"), text_of(item, "country")) if p)
        if (text_of(item, "country_code") or "").upper() != "TR" and not mentions_turkey(location):
            return None
        job_id, title, url = text_of(item, "id"), text_of(item, "title"), text_of(item, "careers_url")
        if not (job_id and title and url):
            return None
        model = "hybrid" if item.get("hybrid") is True else "remote" if item.get("remote") is True else "onsite" if item.get("on_site") is True else None
        return RawJob(
            external_id=job_id,
            url=url,
            title=title,
            company=text_of(item, "company_name") or company,
            in_turkey=True,
            location=location,
            description="<br>".join(p for p in (text_of(item, "description"), text_of(item, "requirements")) if p),
            employment_type=(text_of(item, "employment_type_code") or "").replace("_", " "),
            work_model=model,
            seniority=text_of(item, "experience_code"),
            sector=text_of(item, "department"),
            published_at=parse_date(item.get("published_at") or item.get("created_at")),
            expires_at=parse_date(item.get("close_at")),
        )
