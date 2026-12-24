"""Ham ilanı ortak modele çevirir. Metinden çıkarılamayan alan boş bırakılır, tahmin edilmez."""

import re
from datetime import UTC, datetime
from decimal import Decimal, InvalidOperation

from app.schemas.job import NormalizedJob, RawJob
from app.utils.places import find_place, mentions_turkey, tidy_location
from app.utils.skills import extract_skills
from app.utils.text import fold, one_line, plain_text

_UNKNOWN_COMPANY = re.compile(r"^(?:sirket belirtilmedi|gizli(?: firma| sirket)?|confidential|firma adi gizli|n/?a|-)?$")
_LEGAL = re.compile(
    r"\b(?:anonim sirketi|limited sirketi|ltd\.? ?sti\.?|a\.? ?s\.?|as|ltd\.?|sti\.?|inc\.?|llc|gmbh|b\.?v\.?|plc|corp(?:oration)?\.?|"
    r"sanayi|san\.?|ticaret|tic\.?|ve|limited|sirketi|group|grup|grubu|turkiye|turkey)(?=\W|$)"
)
_EMPLOYMENT = [
    ("internship", r"\bstaj|\bintern(?:ship)?\b|trainee"),
    ("part_time", r"part[ _-]?time|yari zamanli"),
    ("freelance", r"freelance|serbest"),
    ("seasonal", r"seasonal|donemsel|sezonluk"),
    ("contract", r"contract|temporary|sozlesmeli|gecici|fixed[ _-]term|proje bazli"),
    ("full_time", r"full[ _-]?time|tam zamanli|permanent|surekli"),
]
_WORK = [
    ("hybrid", r"hybrid|hibrit"),
    ("remote", r"remote|uzaktan|evden|telecommut|home ?office"),
    ("onsite", r"on[ _-]?site|yerinde|ofis|is yerinde|in[ _-]office"),
]
_LEVEL = [
    ("lead", r"\blead\b|\bprincipal\b|\bstaff\b|\bhead of\b|\bdirector\b|direktor|\bmudur(?!\w*luk|\w* yardimci)|takim lider"),
    ("senior", r"\bsenior\b|\bsr\b|kidemli"),
    ("junior", r"\bjunior\b|\bjr\b|\bentry[ -]level\b|\bassociate\b|yeni mezun|new grad"),
    ("mid", r"\bmid\b|\bmid[ -](?:level|senior)\b|\bintermediate\b|orta kidem"),
    ("entry", r"deneyimsiz|tecrubesiz|no experience|vasifsiz"),
]
_NO_EXPERIENCE = re.compile(r"(?:deneyim|tecrube)(?:li olma\w*)? sart\w* (?:aranm\w+|yok|degil)|deneyimsiz|tecrubesiz|no experience (?:required|needed)")
_YEARS = [
    re.compile(r"(?:en az|minimum|min\.?|asgari|at least)\s*(\d{1,2})\s*\+?\s*(?:\([^)]{1,12}\)\s*)?(?:yil|sene|years?)"),
    re.compile(r"\b(\d{1,2})\s*\+\s*(?:yil|sene|years?)"),
    re.compile(r"\b(\d{1,2})\s*(?:-|–|ila|to)\s*\d{1,2}\s*(?:yil|sene|years?)(?=[\w\s,']{0,40}(?:deneyim|tecrube|experience))"),
    re.compile(r"\b(\d{1,2})\s*(?:yil|sene|years?)(?:lik| of)?\s+(?:[\w-]+\s+){0,3}(?:deneyim|tecrube|experience)"),
]
_EDUCATION = [
    ("Secondary", r"\b(?:lise|meslek lisesi|high school)\b[\w\s,/]{0,30}(?:mezun|diploma|graduate)|en az lise"),
    ("Associate", r"\bon ?lisans\b|meslek yuksek ?okul|\bmyo\b|associate(?:'s)? degree"),
    ("Bachelor", r"(?<!yuksek )(?<!yuksek)(?<!on )(?<!on)\blisans\b|universite\w*[\w\s,()/\-]{0,120}mezun|bachelor|\b(?:bs|ba|bsc)\b[ /].{0,12}degree"),
    ("Graduate", r"(?<!tercihen )(?:yuksek ?lisans|master(?:'s)? degree|\bmsc\b|\bdoktora\b|\bph\.?d\b)(?![\w\s,/]{0,40}(?:tercih|prefer|plus|arti))"),
]
_MONEY = re.compile(r"(\d{1,3}(?:[.,\s]\d{3})+|\d{4,7})(?:[.,]\d{2})?\s*(k\b)?")
_CURRENCY = [("TRY", r"₺|\btl\b|\btry\b"), ("EUR", r"€|\beur(?:o)?\b"), ("USD", r"\$|\busd\b"), ("GBP", r"£|\bgbp\b")]


