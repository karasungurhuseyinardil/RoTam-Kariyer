"""Gerçek sayfalardan kısaltılmış örneklerle; ağa çıkmaz."""

import json
import re
from datetime import UTC, datetime, timedelta
from urllib.parse import parse_qs

import httpx
import pytest
from sqlalchemy import func, select, text

from app.integrations import registry
from app.integrations.base import SourceConfig
from app.integrations.http import Fetcher, FetchError
from app.integrations.scrapers import IskurScraper, parse_day, turkish_title
from app.models import JobSource, JobSourceLink
from app.services import sync

NOW = datetime.now(UTC)
SITEMAP = "https://www.24saatteis.com/job-sitemap.xml"


class Site:
    """Yol + sorguya göre yanıt verir, gelen istekleri kaydeder."""

    def __init__(self, routes):
        self.routes, self.seen = routes, []

    def __call__(self, request: httpx.Request) -> httpx.Response:
        url = str(request.url)
        self.seen.append(url)
        answer = self.routes(request) if callable(self.routes) else self.routes.get(url)
        if answer is None:
            return httpx.Response(404)
        return httpx.Response(answer) if isinstance(answer, int) else httpx.Response(200, text=answer)

    def fetcher(self) -> Fetcher:
        return Fetcher("RoTamKariyerBot/1.0", min_interval=0, transport=httpx.MockTransport(self))

    def pages(self) -> list[str]:
        return [u for u in self.seen if not u.endswith("robots.txt")]


@pytest.fixture(autouse=True)
def _no_wait(monkeypatch):
    async def ready(*_):
        return None

    monkeypatch.setattr(Fetcher, "_wait_turn", ready)


def make(code, **changes):
    seed = next(s for s in registry.SEEDS if s.code == code)
    return registry.ADAPTERS[seed.adapter](SourceConfig(code, seed.hosts, {**seed.config, **changes.pop("config", {})}, **changes))


async def run(adapter, site):
    async with site.fetcher() as http:
        result = await adapter.fetch_jobs(http)
    jobs = [adapter.normalize_job(j, NOW) for j in result.jobs]
    assert [p for j in jobs for p in adapter.validate_job(j, NOW)] == []
    return result, jobs


def test_turkish_dates_and_names():
    assert parse_day("Yayın: 21.12.2026") == datetime(2026, 12, 20, 21, tzinfo=UTC)
    assert parse_day("22.01.2027", end=True) == datetime(2027, 1, 22, 21, tzinfo=UTC)
    assert parse_day("31.02.2027") is None and parse_day(None) is None
    assert turkish_title("IĞDIR") == "Iğdır" and turkish_title("DÜZCE İLİ") == "Düzce İli"


# --- İŞKUR

DEADLINE = (NOW + timedelta(days=20)).strftime("%d.%m.%Y")


def iskur_page(number: int, total: int = 90) -> str:
    rows = "".join(
        f"""<a data-url='http://esube.iskur.gov.tr/Istihdam/AcikIsIlanDetay.aspx?uiID=k{number}x{i}%3d%3d'
            data-ilanno='{number:05}{i:03}'
            data-sontarih='{DEADLINE}'
            data-il='İlçe Geneli Başvuru  (ESKİŞEHİR / ODUNPAZARI) '
            data-acikissayi='2'
            data-isverentur='{"Kamu" if i == 2 else "Özel"}'
            data-calismasekli='Tam Zamanlı'
            data-meslekler='Kaynak&#231;ı (Gazaltı)' >"""
        for i in range(3)
    )
    return f"""<form><input type="hidden" name="__VIEWSTATE" id="__VIEWSTATE" value="s{number}" />
        <input name="ctl04$ctlLoginSifre" type="password" /><input name="ctl04$ctlLoginTc" value="" />
        <input type="radio" name="ctl04$IsyeriTuruRadios" value="ozelSektorRadio" checked="checked" />
        <select name="ctl04$ctlIl"><option value="">Hepsi</option><option value="6">ANKARA</option></select>
        <input name="ctl04$ctlDataPagerDetay$txtCurrentPage" type="text" value="{number}" /></form>{rows} Sayfaya Git </a> - Toplam Kayıt: {total}</span>"""


