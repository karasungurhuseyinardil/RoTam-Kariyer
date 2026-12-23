#!/usr/bin/env python3
"""
RoTam Kariyer - Izinli ve Acik Kaynak Is Ilani Toplayicisi.

Yalnizca herkese acik ATS API'lerini (Workable, Recruitee, Lever, Greenhouse, SmartRecruiters, Ashby),
acik RSS/Atom akislarini ve robots.txt kurallarina uyan kurumsal kariyer sayfalarindaki
schema.org/JobPosting (JSON-LD) verilerini toplar; RoTam API'sine aktarir.

Izinsiz scraping'i yasaklayan veya giris/anti-bot korumasi bulunan portallari atlar;
hicbir erisim engelini veya CAPTCHA/WAF korumasini asmaya calismaz.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import html
import json
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import urllib.robotparser
import xml.etree.ElementTree as ET
from dataclasses import asdict, dataclass
from datetime import datetime, timezone
from html.parser import HTMLParser
from typing import Any

USER_AGENT = "RoTamKariyerBot/1.0"
DEFAULT_API_URL = "https://rotam-api-2zr2.onrender.com"
MAX_RESPONSE_BYTES = 8 * 1024 * 1024

RESTRICTED_HOST_SUFFIXES = (
    "linkedin.com",
    "kariyer.net",
    "indeed.com",
    "glassdoor.com",
    "yenibiris.com",
    "eleman.net",
    "secretcv.com",
)

ANTIBOT_MARKERS = (
    "cf-turnstile",
    "g-recaptcha",
    "hcaptcha",
    "just a moment...",
    "attention required! | cloudflare",
    "verify you are human",
)

TURKEY_HINTS = (
    "turkiye", "turkey", "istanbul", "ankara", "izmir", "bursa", "antalya", "adana",
    "konya", "gaziantep", "kocaeli", "mersin", "kayseri", "eskisehir", "diyarbakir",
    "samsun", "denizli", "sakarya", "mugla", "tekirdag", "trabzon", "aydin", "manisa",
    "hatay", "balikesir", "sanliurfa", "kahramanmaras", "van", "erzurum", "malatya",
)

HTML_TAG_RE = re.compile(r"<[^>]+>", re.DOTALL)
MULTI_SPACE_RE = re.compile(r"\s{2,}")
TR_FOLD_MAP = str.maketrans("çğıöşüÇĞİÖŞÜıİ", "cgiosuCGIOSUiI")


def fold_tr(text: str) -> str:
    return text.translate(TR_FOLD_MAP).lower()


def clean_html(raw: str | None, max_len: int = 10000) -> str:
    if not raw:
        return ""
    stripped = HTML_TAG_RE.sub(" ", raw)
    decoded = html.unescape(stripped)
    normalized = MULTI_SPACE_RE.sub(" ", decoded).strip()
    return normalized[:max_len]


def is_turkey_place(text: str | None) -> bool:
    if not text:
        return False
    folded = fold_tr(text)
    return any(re.search(rf"\b{re.escape(hint)}\b", folded) for hint in TURKEY_HINTS)


def short_id(raw: str) -> str:
    return hashlib.sha256(raw.encode("utf-8")).hexdigest()[:32]


def is_restricted_host(host: str) -> bool:
    host_l = host.lower().strip(".")
    return any(host_l == s or host_l.endswith("." + s) for s in RESTRICTED_HOST_SUFFIXES)


def validate_public_https_url(url: str | None, allowed_host: str | None = None) -> bool:
    if not url or len(url) > 2048:
        return False
    parsed = urllib.parse.urlparse(url)
    if parsed.scheme != "https" or not parsed.netloc or parsed.username or parsed.password:
        return False
    host = (parsed.hostname or "").lower()
    if not host or "." not in host or is_restricted_host(host):
        return False
    if allowed_host and host != allowed_host.lower():
        return False
    return True


def normalize_iso_date(raw: str | None, now: datetime) -> str | None:
    if not raw:
        return None
    text = raw.strip()
    if not text:
        return None
    if text.isdigit():
        ts = int(text)
        if ts > 10_000_000_000:
            ts //= 1000
        dt = datetime.fromtimestamp(ts, tz=timezone.utc)
        return min(dt, now).isoformat()
    try:
        dt = datetime.fromisoformat(text.replace("Z", "+00:00"))
        if dt.tzinfo is None:
            dt = dt.replace(tzinfo=timezone.utc)
        return min(dt.astimezone(timezone.utc), now).isoformat()
    except ValueError:
        return None


def map_employment_type(raw: str | None) -> str:
    val = (raw or "").strip().lower().replace("_", "-")
    if "part" in val or "yari" in val:
        return "Yarı zamanlı"
    if "intern" in val or "staj" in val:
        return "Staj"
    if "contract" in val or "temp" in val or "sozlesme" in val:
        return "Sözleşmeli"
    return "Tam zamanlı"


def map_work_model(raw: str | None, telecommuting: bool = False) -> str:
    val = (raw or "").strip().lower()
    if telecommuting or "remote" in val or "telecommute" in val or "uzaktan" in val:
        return "Uzaktan"
    if "hybrid" in val or "hibrit" in val:
        return "Hibrit"
    if "site" in val or "yerinde" in val or "office" in val:
        return "Yerinde"
    return "Belirtilmedi"


@dataclass
class NormalizedJob:
    sourceCode: str
    sourceName: str
    allowedHost: str
    externalId: str
    title: str
    company: str
    description: str
    location: str
    salaryRange: str | None
    employmentType: str
    workModel: str
    experienceLevel: str | None
    originalUrl: str
    publishedAt: str | None
    applicationDeadline: str | None
    inTurkey: bool


class _SameHostRedirectHandler(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        resolved = urllib.parse.urljoin(req.full_url, newurl)
        src_host = (urllib.parse.urlparse(req.full_url).hostname or "").lower()
        dst = urllib.parse.urlparse(resolved)
        if dst.scheme != "https" or (dst.hostname or "").lower() != src_host:
            raise urllib.error.URLError("Guvenlik nedeni ile farkli alan adina yonlendirme engellendi.")
        return super().redirect_request(req, fp, code, msg, headers, resolved)


class _JsonLdExtractor(HTMLParser):
    def __init__(self) -> None:
        super().__init__()
        self._in_jsonld = False
        self._buf: list[str] = []
        self.blocks: list[str] = []

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        if tag.lower() == "script":
            attr_map = {k.lower(): (v or "").lower() for k, v in attrs}
            if "application/ld+json" in attr_map.get("type", ""):
                self._in_jsonld = True
                self._buf.clear()

    def handle_data(self, data: str) -> None:
        if self._in_jsonld:
            self._buf.append(data)

    def handle_endtag(self, tag: str) -> None:
        if tag.lower() == "script" and self._in_jsonld:
            self.blocks.append("".join(self._buf))
            self._in_jsonld = False
            self._buf.clear()


class SafeHttpClient:
    def __init__(self, delay_seconds: float = 1.0, timeout: float = 20.0) -> None:
        self.delay_seconds = max(0.0, delay_seconds)
        self.timeout = timeout
        self._opener = urllib.request.build_opener(_SameHostRedirectHandler())
        self._robots_cache: dict[str, tuple[urllib.robotparser.RobotFileParser | None, float]] = {}
        self._last_hit: dict[str, float] = {}

    def _throttle(self, host: str, min_delay: float) -> None:
        wait = max(self.delay_seconds, min_delay)
        if wait <= 0:
            return
        last = self._last_hit.get(host)
        if last is not None:
            elapsed = time.monotonic() - last
            if elapsed < wait:
                time.sleep(wait - elapsed)
        self._last_hit[host] = time.monotonic()

    def get_text(self, url: str) -> tuple[int, str]:
        parsed = urllib.parse.urlparse(url)
        host = (parsed.hostname or "").lower()
        if parsed.scheme != "https" or not host or is_restricted_host(host):
            raise ValueError(f"Izin verilmeyen veya gecersiz HTTPS adresi: {url}")
        req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json, application/xml, text/html"})
        with self._opener.open(req, timeout=self.timeout) as resp:
            raw = resp.read(MAX_RESPONSE_BYTES)
            charset = resp.headers.get_content_charset() or "utf-8"
            return resp.status, raw.decode(charset, errors="replace")

    def check_robots(self, url: str) -> tuple[bool, float]:
        parsed = urllib.parse.urlparse(url)
        base = f"{parsed.scheme}://{parsed.netloc}"
        cached = self._robots_cache.get(base)
        if cached is None:
            rp = urllib.robotparser.RobotFileParser()
            robots_url = f"{base}/robots.txt"
            delay = 0.0
            try:
                _, body = self.get_text(robots_url)
                rp.parse(body.splitlines())
                c_delay = rp.crawl_delay(USER_AGENT) or rp.crawl_delay("*")
                if isinstance(c_delay, (int, float)):
                    delay = float(c_delay)
                cached = (rp, delay)
            except urllib.error.HTTPError as err:
                if err.code == 404:
                    rp.allow_all = True
                    cached = (rp, 0.0)
                else:
                    cached = (None, 0.0)
            except Exception:
                cached = (None, 0.0)
            self._robots_cache[base] = cached

        rp, delay = cached
        if rp is None:
            return False, delay
        return rp.can_fetch(USER_AGENT, url), delay

    def get_respecting_robots(self, url: str) -> str:
        allowed, robots_delay = self.check_robots(url)
        if not allowed:
            raise PermissionError(f"robots.txt kurali bu adres icin izin vermiyor: {url}")
        host = (urllib.parse.urlparse(url).hostname or "").lower()
        self._throttle(host, robots_delay)
        _, body = self.get_text(url)
        lowered = body[:8192].lower()
        if any(marker in lowered for marker in ANTIBOT_MARKERS):
            raise PermissionError(f"Anti-bot/CAPTCHA duvarina rastlandi, sayfa atlaniyor: {url}")
        return body

    def get_json(self, url: str) -> Any:
        host = (urllib.parse.urlparse(url).hostname or "").lower()
        self._throttle(host, 0.0)
        _, body = self.get_text(url)
        return json.loads(body)


def _iter_jsonld_job_objects(node: Any) -> list[dict[str, Any]]:
    found: list[dict[str, Any]] = []
    if isinstance(node, list):
        for item in node:
            found.extend(_iter_jsonld_job_objects(item))
    elif isinstance(node, dict):
        typ = node.get("@type")
        types = typ if isinstance(typ, list) else [typ]
        if any(isinstance(t, str) and t.endswith("JobPosting") for t in types):
            found.append(node)
        if "@graph" in node:
            found.extend(_iter_jsonld_job_objects(node["@graph"]))
    return found


def _extract_jsonld_location(item: dict[str, Any]) -> str:
    loc = item.get("jobLocation")
    if isinstance(loc, list) and loc:
        loc = loc[0]
    if isinstance(loc, dict):
        addr = loc.get("address")
        if isinstance(addr, dict):
            parts = [addr.get("addressLocality"), addr.get("addressRegion"), addr.get("addressCountry")]
            text = ", ".join(str(p).strip() for p in parts if p)
            if text:
                return text[:250]
        if isinstance(addr, str) and addr.strip():
            return addr.strip()[:250]
    return "Türkiye"


def _extract_jsonld_salary(item: dict[str, Any]) -> str | None:
    sal = item.get("baseSalary")
    if not isinstance(sal, dict):
        return None
    currency = str(sal.get("currency") or "").strip()
    val = sal.get("value")
    if isinstance(val, dict):
        min_v, max_v, exact_v = val.get("minValue"), val.get("maxValue"), val.get("value")
        if min_v is not None or max_v is not None:
            return f"{min_v or '?'}-{max_v or '?'} {currency}".strip()[:120]
        if exact_v is not None:
            return f"{exact_v} {currency}".strip()[:120]
    return None


def parse_jsonld_html(html_text: str, page_url: str, source_code: str, source_name: str,
                      allowed_host: str, now: datetime, turkey_only: bool) -> list[NormalizedJob]:
    extractor = _JsonLdExtractor()
    extractor.feed(html_text)
    jobs: list[NormalizedJob] = []
    for block in extractor.blocks:
        try:
            payload = json.loads(block)
        except json.JSONDecodeError:
            continue
        for item in _iter_jsonld_job_objects(payload):
            title = clean_html(str(item.get("title") or ""), 250)
            org = item.get("hiringOrganization")
            company = clean_html(str(org.get("name") if isinstance(org, dict) else org or source_name), 250)
            raw_url = str(item.get("url") or page_url).strip()
            full_url = urllib.parse.urljoin(page_url, raw_url)
            if not title or not company or not validate_public_https_url(full_url, allowed_host):
                continue
            loc = _extract_jsonld_location(item)
            in_tr = is_turkey_place(loc)
            if turkey_only and not in_tr:
                continue
            ident = item.get("identifier")
            ext_id = str(ident.get("value") if isinstance(ident, dict) else ident or short_id(full_url))[:200]
            desc = clean_html(str(item.get("description") or title), 12000) or title
            work_model = map_work_model(str(item.get("jobLocationType") or ""))
            jobs.append(NormalizedJob(
                sourceCode=source_code, sourceName=source_name, allowedHost=allowed_host,
                externalId=ext_id, title=title, company=company, description=desc, location=loc,
                salaryRange=_extract_jsonld_salary(item),
                employmentType=map_employment_type(str(item.get("employmentType") or "")),
                workModel=work_model, experienceLevel=None, originalUrl=full_url,
                publishedAt=normalize_iso_date(str(item.get("datePosted") or ""), now),
                applicationDeadline=normalize_iso_date(str(item.get("validThrough") or ""), now),
                inTurkey=in_tr,
            ))
    return jobs


def parse_rss_xml(xml_text: str, source_code: str, source_name: str,
                  allowed_host: str, now: datetime, turkey_only: bool) -> list[NormalizedJob]:
    if "<!DOCTYPE" in xml_text[:2048].upper() or "<!ENTITY" in xml_text[:2048].upper():
        raise ValueError("Guvenlik nedeni ile DOCTYPE/ENTITY iceren XML reddedildi.")
    root = ET.fromstring(xml_text)
    jobs: list[NormalizedJob] = []
    for el in root.iter():
        tag = el.tag.split("}")[-1]
        if tag not in ("item", "entry"):
            continue
        children = {c.tag.split("}")[-1]: c for c in el}
        title = clean_html(children["title"].text if "title" in children else "", 250)
        link = ""
        if "link" in children:
            link = (children["link"].attrib.get("href") or children["link"].text or "").strip()
        if not title or not validate_public_https_url(link, allowed_host):
            continue
        raw_desc = ""
        for key in ("description", "summary", "content"):
            if key in children and children[key].text:
                raw_desc = children[key].text or ""
                break
        desc = clean_html(raw_desc, 12000) or title
        guid = ""
        for key in ("guid", "id"):
            if key in children and children[key].text:
                guid = (children[key].text or "").strip()
                break
        pub_raw = ""
        for key in ("pubDate", "published", "updated"):
            if key in children and children[key].text:
                pub_raw = children[key].text or ""
                break
        in_tr = is_turkey_place(title + " " + desc)
        if turkey_only and not in_tr:
            continue
        jobs.append(NormalizedJob(
            sourceCode=source_code, sourceName=source_name, allowedHost=allowed_host,
            externalId=(guid or short_id(link))[:200], title=title, company=source_name[:250],
            description=desc, location="Türkiye", salaryRange=None,
            employmentType="Tam zamanlı", workModel="Belirtilmedi", experienceLevel=None,
            originalUrl=link, publishedAt=normalize_iso_date(pub_raw, now),
            applicationDeadline=None, inTurkey=in_tr,
        ))
    return jobs


def parse_workable_json(payload: dict[str, Any], source_code: str, source_name: str,
                        allowed_host: str, now: datetime, turkey_only: bool) -> list[NormalizedJob]:
    company = clean_html(str(payload.get("name") or source_name), 250) or source_name
    jobs: list[NormalizedJob] = []
    for item in payload.get("jobs") or []:
        if not isinstance(item, dict):
            continue
        title = clean_html(str(item.get("title") or ""), 250)
        url = str(item.get("url") or item.get("application_url") or "").strip()
        if not title or not validate_public_https_url(url, allowed_host):
            continue
        place = _workable_location(item)
        in_tr = place is not None
        if turkey_only and not in_tr:
            continue
        loc_text = place or ", ".join(p for p in (item.get("city"), item.get("state"), item.get("country")) if p) or "Küresel"
        ext_id = str(item.get("shortcode") or item.get("code") or short_id(url))[:200]
        desc = clean_html(item.get("description"), 12000) or title
        jobs.append(NormalizedJob(
            sourceCode=source_code, sourceName=source_name, allowedHost=allowed_host,
            externalId=ext_id, title=title, company=company, description=desc,
            location=str(loc_text)[:250], salaryRange=None,
            employmentType=map_employment_type(item.get("employment_type")),
            workModel=map_work_model(item.get("workplace_type"), bool(item.get("telecommuting"))),
            experienceLevel=clean_html(item.get("experience"), 100) or None,
            originalUrl=url,
            publishedAt=normalize_iso_date(item.get("published_on") or item.get("created_at"), now),
            applicationDeadline=None, inTurkey=in_tr,
        ))
    return jobs


def _workable_location(item: dict[str, Any]) -> str | None:
    for loc in item.get("locations") or []:
        if not isinstance(loc, dict):
            continue
        cc = str(loc.get("countryCode") or loc.get("country_code") or "").upper()
        joined = ", ".join(str(p).strip() for p in (loc.get("city"), loc.get("region"), loc.get("country")) if p)
        if cc == "TR" or is_turkey_place(joined):
            return joined or "Türkiye"
    flat = item.get("location") if isinstance(item.get("location"), dict) else {}
    cc = str(flat.get("country_code") or flat.get("countryCode") or "").upper()
    joined = str(flat.get("location_str") or ", ".join(
        str(p).strip() for p in (item.get("city") or flat.get("city"),
                                  item.get("state") or flat.get("region"),
                                  item.get("country") or flat.get("country")) if p
    ))
    if cc == "TR" or is_turkey_place(joined):
        return joined or "Türkiye"
    return None


def parse_recruitee_json(payload: dict[str, Any], source_code: str, source_name: str,
                         allowed_host: str, now: datetime, turkey_only: bool) -> list[NormalizedJob]:
    jobs: list[NormalizedJob] = []
    for item in payload.get("offers") or []:
        if not isinstance(item, dict):
            continue
        title = clean_html(str(item.get("title") or ""), 250)
        url = str(item.get("careers_url") or "").strip()
        if not title or not validate_public_https_url(url, allowed_host):
            continue
        loc_parts = []
        is_tr = False
        for loc in item.get("locations") or []:
            if isinstance(loc, dict):
                cc = str(loc.get("country_code") or "").upper()
                txt = ", ".join(str(p).strip() for p in (loc.get("city"), loc.get("country")) if p)
                if txt:
                    loc_parts.append(txt)
                if cc == "TR" or is_turkey_place(txt):
                    is_tr = True
        flat_loc = ", ".join(str(p).strip() for p in (item.get("city"), item.get("country")) if p) or str(item.get("location") or "")
        if str(item.get("country_code") or "").upper() == "TR" or is_turkey_place(flat_loc):
            is_tr = True
        if turkey_only and not is_tr:
            continue
        location = loc_parts[0] if loc_parts else (flat_loc or "Türkiye")
        desc = clean_html((item.get("description") or "") + " " + (item.get("requirements") or ""), 12000) or title
        jobs.append(NormalizedJob(
            sourceCode=source_code, sourceName=source_name, allowedHost=allowed_host,
            externalId=str(item.get("id") or item.get("slug") or short_id(url))[:200],
            title=title, company=clean_html(str(item.get("company_name") or source_name), 250) or source_name,
            description=desc, location=location[:250], salaryRange=None,
            employmentType=map_employment_type(item.get("employment_type_code")),
            workModel="Uzaktan" if item.get("remote") else "Hibrit" if item.get("hybrid") else "Yerinde",
            experienceLevel=clean_html(item.get("experience_code"), 100) or None,
            originalUrl=url, publishedAt=normalize_iso_date(str(item.get("published_at") or item.get("created_at") or ""), now),
            applicationDeadline=None, inTurkey=is_tr,
        ))
    return jobs


def parse_lever_json(payload: Any, source_code: str, source_name: str,
                     allowed_host: str, now: datetime, turkey_only: bool) -> list[NormalizedJob]:
    if not isinstance(payload, list):
        return []
    jobs: list[NormalizedJob] = []
    for item in payload:
        if not isinstance(item, dict):
            continue
        cats = item.get("categories") if isinstance(item.get("categories"), dict) else {}
        location = str(cats.get("location") or "Türkiye")
        country = item.get("country")
        in_tr = (country == "TR") if country is not None else is_turkey_place(location)
        if turkey_only and not in_tr:
            continue
        title = clean_html(str(item.get("text") or ""), 250)
        url = str(item.get("hostedUrl") or "").strip()
        if not title or not validate_public_https_url(url, allowed_host):
            continue
        parts = [clean_html(str(item.get("descriptionPlain") or ""), 6000)]
        for lst in item.get("lists") or []:
            if isinstance(lst, dict):
                parts.append(clean_html(f"{lst.get('text', '')}: {lst.get('content', '')}", 5000))
        desc = "\n\n".join(p for p in parts if len(p) > 1) or title
        jobs.append(NormalizedJob(
            sourceCode=source_code, sourceName=source_name, allowedHost=allowed_host,
            externalId=str(item.get("id") or short_id(url))[:200], title=title, company=source_name[:250],
            description=desc, location=location[:250], salaryRange=None,
            employmentType=map_employment_type(str(cats.get("commitment") or "")),
            workModel=map_work_model(str(item.get("workplaceType") or "")),
            experienceLevel=None, originalUrl=url,
            publishedAt=normalize_iso_date(str(item.get("createdAt") or ""), now),
            applicationDeadline=None, inTurkey=in_tr,
        ))
    return jobs


def collect_source(entry: dict[str, Any], client: SafeHttpClient, now: datetime, turkey_only: bool) -> list[NormalizedJob]:
    kind = str(entry.get("type") or "").lower().strip()
    code = str(entry.get("sourceCode") or "").strip()
    name = str(entry.get("sourceName") or code).strip()
    host = str(entry.get("allowedHost") or "").strip().lower()
    if not code or not host or is_restricted_host(host):
        raise ValueError(f"Gecersiz veya kisitli kaynak konfigurasyonu: {code} ({host})")

    if kind == "workable":
        slug = str(entry["companySlug"]).strip()
        data = client.get_json(f"https://apply.workable.com/api/v1/widget/accounts/{urllib.parse.quote(slug)}?details=true")
        return parse_workable_json(data, code, name, host, now, turkey_only)
    if kind == "recruitee":
        slug = str(entry["companySlug"]).strip()
        data = client.get_json(f"https://{slug}.recruitee.com/api/offers/")
        return parse_recruitee_json(data, code, name, host, now, turkey_only)
    if kind == "lever":
        slug = str(entry["companySlug"]).strip()
        data = client.get_json(f"https://api.lever.co/v0/postings/{urllib.parse.quote(slug)}?mode=json")
        return parse_lever_json(data, code, name, host, now, turkey_only)
    if kind == "jsonld":
        page_url = str(entry["url"]).strip()
        body = client.get_respecting_robots(page_url)
        return parse_jsonld_html(body, page_url, code, name, host, now, turkey_only)
    if kind == "rss":
        feed_url = str(entry["url"]).strip()
        body = client.get_respecting_robots(feed_url)
        return parse_rss_xml(body, code, name, host, now, turkey_only)
    raise ValueError(f"Desteklenmeyen kaynak turu: {kind}")


def push_to_rotam(api_url: str, ingest_key: str, jobs: list[NormalizedJob]) -> dict[str, Any]:
    endpoint = api_url.rstrip("/") + "/api/v1/ingest/private-jobs"
    parsed = urllib.parse.urlparse(endpoint)
    is_local = (parsed.hostname or "").lower() in ("localhost", "127.0.0.1")
    if parsed.scheme != "https" and not (is_local and parsed.scheme == "http"):
        raise ValueError(f"API adresi HTTPS (veya yerelde localhost HTTP) olmalidir: {endpoint}")

    grouped: dict[str, list[NormalizedJob]] = {}
    for job in jobs:
        grouped.setdefault(job.sourceCode, []).append(job)

    totals = {"batches": 0, "saved": 0, "accepted": 0}
    for source_code, items in grouped.items():
        first = items[0]
        for idx in range(0, len(items), 500):
            chunk = items[idx:idx + 500]
            payload = {
                "sourceCode": source_code,
                "sourceName": first.sourceName,
                "allowedHost": first.allowedHost,
                "isFullSnapshot": False,
                "jobs": [
                    {
                        "externalId": j.externalId,
                        "title": j.title,
                        "company": j.company,
                        "description": j.description,
                        "location": j.location,
                        "salaryRange": j.salaryRange,
                        "employmentType": j.employmentType,
                        "workModel": j.workModel,
                        "experienceLevel": j.experienceLevel,
                        "originalUrl": j.originalUrl,
                        "publishedAt": j.publishedAt,
                        "applicationDeadline": j.applicationDeadline,
                        "inTurkey": j.inTurkey,
                    }
                    for j in chunk
                ],
            }
            req = urllib.request.Request(
                endpoint,
                data=json.dumps(payload, ensure_ascii=False).encode("utf-8"),
                headers={"Content-Type": "application/json; charset=utf-8", "X-Ingest-Key": ingest_key, "User-Agent": USER_AGENT},
                method="POST",
            )
            with urllib.request.urlopen(req, timeout=30) as resp:
                res = json.loads(resp.read().decode("utf-8"))
                totals["batches"] += 1
                totals["saved"] += int(res.get("saved", 0))
                totals["accepted"] += int(res.get("accepted", 0))
    return totals


def write_output(jobs: list[NormalizedJob], path: str, fmt: str) -> None:
    rows = [asdict(j) for j in jobs]
    if fmt == "json":
        with open(path, "w", encoding="utf-8") as f:
            json.dump(rows, f, ensure_ascii=False, indent=2)
    else:
        fieldnames = list(NormalizedJob.__dataclass_fields__.keys())
        with open(path, "w", encoding="utf-8-sig", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=fieldnames)
            writer.writeheader()
            writer.writerows(rows)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description="RoTam Kariyer - Izinli Acik Kaynak Ilan Toplayicisi")
    parser.add_argument("--config", default=os.path.join(os.path.dirname(__file__), "sources.example.json"), help="Kaynak konfigurasyon JSON dosyasi")
    parser.add_argument("--output", help="Toplanan ilanlari yazmak icin JSON/CSV dosya yolu")
    parser.add_argument("--format", choices=("json", "csv"), default="json", help="Cikti bicimi")
    parser.add_argument("--push", action="store_true", help="Toplanan ilanlari RoTam API'sine gonder")
    parser.add_argument("--api-url", default=os.environ.get("ROTAM_API_URL", DEFAULT_API_URL), help="RoTam API temel adresi")
    parser.add_argument("--turkey-only", action="store_true", default=True, help="Yalnizca Turkiye ilanlarini tut (varsayilan)")
    parser.add_argument("--all-locations", action="store_true", help="Tum lokasyonlari dahil et")
    parser.add_argument("--delay", type=float, default=1.0, help="Ayni alan adi icin minimum bekleme suresi (sn)")
    args = parser.parse_args(argv)

    turkey_only = not args.all_locations
    with open(args.config, encoding="utf-8") as f:
        sources = json.load(f)

    client = SafeHttpClient(delay_seconds=args.delay)
    now = datetime.now(timezone.utc)
    collected: list[NormalizedJob] = []
    for entry in sources:
        if not entry.get("enabled", True):
            continue
        code = entry.get("sourceCode", "?")
        try:
            items = collect_source(entry, client, now, turkey_only)
            print(f"[OK] {code}: {len(items)} ilan toplandi")
            collected.extend(items)
        except Exception as exc:
            print(f"[ATLANDI] {code}: {exc}", file=sys.stderr)

    # Tekil (sourceCode, externalId) bazinda tekrar temizligi
    deduped = list({(j.sourceCode, j.externalId): j for j in collected}.values())
    print(f"Toplam tekil ilan: {len(deduped)}")

    if args.output:
        write_output(deduped, args.output, args.format)
        print(f"Dosyaya yazildi: {args.output}")

    if args.push:
        ingest_key = os.environ.get("ROTAM_INGEST_KEY", "").strip()
        if not ingest_key:
            print("ROTAM_INGEST_KEY ortam degiskeni tanimli degil.", file=sys.stderr)
            return 2
        if not deduped:
            print("Gonderilecek ilan bulunamadi.")
            return 0
        result = push_to_rotam(args.api_url, ingest_key, deduped)
        print(f"API aktarimi tamamlandi: {result}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