def company_key(name: str | None) -> str | None:
    """Tüzel ekleri atar: 'Örnek Yazılım San. ve Tic. A.Ş.' ile 'Örnek Yazılım' aynı şirkettir."""
    folded = fold(name or "").strip()
    if _UNKNOWN_COMPANY.match(folded):
        return None
    stripped = re.sub(r"[^\w]+", " ", _LEGAL.sub(" ", folded)).strip()
    return (stripped or re.sub(r"[^\w]+", " ", folded).strip())[:250] or None


def title_key(title: str) -> str:
    cleaned = re.sub(r"\((?:[^)]*(?:m/f|f/m|e/k|k/e|remote|hybrid|hibrit|uzaktan)[^)]*)\)", " ", fold(title))
    return re.sub(r"[^\w+#.]+", " ", cleaned).strip()[:250]


def _first(rules: list[tuple[str, str]], text: str) -> str | None:
    return next((value for value, pattern in rules if re.search(pattern, text)), None)


def parse_salary(text: str | None) -> tuple[Decimal | None, Decimal | None, str | None]:
    if not text:
        return None, None, None
    folded = fold(text)
    currency = _first(_CURRENCY, folded)
    if currency is None or re.search(r"saat|hour|gunluk|per day", folded):
        return None, None, currency
    values = []
    for number, _ in _MONEY.findall(folded)[:2]:
        try:
            values.append(Decimal(re.sub(r"[.,\s]", "", number)))
        except InvalidOperation:
            continue
    if not values:
        return None, None, currency
    if re.search(r"yillik|annual|per year|/ ?yil|/ ?year", folded):
        values = [(v / 12).quantize(Decimal(1)) for v in values]
    return min(values), max(values) if len(values) > 1 else None, currency


def experience_months(text: str) -> int | None:
    folded = fold(text)
    if _NO_EXPERIENCE.search(folded):
        return 0
    years = [int(m.group(1)) for p in _YEARS for m in [p.search(folded)] if m]
    return min(years) * 12 if years and min(years) <= 15 else None


def _utc(value: datetime | None) -> datetime | None:
    if value is None:
        return None
    return value.replace(tzinfo=UTC) if value.tzinfo is None else value.astimezone(UTC)


def normalize(raw: RawJob, now: datetime) -> NormalizedJob:
    title = one_line(raw.title)
    description = plain_text(raw.description) or title
    folded_title = fold(title)
    location = one_line(raw.location)
    in_turkey = raw.in_turkey if raw.in_turkey is not None else mentions_turkey(location)
    location = tidy_location(location, in_turkey)
    city, district = find_place(location) if in_turkey else (None, None)
    work_model = _first(_WORK, fold(raw.work_model or "")) or _first(_WORK[:2], f"{folded_title} {fold(location)}")
    months = experience_months(description)
    employment = "internship" if re.search(_EMPLOYMENT[0][1], folded_title) else _first(_EMPLOYMENT, fold(raw.employment_type or ""))
    seniority = _first(_LEVEL, folded_title) or _first(_LEVEL, fold(raw.seniority or ""))
    if seniority is None and employment != "internship" and months is not None:
        seniority = "entry" if months == 0 else "junior" if months < 24 else "mid" if months < 60 else "senior"

    low, high, currency = raw.salary_min, raw.salary_max, (raw.currency or "").upper()[:3] or None
    if low is None and high is None:
        low, high, parsed_currency = parse_salary(raw.salary_text)
        currency = currency or parsed_currency
    elif raw.salary_period == "year":
        low, high = ((v / 12).quantize(Decimal(1)) if v is not None else None for v in (low, high))
    if low is not None and high is not None and low > high:
        low, high = high, low
    if low is None and high is None:
        currency = None

    published = _utc(raw.published_at) or now
    expires = _utc(raw.expires_at)
    logo = raw.company_logo if raw.company_logo and raw.company_logo.startswith("https://") and len(raw.company_logo) <= 1000 else None
    company = one_line(raw.company) or None
    return NormalizedJob(
        external_id=raw.external_id.strip()[:200],
        scope=raw.scope[:120],
        url=raw.url.strip(),
        title=title,
        company=company if company_key(company) else None,
        company_logo=logo,
        description=description,
        location=location or ("Türkiye" if in_turkey else "Belirtilmedi"),
        city=city,
        district=district,
        in_turkey=in_turkey,
        employment_type=employment,
        work_model=work_model,
        seniority=seniority,
        salary_min=low,
        salary_max=high,
        currency=currency,
        salary_text=one_line(raw.salary_text, 120) or None,
        experience_months=months,
        education_level=_first(_EDUCATION, fold(description)),
        skills=extract_skills(f"{title}\n{description}", raw.skills),
        sector=one_line(raw.sector, 100) or None,
        category_hint=raw.category_hint,
        published_at=min(published, now),
        expires_at=expires if expires and expires > min(published, now) else None,
    )