def iskur_site(fail_at: int | None = None) -> tuple[Site, list[dict[str, str]]]:
    forms: list[dict[str, str]] = []

    def answer(request: httpx.Request):
        if request.url.path == "/robots.txt":
            return "User-agent: *\nDisallow: /Istihdam/Meslek.aspx"
        if request.method == "GET":
            return iskur_page(0)
        form = {k: v[0] for k, v in parse_qs(request.content.decode(), keep_blank_values=True).items()}
        forms.append(form)
        page = 1 if form["__EVENTTARGET"].endswith("Search") else int(form["ctl04$ctlDataPagerDetay$txtCurrentPage"])
        total = {"2": 10, "3": 20, "4": 40}.get(form["ctl04$ctlIlanTarihi"], 90)
        return 503 if page == fail_at else iskur_page(page, total)

    return Site(answer), forms


async def test_iskur_reads_public_list_without_logging_in():
    site, forms = iskur_site()
    result, jobs = await run(make("iskur", config={"fresh_pages": 2, "archive_pages": 2}), site)
    assert len(jobs) == 8 and result.cursor == 4 and result.complete_scopes == set()
    assert [f["__VIEWSTATE"] for f in forms] == ["s0", "s0", "s0", "s0", "s1", "s2", "s3"]
    assert [round((NOW - jobs[i].published_at) / timedelta(days=1)) for i in (0, 2, 4, 6)] == [1, 7, 15, 15]
    assert all(j.published_estimated for j in result.jobs)
    assert not any("Login" in name for f in forms for name in f)
    job = jobs[0]
    assert (job.title, job.location, job.city) == ("Kaynakçı (Gazaltı)", "Odunpazarı, Eskişehir", "Eskişehir")
    assert job.url == "https://esube.iskur.gov.tr/Istihdam/AcikIsIlanDetay.aspx?uiID=k1x0%3d%3d"
    assert job.company is None and "üye girişiyle" in job.description and job.employment_type == "full_time"
    assert job.expires_at and job.expires_at.strftime("%d.%m.%Y") == DEADLINE


@pytest.mark.parametrize(("cursor", "pages", "after"), [(4, ["2", "5", "6"], 6), (6, ["2", "3", "4"], 4), (500, ["2", "3", "4"], 4)])
async def test_iskur_continues_where_it_stopped(cursor, pages, after):
    site, forms = iskur_site()
    result, _ = await run(make("iskur", config={"fresh_pages": 2, "archive_pages": 2}, cursor=cursor), site)
    assert [f["ctl04$ctlDataPagerDetay$txtCurrentPage"] for f in forms[4:]] == pages and result.cursor == after


async def test_iskur_keeps_what_it_read_when_a_page_fails(monkeypatch):
    async def ready(*_):
        return None

    monkeypatch.setattr("app.integrations.http.asyncio.sleep", ready)
    site, _ = iskur_site(fail_at=4)
    result, jobs = await run(make("iskur", config={"fresh_pages": 2, "archive_pages": 3}), site)
    assert len(jobs) == 6 and result.cursor == 3 and [p.code for p in result.problems] == ["http_error"]


def test_iskur_page_without_a_form_is_reported():
    with pytest.raises(FetchError, match="form"):
        IskurScraper.form_fields("<html>Bakım çalışması</html>")


# --- 24 Saatte İş


