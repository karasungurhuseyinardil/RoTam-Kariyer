"""schema.org/JobPosting, RSS/Atom ve iş ortağı beslemeleri (JSON veya Indeed biçimli XML)."""

import json
import re
from collections.abc import Iterator
from typing import Any, ClassVar
from urllib.parse import urljoin, urlsplit
from xml.etree.ElementTree import Element, ParseError  # noqa: S405 - yalnızca tür; ayrıştırma defusedxml ile yapılır

from defusedxml import DefusedXmlException
from defusedxml.ElementTree import fromstring

from app.core.config import partner_setting
from app.integrations.base import FetchResult, JobSourceAdapter, SourceStatus, as_dict, as_list, parse_date, text_of
from app.integrations.http import Fetcher, FetchError
from app.schemas.job import RawJob
from app.utils.text import is_allowed_url, plain_text

MAX_LINKED_PAGES = 60
_JSON_LD = re.compile(r"""<script\b[^>]*\btype\s*=\s*["']?application/ld\+json\b[^>]*>(.*?)</script""", re.I | re.S)


def node_types(node: dict[str, Any]) -> list[str]:
    return [t for t in as_list(node.get("@type")) if isinstance(t, str)]


def walk_json_ld(value: Any, depth: int = 0) -> Iterator[dict[str, Any]]:
    if depth > 8:
        return
    if isinstance(value, list):
        for item in value:
            yield from walk_json_ld(item, depth + 1)
    elif isinstance(value, dict):
        yield value
        for child in value.values():
            if isinstance(child, dict | list):
                yield from walk_json_ld(child, depth + 1)


def json_ld_nodes(page: str) -> list[dict[str, Any]]:
    nodes = []
    for script in _JSON_LD.findall(page):
        try:
            nodes += walk_json_ld(json.loads(script, strict=False))
        except ValueError:
            continue
    return nodes


def parse_job_posting(node: dict[str, Any], page_url: str | None, company: str | None) -> RawJob | None:
    title = text_of(node, "title", "name")
    url = text_of(node, "url") or page_url
    if not title or not url:
        return None
    if page_url:
        url = urljoin(page_url, url)
    places, countries = [], []
    for place in as_list(node.get("jobLocation")):
        address = as_dict(place).get("address")
        if isinstance(address, str):
            places.append(address)
            continue
        country = as_dict(address).get("addressCountry")
        country = text_of(country, "name") if isinstance(country, dict) else country
        countries.append(str(country or "").upper())
        parts = (text_of(address, "addressLocality"), text_of(address, "addressRegion"), str(country) if country else None)
        places.append(", ".join(p for p in parts if p))
    salary = as_dict(node.get("baseSalary"))
    amount = as_dict(salary.get("value"))
    unit = (text_of(amount, "unitText") or "MONTH").upper()
    priced = unit in ("MONTH", "YEAR")
    identifier = node.get("identifier")
    organization = node.get("hiringOrganization")
    logo = as_dict(organization).get("logo")
    skills = node.get("skills")
    return RawJob(
        external_id=(text_of(identifier, "value") if isinstance(identifier, dict) else text_of(node, "identifier")) or url[-200:],
        url=url,
        title=title,
        company=(organization if isinstance(organization, str) else text_of(organization, "name")) or company,
        company_logo=text_of(logo, "url", "contentUrl") if isinstance(logo, dict) else logo if isinstance(logo, str) else None,
        description=text_of(node, "description"),
        location=next((p for p in places if p), None),
        in_turkey=True if any(c in ("TR", "TUR", "TÜRKİYE", "TURKEY", "TURKIYE") for c in countries) else None,
        employment_type=" ".join(str(x) for x in as_list(node.get("employmentType"))).replace("_", " "),
        work_model="remote" if text_of(node, "jobLocationType") == "TELECOMMUTE" else None,
        salary_min=_number(amount.get("minValue", amount.get("value"))) if priced else None,
        salary_max=_number(amount.get("maxValue")) if priced else None,
        currency=text_of(salary, "currency"),
        salary_period="year" if unit == "YEAR" else "month",
        skills=[s.strip() for s in skills.split(",")] if isinstance(skills, str) and len(skills) < 500 else [],
        sector=text_of(node, "industry"),
        published_at=parse_date(node.get("datePosted")),
        expires_at=parse_date(node.get("validThrough")),
    )


def _number(value: Any) -> float | None:
    try:
        number = float(value)
    except (TypeError, ValueError):
        return None
    return number if 0 < number < 1e9 else None


def _xml(content: str | bytes) -> Element:
    try:
        return fromstring(content, forbid_dtd=True)
    except (ParseError, DefusedXmlException, ValueError) as exc:
        raise FetchError("invalid_payload", "Besleme geçerli XML değil.") from exc


def _children(element: Element) -> dict[str, str]:
    """Ad alanı ve büyük/küçük harf ayrımı olmadan alt öğeler; Atom link için href."""
    result: dict[str, str] = {}
    for child in element:
        name = child.tag.rsplit("}", 1)[-1].lower() if isinstance(child.tag, str) else ""
        value = (child.text or "").strip() or (child.get("href") or "").strip()
        if name and value:
            result.setdefault(name, value)
    return result


