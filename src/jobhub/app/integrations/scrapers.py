"""Otomatik okumaya izin veren sitelerin herkese açık ilan sayfaları.

Buraya yalnızca robots.txt'si ve kullanım koşulları engel koymayan kaynaklar eklenir. Bütün istekler Fetcher.crawl
üzerinden gider: robots.txt'ye uyulur, saniyede en çok bir istek atılır, bot doğrulaması veya giriş isteyen sayfa atlanır.
"""

import re
import time
from abc import abstractmethod
from collections.abc import Callable
from datetime import UTC, datetime, timedelta, timezone
from html import unescape
from typing import ClassVar
from urllib.parse import unquote, urljoin, urlsplit
from zlib import crc32

from bs4 import BeautifulSoup, Tag

from app.integrations.base import FetchResult, JobSourceAdapter, SourceConfig, SourceStatus, parse_date
from app.integrations.feeds import json_ld_nodes, node_types, parse_job_posting
from app.integrations.http import Fetcher, FetchError
from app.schemas.job import RawJob
from app.utils.places import find_place, mentions_turkey
from app.utils.text import fold, is_allowed_url

ISTANBUL = timezone(timedelta(hours=3))
# Bir çalıştırmada okumaya ayrılan süre. Kalan süre kayıt içindir; okunmayan sayfalar sonraki çalıştırmaya kalır.
READ_BUDGET_SECONDS = 12 * 60
# Bu hatalarda sitenin geri kalanı da okunmaz; ısrar edilmez.
_STOP = {"forbidden", "rate_limited", "bot_protection", "robots_denied", "robots_unavailable"}
_MAX_FAILURES = 5
# Değiştiği bilinemeyen ilan sayfası bu kadar çalıştırmada bir yeniden okunur.
_REREAD_EVERY = 7


def parse_day(value: str | None, *, end: bool = False) -> datetime | None:
    """'21.12.2026' (Türkiye saati). end=True günün sonunu verir; son başvuru günü dahildir."""
    match = re.search(r"\b(\d{1,2})\.(\d{1,2})\.(\d{4})\b", value or "")
    if not match:
        return None
    try:
        day = datetime(int(match[3]), int(match[2]), int(match[1]), tzinfo=ISTANBUL)
    except ValueError:
        return None
    return (day + timedelta(days=1) if end else day).astimezone(UTC)


def turkish_title(value: str) -> str:
    """'ESKİŞEHİR' → 'Eskişehir', 'IĞDIR' → 'Iğdır'."""
    words = value.replace("İ", "i").replace("I", "ı").lower().split()
    return " ".join(("İ" if w[0] == "i" else w[0].upper()) + w[1:] for w in words)


def _java_date(value: str) -> datetime | None:
    """'Sun Dec 20 02:00:00 UTC 2026'"""
    try:
        return datetime.strptime(value, "%a %b %d %H:%M:%S UTC %Y").replace(tzinfo=UTC)
    except ValueError:
        return None


def _text(node: Tag | None) -> str:
    return node.get_text(" ", strip=True) if node else ""


class DetailScraper(JobSourceAdapter):
    """Liste ve ilan sayfası ayrı olan siteler. Değişmeyen ilanın sayfası her seferinde yeniden istenmez."""

    needs_known: ClassVar[bool] = True

    def __init__(self, source: SourceConfig):
        super().__init__(source)
        self._deadline = time.monotonic() + READ_BUDGET_SECONDS

    @abstractmethod
    def read_detail(self, item: RawJob, page: str) -> RawJob | None: ...

    async def read_page(self, http: Fetcher, url: str) -> str:
        return await http.crawl(url)

    def _due(self, item: RawJob) -> bool:
        return crc32(item.external_id.encode()) % _REREAD_EVERY == self.source.cursor % _REREAD_EVERY

    async def collect(
        self, http: Fetcher, result: FetchResult, items: list[RawJob], scope: str, *, complete: bool, due: Callable[[RawJob], bool] | None = None
    ) -> None:
        """Yeni ve sırası gelen ilanların sayfasını okur. Bilinen bir ilan okunamazsa kapsam eksik sayılır: ilan kapanmaz,
        son görülme zamanı da ilerlemez; böylece sonraki çalıştırmada yeniden denenir."""
        due = due or self._due
        failures = 0
        stopped = False
        for item in items:
            known = item.external_id in self.source.known
            if known and not due(item):
                result.unchanged_ids.add(item.external_id)
                continue
            if stopped or time.monotonic() > self._deadline:
                complete = complete and not known
                continue
            try:
                job = self.read_detail(item, await self.read_page(http, item.url))
                if job is None:
                    raise FetchError("no_postings", f"{urlsplit(item.url).hostname}: ilan sayfası beklenen yapıda değil.")
            except FetchError as exc:
                if exc.code == "not_found":
                    continue
                complete = complete and not known
                result.problems.append(exc)
                failures += 1
                stopped = exc.code in _STOP or failures >= _MAX_FAILURES
                continue
            failures = 0
            result.jobs.append(job.model_copy(update={"scope": scope}))
        if items and complete:
            result.complete_scopes.add(scope)