def posting(key: str, **extra) -> str:
    node = {
        "@type": "JobPosting",
        "title": "Bulaşıkçı",
        "description": "<p>Deneyimli bulaşıkçı aranıyor.</p>",
        "datePosted": (NOW - timedelta(days=1)).isoformat(),
        "validThrough": (NOW + timedelta(days=14)).isoformat(),
        "url": f"https://www.24saatteis.com/is-ilani/bulasikci/istanbul/{key}",
        "hiringOrganization": {"name": "Örnek Lokanta"},
        "jobLocation": {"address": {"addressLocality": "Şişli", "addressRegion": "İstanbul", "addressCountry": "TR"}},
        **extra,
    }
    return f'<script type="application/ld+json">{{"@type":"Organization"}}</script><script type="application/ld+json">{json.dumps(node)}</script>'


def sitemap(**ages: float) -> str:
    return "".join(
        f"<url><loc>https://www.24saatteis.com/is-ilani/bulasikci/istanbul/{k}</loc><lastmod>{(NOW - timedelta(days=d)).isoformat()}</lastmod></url>"
        for k, d in ages.items()
    )


def day_site(**ages: float) -> Site:
    return Site({SITEMAP: sitemap(**ages), **{f"https://www.24saatteis.com/is-ilani/bulasikci/istanbul/{k}": posting(k) for k in ages}})


async def test_24saatteis_reads_new_and_changed_pages_only():
    site = day_site(yeni=0.1, degisen=0.5, ayni=5, eski=40)
    result, jobs = await run(make("24saatteis", known={"degisen": NOW - timedelta(days=1), "ayni": NOW - timedelta(days=1)}), site)
    assert [j.external_id for j in jobs] == ["yeni", "degisen"] and result.unchanged_ids == {"ayni"} and result.complete_scopes == {""}
    assert (jobs[0].company, jobs[0].city, jobs[0].district) == ("Örnek Lokanta", "İstanbul", "Şişli")
    assert len(site.pages()) == 3


async def test_blocked_site_is_left_alone_and_known_jobs_stay():
    site = Site({SITEMAP: sitemap(a=0.1, b=0.2, c=0.3), **{f"https://www.24saatteis.com/is-ilani/bulasikci/istanbul/{k}": 403 for k in "abc"}})
    result, jobs = await run(make("24saatteis", known={"b": NOW - timedelta(days=9)}), site)
    assert jobs == [] and [p.code for p in result.problems] == ["forbidden"]
    assert result.unchanged_ids == set() and result.complete_scopes == set()  # b kapanmaz, sonraki turda yeniden denenir
    assert len(site.pages()) == 2  # ilk 403'ten sonra ısrar edilmez


async def test_sync_touches_unchanged_and_closes_removed(db):
    source = await db.scalar(select(JobSource).where(JobSource.code == "24saatteis"))
    assert (source.interval_minutes, source.stale_after_days, source.cursor) == (180, 14, 0)
    assert await sync.sync_source("24saatteis", "manual", day_site(a=1, b=1, c=1).fetcher()) == "succeeded"
    before = await db.scalar(select(func.min(JobSourceLink.last_seen_at)))
    second = day_site(a=1, b=1)
    assert await sync.sync_source("24saatteis", "manual", second.fetcher()) == "succeeded"
    assert second.pages() == [SITEMAP]
    await db.rollback()
    rows = (
        await db.execute(select(JobSourceLink.external_id, JobSourceLink.is_active, JobSourceLink.last_seen_at > before).order_by(JobSourceLink.external_id))
    ).all()
    assert [tuple(r) for r in rows] == [("a", True, True), ("b", True, True), ("c", False, False)]
    row = (await db.execute(text("SELECT fetched, unchanged, deactivated FROM jobhub.source_sync_history ORDER BY started_at DESC LIMIT 1"))).one()
    assert tuple(row) == (2, 2, 1)
    await db.refresh(source)
    assert source.cursor == 2


# --- Şirket siteleri

KOC = "https://www.kockariyerim.com"


def koc_box(key: str, title: str, place: str = "") -> str:
    return f"""<div class="job-box-v3"><h4> {title} </h4><p class="portlet__body-paragraph"> Beko </p>
        <label class="portlet__body-label_location">{place}</label><a href="/jobAd/beko-{key}/{key}">Detayı Gör</a></div>"""