def parse_job_xml(content: str | bytes) -> list[RawJob]:
    """Indeed ve benzeri kariyer sitelerinin kullandığı <source><job>…</job></source> biçimi."""
    jobs = []
    for element in _xml(content).iter():
        if not isinstance(element.tag, str) or element.tag.rsplit("}", 1)[-1].lower() not in ("job", "position", "ilan"):
            continue
        item = _children(element)
        title, url = text_of(item, "title", "jobtitle"), text_of(item, "url", "link")
        if not (title and url):
            continue
        place = ", ".join(p for p in (text_of(item, "district"), text_of(item, "city"), text_of(item, "state"), text_of(item, "country")) if p)
        country = (text_of(item, "country") or "").upper()
        jobs.append(
            RawJob(
                external_id=text_of(item, "referencenumber", "id", "jobid") or url[-200:],
                url=url,
                title=title,
                company=text_of(item, "company", "companyname"),
                company_logo=text_of(item, "logo"),
                description=text_of(item, "description"),
                location=text_of(item, "location") or place,
                in_turkey=True if country in ("TR", "TURKEY", "TÜRKİYE", "TURKIYE") else None,
                employment_type=text_of(item, "jobtype", "employmenttype"),
                work_model=text_of(item, "remotetype", "workmodel"),
                seniority=text_of(item, "experience", "seniority"),
                salary_text=text_of(item, "salary"),
                sector=text_of(item, "category"),
                published_at=parse_date(item.get("date") or item.get("publishedat")),
                expires_at=parse_date(item.get("expirationdate") or item.get("expiresat")),
            )
        )
    return jobs