class YirmiDortSaatteIsScraper(DetailScraper):
    """24 Saatte İş: ilan site haritası ve ilan sayfalarındaki schema.org verisi."""

    kind: ClassVar[str] = "24saatteis"
    SITEMAP: ClassVar[str] = "https://www.24saatteis.com/job-sitemap.xml"
    # İlanlar on beş gün yayında kalıyor; daha eski kayıtların süresi dolmuştur.
    MAX_AGE: ClassVar[timedelta] = timedelta(days=16)

    def get_source_status(self) -> SourceStatus:
        return SourceStatus("active", "Herkese açık site haritası ve ilan sayfaları; robots.txt bütün sayfalara izin veriyor.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        oldest = datetime.now(UTC) - self.MAX_AGE
        found: list[tuple[datetime, RawJob]] = []
        for url, stamp in re.findall(r"<loc>([^<]+)</loc>\s*<lastmod>([^<]+)</lastmod>", await http.crawl(self.SITEMAP)):
            url, changed = unescape(url).strip(), parse_date(stamp)
            if "/is-ilani/" in url and changed and changed > oldest:
                found.append((changed, RawJob(external_id=url.rstrip("/").rsplit("/", 1)[-1], url=url, title="-")))
        if not found:
            raise FetchError("no_postings", "Site haritasında güncel ilan bulunamadı; mevcut ilanlar korunuyor.")
        found.sort(key=lambda x: x[0], reverse=True)
        changes = {item.external_id: changed for changed, item in found}
        await self.collect(
            http,
            result,
            [item for _, item in found],
            "",
            complete=True,
            due=lambda item: changes[item.external_id] > self.source.known[item.external_id],
        )
        return result

    def read_detail(self, item: RawJob, page: str) -> RawJob | None:
        node = next((n for n in json_ld_nodes(page) if "JobPosting" in node_types(n)), None)
        job = parse_job_posting(node, item.url, None) if node else None
        return job.model_copy(update={"external_id": item.external_id, "url": item.url}) if job else None


class KocKariyerimScraper(DetailScraper):
    """Koç Topluluğu şirketlerinin ortak kariyer sitesi. Sayfadaki ilan sorumlusu adı kişisel veridir, alınmaz."""

    kind: ClassVar[str] = "koc_kariyerim"
    LIST: ClassVar[str] = "https://www.kockariyerim.com/jobAd/search?pageIndex={}"
    MAX_PAGES: ClassVar[int] = 20

    def get_source_status(self) -> SourceStatus:
        return SourceStatus("active", "Koç Topluluğu'nun herkese açık kariyer sayfaları; robots.txt kurallarına uyulur.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        items: dict[str, RawJob] = {}
        complete = False
        for page in range(1, self.MAX_PAGES + 1):
            batch = self.parse_list(await http.crawl(self.LIST.format(page)))
            fresh = {j.external_id: j for j in batch if j.external_id not in items}
            items |= fresh
            if not fresh:
                complete = True
                break
        if not items:
            raise FetchError("no_postings", "Koç Kariyerim listesinde ilan bulunamadı; mevcut ilanlar korunuyor.")
        await self.collect(http, result, list(items.values()), "", complete=complete)
        return result

    @staticmethod
    def parse_list(page: str) -> list[RawJob]:
        jobs = []
        for box in BeautifulSoup(page, "html.parser").select(".job-box-v3"):
            link, title = box.select_one('a[href*="/jobAd/"]'), _text(box.select_one("h4"))
            if link is None or not title:
                continue
            url = urljoin("https://www.kockariyerim.com", str(link["href"]))
            location = re.sub(r"\s*/\s*", ", ", _text(box.select_one(".portlet__body-label_location")))
            jobs.append(
                RawJob(
                    external_id=url.rsplit("/", 1)[-1],
                    url=url,
                    title=title,
                    company=_text(box.select_one("p.portlet__body-paragraph")) or None,
                    location=location or None,
                )
            )
        return jobs

    def read_detail(self, item: RawJob, page: str) -> RawJob | None:
        soup = BeautifulSoup(page, "html.parser")
        parts = [str(x) for x in soup.select("div.job-description-raw")]
        if not parts:
            return None
        description = "\n".join(dict.fromkeys(parts))
        deadline = re.search(r"bitis tarihi\W*(\d{1,2}\.\d{1,2}\.\d{4})", fold(soup.get_text(" ", strip=True)))
        # Topluluğun yurt dışı ilanları da var; konum yazmıyorsa açıklamada Türkiye geçmelidir.
        in_turkey = mentions_turkey(item.location) if item.location else mentions_turkey(description)
        return item.model_copy(
            update={"description": description, "in_turkey": in_turkey, "expires_at": parse_day(deadline[1] if deadline else None, end=True)}
        )


class CompanySitesScraper(DetailScraper):
    """Aynı altyapıyı kullanan şirketlerin kendi kariyer siteleri. Yeni şirket, ayarlara alan adı ekleyerek açılır."""

    def get_source_status(self) -> SourceStatus:
        if not self.source.config.get("companies"):
            return SourceStatus("not_configured", "Şirket listesi boş.", "Ayarlara şirketin kariyer sitesi alan adını ekleyin.")
        return SourceStatus("active", "Şirketlerin herkese açık kariyer sayfaları; robots.txt kurallarına uyulur.")

    @abstractmethod
    async def list_jobs(self, http: Fetcher, host: str, company: str) -> tuple[list[RawJob], bool]:
        """Şirketin ilanları ve listenin eksiksiz okunup okunmadığı."""

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        companies: dict[str, str] = self.source.config["companies"]
        for host, company in companies.items():
            try:
                if not is_allowed_url(f"https://{host}/", self.source.allowed_hosts):
                    raise FetchError("invalid_url", "alan adı bu kaynağın izinli adresleri arasında değil.")
                items, complete = await self.list_jobs(http, host, company)
            except FetchError as exc:
                result.problems.append(FetchError(exc.code, f"{company}: {exc}"))
                continue
            await self.collect(http, result, items, host, complete=complete)
        if result.problems and not result.jobs and not result.unchanged_ids:
            raise result.problems[0]
        return result


class HrPeakScraper(CompanySitesScraper):
    """HRPeak altyapısını kullanan şirketler."""

    kind: ClassVar[str] = "hrpeak"
    MAX_PAGES: ClassVar[int] = 30

    async def list_jobs(self, http: Fetcher, host: str, company: str) -> tuple[list[RawJob], bool]:
        items: dict[str, RawJob] = {}
        for page in range(self.MAX_PAGES):
            html = await http.crawl(f"https://{host}/jobs" + (f"?p={page}" if page else ""))
            items |= {j.external_id: j for j in self.parse_list(html, host, company)}
            if f"/jobs?p={page + 1}'" not in html and f'/jobs?p={page + 1}"' not in html:
                return list(items.values()), True
        return list(items.values()), False

    @staticmethod
    def parse_list(page: str, host: str, company: str) -> list[RawJob]:
        jobs = []
        for link in BeautifulSoup(page, "html.parser").select("a.PL[href]"):
            row = link.find_parent("tr")
            if row is None:
                continue
            url = urljoin(f"https://{host}/", str(link["href"]))
            location = re.sub(r"\s*/\s*", ", ", _text(row.select_one("span.location")))
            jobs.append(
                RawJob(
                    external_id=f"{host}:{urlsplit(url).path.strip('/').removesuffix('.job')}",
                    url=url,
                    title=_text(link),
                    company=_text(row.select_one("div.company")) or company,
                    location=location or None,
                    in_turkey=True,
                    published_at=parse_day(row.get_text(" ", strip=True)),
                )
            )
        return jobs

    def read_detail(self, item: RawJob, page: str) -> RawJob | None:
        body = BeautifulSoup(page, "html.parser").select_one("div.ilan")
        text = body.select_one("div.ilanMetni") if body else None
        if body is None or text is None:
            return None
        facts = " ".join(_text(x) for x in body.select("div.yayinTarih"))
        return item.model_copy(update={"description": str(text), "work_model": facts, "employment_type": facts})


class SuccessFactorsScraper(CompanySitesScraper):
    """SAP SuccessFactors kariyer siteleri: ilan adresleri site haritasından, bilgiler ilan sayfasından okunur."""

    kind: ClassVar[str] = "successfactors"

    async def list_jobs(self, http: Fetcher, host: str, company: str) -> tuple[list[RawJob], bool]:
        jobs = []
        for found in re.findall(r"<loc>\s*([^<\s]+)", await http.crawl(f"https://{host}/sitemap.xml")):
            url = unescape(found)
            match = re.search(r"/job/([^/]+)/(\d+)/?$", urlsplit(url).path)
            if match:
                # Adres "Şehir-Başlık" biçimindedir; sayfada konum yoksa şehir buradan bulunur.
                name = unquote(match[1]).replace("-", " ")
                jobs.append(RawJob(external_id=f"{host}:{match[2]}", url=url, title=name, company=company, location=name))
        return jobs, True

    async def read_page(self, http: Fetcher, url: str) -> str:
        return await http.crawl(url, redirects=2)

    def read_detail(self, item: RawJob, page: str) -> RawJob | None:
        soup = BeautifulSoup(page, "html.parser")

        def prop(name: str) -> str:
            node = soup.select_one(f'[itemprop="{name}"]')
            return (str(node.get("content") or "") or _text(node)).strip() if node else ""

        title = prop("title") or re.split(r"\s+(?:İş Ayrıntıları|Job Details)\s*\|", _text(soup.title))[0]
        body = soup.select_one(".jobdescription") or soup.select_one(".jobDisplayShell")
        if body is None or not title:
            return None
        for extra in body.select("script, style, a, button, h1, form, .aria-jobDescRegionHeader-hidden"):
            extra.decompose()
        for waiting in body.find_all(string=re.compile(r"^\s*(?:Lütfen bekleyin|Please wait)\.\.\.\s*$")):
            waiting.extract()
        text = _text(body)
        written = re.search(r"(?:İLAN TARİHİ|İlan Başlangıç Tarihi):\s*(\d{1,2}\.\d{1,2}\.\d{4})", text)
        american = re.search(r"JOB POSTING DATE:\s*(\d{1,2})/(\d{1,2})/(\d{2})\b", text)
        shown = written[1] if written else f"{american[2]}.{american[1]}.20{american[3]}" if american else None
        address = prop("streetAddress")
        city, district = find_place(item.location or "")
        in_turkey = address.endswith(", TR") if address else city is not None
        place = address.removesuffix(", TR") or ", ".join(p for p in (district, city) if p)
        return item.model_copy(
            update={
                "title": title,
                "description": str(body),
                "location": place or None,
                "in_turkey": in_turkey,
                "published_at": _java_date(prop("datePosted")) or parse_day(shown),
                "expires_at": _java_date(prop("validThrough")),
            }
        )


class BaykarScraper(DetailScraper):
    """Baykar kariyer sitesinin ana sayfasında yayımlanan ilanlar."""

    kind: ClassVar[str] = "baykar"
    HOME: ClassVar[str] = "https://kariyer.baykartech.com/tr/"

    def get_source_status(self) -> SourceStatus:
        return SourceStatus("active", "Herkese açık kariyer sayfası. Yalnızca ana sayfada listelenen ilanlar alınır.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        result = FetchResult()
        items = self.parse_list(await http.crawl(self.HOME))
        if not items:
            raise FetchError("no_postings", "Baykar kariyer sayfasında ilan bulunamadı; mevcut ilanlar korunuyor.")
        # Ana sayfa ilanların tamamını göstermez: buradan düşen ilan kapanmış sayılmaz, süresi dolunca kalkar.
        await self.collect(http, result, items, "", complete=False)
        return result

    @classmethod
    def parse_list(cls, page: str) -> list[RawJob]:
        jobs: dict[str, RawJob] = {}
        for link in BeautifulSoup(page, "html.parser").select('a[href*="/acik-pozisyonlar/detay/"]'):
            title = _text(link.select_one(".job-card-title"))
            url = urljoin(cls.HOME, str(link["href"]))
            slug = urlsplit(url).path.rstrip("/").rsplit("/", 1)[-1]
            if title:
                jobs[slug] = RawJob(external_id=slug, url=url, title=title, company="Baykar", in_turkey=True)
        return list(jobs.values())

    def read_detail(self, item: RawJob, page: str) -> RawJob | None:
        body = BeautifulSoup(page, "html.parser").select_one("div.internContentLeft")
        if body is None:
            return None
        for extra in body.select("h4, .tagContent, img, button"):
            extra.decompose()
        return item.model_copy(update={"description": str(body)})


_ISKUR_ROW = re.compile(
    r"data-url='([^']*)'\s+data-ilanno='([^']*)'\s+data-sontarih='([^']*)'\s+data-il='([^']*)'\s+data-acikissayi='([^']*)'\s+"
    r"data-isverentur='([^']*)'\s+data-calismasekli='([^']*)'\s+data-meslekler='([^']*)'"
)
_ISKUR_STATE = re.compile(r'<input type="hidden" name="(__\w+)"[^>]*?value="([^"]*)"')


class IskurScraper(JobSourceAdapter):
    """İŞKUR e-Şube açık iş arama sayfası, özel sektör ilanları.

    Liste sayfasındaki bilgiler herkese açıktır. İşyeri adı yalnızca üye girişiyle görünür; giriş yapılmaz ve şirket
    boş bırakılır. Liste yeniden eskiye sıralıdır: her çalıştırmada ilk sayfalar ve arşivin sıradaki bölümü okunur.
    Yayın tarihi listede yoktur; sayfanın "son 24 saat / 1 hafta / 15 gün" süzgeçlerindeki ilan sayısıyla sıradan bulunur.
    """

    kind: ClassVar[str] = "iskur"
    URL: ClassVar[str] = "https://esube.iskur.gov.tr/Istihdam/AcikIsIlanAra.aspx"
    PAGE_SIZE: ClassVar[int] = 15
    # Süzgeç değeri ve gün karşılığı. Aralığın eski ucu yazılır: ilan olduğundan yeni gösterilmez.
    _AGES: ClassVar[tuple[tuple[str, int], ...]] = (("2", 1), ("3", 7), ("4", 15))
    _SEARCH: ClassVar[str] = "ctl04$ctlAcikIsPageCommand$CommandItem_Search"
    _PAGER: ClassVar[str] = "ctl04$ctlDataPagerDetay$"

    def get_source_status(self) -> SourceStatus:
        return SourceStatus("active", "Herkese açık iş arama sayfası; giriş yapılmaz. İşyeri adı yalnızca İŞKUR üyelerine gösterildiği için alınmaz.")

    async def fetch_jobs(self, http: Fetcher) -> FetchResult:
        fresh, archive = int(self.source.config.get("fresh_pages", 25)), int(self.source.config.get("archive_pages", 125))
        deadline = time.monotonic() + READ_BUDGET_SECONDS
        form = self.form_fields(await http.crawl(self.URL)) | {"ctl04$ctlIlanTarihi": "1", "ctl04$IsyeriTuruRadios": "ozelSektorRadio"}
        now = datetime.now(UTC)
        ages = [(self.total(await self._search(http, form, value)), now - timedelta(days=days)) for value, days in self._AGES]
        page = await self._search(http, form, "1")
        jobs = self._dated(self.parse_list(page), 1, ages)
        if not jobs:
            raise FetchError("no_postings", "İŞKUR listesi beklenen yapıda değil; mevcut ilanlar korunuyor.")
        last = -(-self.total(page) // self.PAGE_SIZE)
        result = FetchResult(jobs, cursor=self.source.cursor)
        start = self.source.cursor + 1 if fresh < self.source.cursor + 1 <= last else fresh + 1
        numbers = [*range(2, min(fresh, last) + 1), *range(start, min(start + archive, last + 1))]
        for number in numbers:
            if time.monotonic() > deadline:
                break
            try:
                move = {"__EVENTTARGET": self._PAGER + "btnChangeCurrentPage", self._PAGER + "txtCurrentPage": str(number)}
                page = await self._post(http, form | self.state(page), move)
                shown = re.search(r'txtCurrentPage"[^>]*?value="(\d+)"', page)
                batch = self.parse_list(page)
                if not batch or not shown or int(shown[1]) != number:
                    raise FetchError("no_postings", f"İŞKUR {number}. sayfası beklenen yapıda değil.")
            except FetchError as exc:
                # Sayfalar önceki yanıta bağlı ilerler; okunanlar kaydedilir, kalan bölüm sonraki çalıştırmada denenir.
                result.problems.append(exc)
                break
            result.jobs += self._dated(batch, number, ages)
            if number > fresh:
                result.cursor = number
        return result

    async def _search(self, http: Fetcher, form: dict[str, str], age: str) -> str:
        return await self._post(http, form, {"__EVENTTARGET": self._SEARCH, "ctl04$ctlIlanTarihi": age})

    @staticmethod
    def total(page: str) -> int:
        match = re.search(r"Toplam Kayıt:\s*([\d.]+)", page)
        if not match:
            raise FetchError("no_postings", "İŞKUR kayıt sayısı okunamadı; mevcut ilanlar korunuyor.")
        return int(match[1].replace(".", ""))

    @classmethod
    def _dated(cls, jobs: list[RawJob], page: int, ages: list[tuple[int, datetime]]) -> list[RawJob]:
        first = (page - 1) * cls.PAGE_SIZE
        return [
            job.model_copy(update={"published_at": next((at for count, at in ages if rank < count), ages[-1][1]), "published_estimated": True})
            for rank, job in enumerate(jobs, first)
        ]

    async def _post(self, http: Fetcher, form: dict[str, str], values: dict[str, str]) -> str:
        return await http.crawl(self.URL, form=form | {"__EVENTARGUMENT": ""} | values)

    @staticmethod
    def state(page: str) -> dict[str, str]:
        return {name: unescape(value) for name, value in _ISKUR_STATE.findall(page)}

    @staticmethod
    def form_fields(page: str) -> dict[str, str]:
        """Arama formunun varsayılan değerleri. Üye girişi alanları gönderilmez."""
        form = BeautifulSoup(page, "html.parser").find("form")
        if not isinstance(form, Tag):
            raise FetchError("no_postings", "İŞKUR arama formu bulunamadı.")
        fields: dict[str, str] = {}
        for item in form.find_all(["input", "select"]):
            name, kind = str(item.get("name") or ""), item.get("type")
            if not name or "Login" in name or kind in ("submit", "button", "image", "password"):
                continue
            if item.name == "select":
                option = item.find("option", selected=True) or item.find("option")
                fields[name] = str(option.get("value") or "") if isinstance(option, Tag) else ""
            elif kind not in ("checkbox", "radio") or item.has_attr("checked"):
                fields[name] = str(item.get("value") or "")
        return fields

    @classmethod
    def parse_list(cls, page: str) -> list[RawJob]:
        jobs = []
        for match in _ISKUR_ROW.finditer(page):
            url, number, deadline, place, openings, employer, shift, title = (" ".join(unescape(x).split()) for x in match.groups())
            if fold(employer) != "ozel" or not number:
                continue
            where = re.search(r"\(([^()/]+)/([^()]+)\)", place)
            location = f"{turkish_title(where[2])}, {turkish_title(where[1])}" if where else ""
            facts = {
                "Meslek": title,
                "Açık pozisyon sayısı": openings,
                "Çalışma şekli": shift,
                "Çalışma yeri": location,
                "Başvuru kapsamı": place.split("(")[0].strip().removesuffix(" Başvuru"),
                "Son başvuru tarihi": deadline,
                "İŞKUR ilan numarası": number,
            }
            jobs.append(
                RawJob(
                    external_id=number,
                    url=re.sub(r"^http://", "https://", url),
                    title=title,
                    description="İŞKUR'da yayımlanan özel sektör iş ilanı.\n"
                    + "\n".join(f"{name}: {value}" for name, value in facts.items() if value)
                    + "\nİşyeri adı, aranan şartlar ve başvuru, ilanın İŞKUR sayfasında üye girişiyle görüntülenir.",
                    location=location or None,
                    in_turkey=True,
                    employment_type=shift,
                    expires_at=parse_day(deadline, end=True),
                )
            )
        return jobs