async def test_koc_kariyerim_leaves_contact_person_out():
    detail = """<h1 class="job-title">x</h1><p>İlan Sorumlusu: Ayşe Yılmaz</p><p>İLAN BİTİŞ TARİHİ: %s</p>
        <div class="job-description"><div class="job-description-raw"><p>%s</p></div></div>"""
    site = Site(
        {
            f"{KOC}/jobAd/search?pageIndex=1": koc_box("a", "Mühendis", "Bursa/ Türkiye") + koc_box("b", "Engineer") + koc_box("c", "Analyst"),
            f"{KOC}/jobAd/search?pageIndex=2": "<div></div>",
            f"{KOC}/jobAd/beko-a/a": detail % (DEADLINE, "Üretim hattı"),
            f"{KOC}/jobAd/beko-b/b": detail % (DEADLINE, "Located in Ankara"),
            f"{KOC}/jobAd/beko-c/c": detail % (DEADLINE, "Located in Milan"),
        }
    )
    result, jobs = await run(make("koc-kariyerim"), site)
    assert [(j.title, j.company, j.city, j.in_turkey) for j in jobs] == [
        ("Mühendis", "Beko", "Bursa", True),
        ("Engineer", "Beko", None, True),
        ("Analyst", "Beko", None, False),
    ]
    assert "Ayşe" not in "".join(j.model_dump_json() for j in jobs) and jobs[0].expires_at and result.complete_scopes == {""}


def hr_row(key: str, company: str = "") -> str:
    return f"""<tr><td><a class="PL" href="/{key}.job">TEKNİKER</a><span class="location">Fatih / İstanbul</span>{company}</td><td>21.12.2026</td></tr>"""


async def test_hrpeak_reads_every_page_and_survives_one_broken_company():
    detail = """<div class="ilan"><h3>T</h3><div class="yayinTarih">Çalışma Yeri: Hibrit</div><div class="ilanMetni"><p>Görev tanımı</p></div></div>"""
    site = Site(
        {
            "https://medipol.hrpeak.com/jobs": hr_row("a", "<div class=company>MEDİPOL HASTANESİ</div>") + "<a href='/jobs?p=1'>2</a>",
            "https://medipol.hrpeak.com/jobs?p=1": hr_row("b") + "<a href='/jobs'>1</a>",
            "https://medipol.hrpeak.com/a.job": detail,
            "https://medipol.hrpeak.com/b.job": detail,
            "https://tei.hrpeak.com/jobs": 403,
        }
    )
    companies = {"medipol.hrpeak.com": "Medipol", "tei.hrpeak.com": "TEI", "baska.example.com": "Başka"}
    result, jobs = await run(make("hrpeak-tr", config={"companies": companies}), site)
    assert [(j.company, j.district, j.work_model) for j in jobs] == [("MEDİPOL HASTANESİ", "Fatih", "hybrid"), ("Medipol", "Fatih", "hybrid")]
    assert result.complete_scopes == {"medipol.hrpeak.com"} and [p.code for p in result.problems] == ["forbidden", "invalid_url"]
    assert not any("example.com" in u for u in site.seen)


async def test_baykar_never_closes_jobs_from_a_partial_list():
    base = "https://kariyer.baykartech.com/tr/"
    site = Site(
        {
            base: '<a href="/tr/acik-pozisyonlar/detay/kaynakci"><h4 class="job-card-title">Kaynakçı</h4></a><a href="/tr/acik-pozisyonlar/detay/kaynakci">İncele</a>',
            base
            + "acik-pozisyonlar/detay/kaynakci": '<div class="internContentLeft"><h4>Kaynakçı</h4><div class="tagContent">Welder</div><p>TIG kaynağı yapmak</p></div>',
        }
    )
    result, jobs = await run(make("baykar"), site)
    assert [(j.title, j.company, j.description) for j in jobs] == [("Kaynakçı", "Baykar", "TIG kaynağı yapmak")] and result.complete_scopes == set()