class CareerPageAdapter(JobSourceAdapter):
    """Şirketin kendi sayfasında arama motorları için yayınladığı schema.org/JobPosting verisi."""

    kind: ClassVar[str] = "career_page"

    def get_source_status(self) -> SourceStatus:
        if not self.source.config.get("urls"):
            return SourceStatus("not_configured", "Kariyer sayfası adresi girilmedi.", "Panelden sayfa adresi ekleyin.")
        return SourceStatus("active", "Şirketin kariyer sayfasındaki JobPosting verisi; robots.txt kurallarına uyulur.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        company = self.source.config.get("company")
        for start in self.source.config["urls"]:
            nodes = json_ld_nodes(await http.crawl(start))
            postings = [(n, start) for n in nodes if "JobPosting" in node_types(n)]
            linked = dict.fromkeys(
                urljoin(start, u)
                for n in nodes
                if "ListItem" in node_types(n)
                for u in [text_of(n, "url") or text_of(n.get("item"), "url", "@id") or (n["item"] if isinstance(n.get("item"), str) else None)]
                if u
            )
            complete = len(linked) <= MAX_LINKED_PAGES
            for url in [u for u in linked if is_allowed_url(u, self.source.allowed_hosts) and u != start][:MAX_LINKED_PAGES]:
                try:
                    postings += [(n, url) for n in json_ld_nodes(await http.crawl(url)) if "JobPosting" in node_types(n)]
                except FetchError as exc:
                    result.problems.append(exc)
                    complete = complete and exc.code == "not_found"
            jobs = [j for j in (parse_job_posting(n, url, company) for n, url in postings) if j]
            for job in jobs:
                job.scope = start[-120:]
            result.jobs += jobs
            if jobs and complete:  # hiç ilan yoksa sayfa yapısı değişmiş olabilir; mevcutlar korunur
                result.complete_scopes.add(start[-120:])
        if not result.jobs and not result.problems:
            result.problems.append(FetchError("no_postings", "Sayfada JobPosting verisi bulunamadı."))
        return result


class RssAdapter(JobSourceAdapter):
    kind: ClassVar[str] = "rss"

    def get_source_status(self) -> SourceStatus:
        if not self.source.config.get("urls"):
            return SourceStatus("not_configured", "RSS/Atom adresi girilmedi.", "Panelden besleme adresi ekleyin.")
        return SourceStatus("active", "Kaynağın yayınladığı RSS/Atom akışı; robots.txt kurallarına uyulur.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        for url in self.source.config["urls"]:
            result.jobs += self.parse(await http.crawl(url), self.source.config)
        return result

    @staticmethod
    def parse(content: str, config: Any) -> list[RawJob]:
        jobs = []
        for element in _xml(content.encode()).iter():
            if not isinstance(element.tag, str) or element.tag.rsplit("}", 1)[-1].lower() not in ("item", "entry"):
                continue
            item = _children(element)
            title, url = text_of(item, "title"), text_of(item, "link")
            if not (title and url):
                continue
            jobs.append(
                RawJob(
                    external_id=(text_of(item, "guid", "id") or url)[-200:],
                    url=url,
                    title=plain_text(title),
                    company=text_of(item, "company", "creator", "author") or config.get("company"),
                    description=text_of(item, "encoded", "description", "summary", "content"),
                    location=text_of(item, "location", "city") or config.get("location"),
                    in_turkey=config.get("in_turkey"),
                    published_at=parse_date(item.get("pubdate") or item.get("published") or item.get("updated")),
                )
            )
        return jobs


class PartnerFeedAdapter(JobSourceAdapter):
    """Koşulları otomatik toplamaya veya yeniden yayıma izin vermeyen platformlar. Gerekçeler Aralık 2026'da okundu.

    Yazılı izin alınana kadar kaynak kapalıdır ve hiçbir istek gönderilmez. Platform bir besleme adresi verdiğinde
    JOBHUB_PARTNER_<KOD>_FEED_URL (ve gerekiyorsa _FEED_TOKEN) girmek yeterlidir; schema.org JobPosting JSON'u ve
    Indeed biçimli XML desteklenir.
    """

    note: ClassVar[str]
    alternative: ClassVar[str] = "Aynı şirketin ilanı kendi kariyer sayfasından veya izin veren başka bir kaynaktan alınır."

    def get_source_status(self) -> SourceStatus:
        url = partner_setting(self.source.code, "FEED_URL")
        if not url:
            return SourceStatus("blocked_by_terms", self.note, self.alternative)
        if not is_allowed_url(url, [(urlsplit(url).hostname or "").lower()]):
            return SourceStatus("not_configured", "Besleme adresi geçerli bir HTTPS adresi değil.", self.alternative)
        return SourceStatus("active", "İş ortağı beslemesi yapılandırıldı.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        url = partner_setting(self.source.code, "FEED_URL")
        if not url:
            raise FetchError("pending_access", "İş ortağı erişimi yapılandırılmadı.")
        token = partner_setting(self.source.code, "FEED_TOKEN")
        response = await http.request("GET", url, headers={"Authorization": f"Bearer {token}"} if token else {})
        jobs = self.parse(response.content)
        if not jobs:
            raise FetchError("no_postings", "Beslemede ilan bulunamadı; mevcut ilanlar korunuyor.")
        return FetchResult(jobs, {""})

    @staticmethod
    def parse(content: bytes) -> list[RawJob]:
        if re.match(rb"\s*(?:\xef\xbb\xbf)?\s*<", content):
            return parse_job_xml(content)
        try:
            data = json.loads(content)
        except ValueError as exc:
            raise FetchError("invalid_payload", "Besleme JSON veya XML değil.") from exc
        nodes = [n for n in walk_json_ld(data) if "JobPosting" in node_types(n)]
        return [j for j in (parse_job_posting(n, None, None) for n in nodes) if j]


class KariyerNetAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "kariyer_net"
    note: ClassVar[str] = (
        "Genel koşullar içeriğin başka sitede yayımlanmasını ve habersiz bağlantı verilmesini yasaklıyor; yalnızca kişisel kullanıma izin var."
    )


class LinkedInAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "linkedin"
    note: ClassVar[str] = "robots.txt bütün sayfaları kapatıyor; açık izin olmadan otomatik erişim yasak."


class IndeedAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "indeed"
    note: ClassVar[str] = "Arama sayfası otomatik isteği reddediyor (HTTP 403); koşullar kazıyarak veri tabanı oluşturmayı yasaklıyor."


class ElemanNetAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "eleman_net"
    note: ClassVar[str] = "Kullanım koşulları ilanların kopyalanmasını, saklanmasını ve yeniden yayımlanmasını yazılı izne bağlıyor."


class SecretCVAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "secretcv"
    note: ClassVar[str] = "Kullanım koşulları yalnızca kişisel kullanıma izin veriyor, ticari kullanımı yasaklıyor."


class YenibirisAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "yenibiris"
    note: ClassVar[str] = "Kullanım koşulları içeriğin izinsiz olarak başka yerde yayımlanmasını yasaklıyor."


class IsinOlsunAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "isin_olsun"
    note: ClassVar[str] = "Üyelik sözleşmesi içeriğin yazılı izin olmadan kopyalanmasını ve dağıtılmasını yasaklıyor (Kariyer.net şirketi)."


class YouthallAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "youthall"
    note: ClassVar[str] = "Kullanım koşulları bot ve kazıyıcıyla veri toplanmasını açıkça yasaklıyor."


class TechcareerAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "techcareer"
    note: ClassVar[str] = "İlanlar Kariyer.net envanterinden geliyor; Kariyer.net koşulları yeniden yayımı yasaklıyor."


class WellfoundAdapter(PartnerFeedAdapter):
    kind: ClassVar[str] = "wellfound"
    note: ClassVar[str] = "Sayfalar bot doğrulaması kullanıyor; koşullar kazımayı yasaklıyor."


class PushAdapter(JobSourceAdapter):
    """RoTam API'sinin gönderdiği ilanlar (işveren ilanları, job-collector). Dışarıdan veri çekmez."""

    kind: ClassVar[str] = "push"

    def get_source_status(self) -> SourceStatus:
        return SourceStatus("push", "İlanlar RoTam API'sinden gönderilir.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        raise FetchError("push_only", "Bu kaynak yalnızca gönderimle güncellenir.")