@pytest.mark.parametrize("code", ["24saatteis", "koc-kariyerim", "hrpeak-tr", "baykar", "iskur"])
async def test_changed_page_structure_is_an_error_not_an_empty_success(code):
    site = Site(lambda request: "User-agent: *\nDisallow:" if request.url.path == "/robots.txt" else "<form></form>")
    if code == "hrpeak-tr":
        result, _ = await run(make(code), site)
        assert not result.complete_scopes and not result.jobs
        return
    with pytest.raises(FetchError):
        await run(make(code), site)


async def test_robots_rules_apply_to_forms_too():
    site = Site(lambda request: "User-agent: *\nDisallow: /Istihdam/" if request.url.path == "/robots.txt" else iskur_page(1))
    with pytest.raises(FetchError, match=re.escape("robots.txt")):
        await run(make("iskur"), site)
    assert site.pages() == []


async def test_successfactors_follows_redirects_only_inside_the_site():
    base = "https://careers.borusan.com"
    old = '<h1>x</h1><span itemprop="streetAddress">İzmir, TR</span><meta itemprop="datePosted" content="Sun Dec 20 02:00:00 UTC 2026"><span itemprop="title">Uzman</span><div class="jobdescription"><p>Görev</p></div>'
    new = '<title>Bütçe Müdürü İş Ayrıntıları | Borusan</title><div class="jobDisplayShell"><script>var a</script><a>Şimdi Başvur</a><i>Lütfen bekleyin...</i><b>JOB POSTING DATE:</b> <b>12/22/26</b><p>Bütçe hazırlamak</p></div>'

    def answer(request: httpx.Request):
        path = request.url.path
        if path == "/sitemap.xml":
            return (
                "".join(f"<loc>{base}/job/{p}/</loc>" for p in ("İzmir-Uzman/1", "Bursa-Bütçe-Müdürü/2", "Milano-Analyst/3", "Ankara-Kaçak/4"))
                + f"<loc>{base}/about/</loc>"
            )
        return {
            "/job/İzmir-Uzman/1/": old,
            "/job/Bursa-Bütçe-Müdürü/22-tr_TR/": new,
            "/job/Milano-Analyst/3/": new,
            "/robots.txt": "User-agent: *\nDisallow: /services/",
        }.get(path)

    site = Site(answer)
    moves = {"2": "/job/Bursa-Bütçe-Müdürü/22-tr_TR/", "4": "https://example.com/job/4/"}

    def handle(request: httpx.Request) -> httpx.Response:
        key = request.url.path.rstrip("/").rsplit("/", 1)[-1]
        return httpx.Response(302, headers={"location": moves[key].encode()}) if key in moves else site(request)

    http = Fetcher("RoTamKariyerBot/1.0", min_interval=0, transport=httpx.MockTransport(handle))
    adapter = make("successfactors-tr", config={"companies": {"careers.borusan.com": "Borusan"}})
    async with http:
        result = await adapter.fetch_jobs(http)
    jobs = [adapter.normalize_job(j, NOW) for j in result.jobs]
    assert [(j.title, j.city, j.in_turkey, j.description) for j in jobs] == [
        ("Uzman", "İzmir", True, "Görev"),
        ("Bütçe Müdürü", "Bursa", True, "JOB POSTING DATE: 12/22/26Bütçe hazırlamak"),
        ("Bütçe Müdürü", None, False, "JOB POSTING DATE: 12/22/26Bütçe hazırlamak"),
    ]
    assert [j.published_at for j in result.jobs[:2]] == [datetime(2026, 12, 20, 2, tzinfo=UTC), datetime(2026, 12, 21, 21, tzinfo=UTC)]
    assert [p.code for p in result.problems] == ["http_error"] and not any("example.com" in u for u in site.seen)
