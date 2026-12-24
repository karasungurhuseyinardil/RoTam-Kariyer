import hashlib
import html
import re
import unicodedata
from urllib.parse import parse_qsl, urlencode, urlsplit

from bs4 import BeautifulSoup

_BLOCKS = re.compile(r"<(?:br|/p|/li|/div|/h[1-6]|/ul|/ol|/tr)\b[^>]*>", re.IGNORECASE)
_TAG = re.compile(r"<[a-zA-Z/!][^>]*>")
_INLINE_SPACE = re.compile(r"[^\S\n]+")
_NEWLINES = re.compile(r"\s*\n\s*(?:\n\s*)*")
_TRACKING = re.compile(r"^(?:utm_|gclid|fbclid|ref$|src$|source$|lever-|gh_src)", re.IGNORECASE)


def fold(value: str) -> str:
    """Türkçe küçük harf + aksansız: İŞÇİ, işçi ve isci aynı metne dönüşür."""
    lowered = value.replace("İ", "i").replace("I", "ı").lower().replace("ı", "i")
    return "".join(c for c in unicodedata.normalize("NFD", lowered) if unicodedata.category(c) != "Mn")


def plain_text(raw: str | None, limit: int = 20000) -> str:
    """HTML'i satır yapısını koruyarak düz metne çevirir. Çift kodlanmış içeriği de çözer."""
    if not raw:
        return ""
    if "&lt;" in raw and not _TAG.search(raw):
        raw = html.unescape(raw)
    if _TAG.search(raw):
        soup = BeautifulSoup(_BLOCKS.sub(lambda m: m.group(0) + "\n", raw), "html.parser")
        for tag in soup(["script", "style", "template"]):
            tag.decompose()
        raw = soup.get_text()
    else:
        raw = html.unescape(raw)
    raw = raw.replace("\x00", "").replace("\r", "\n")
    return _NEWLINES.sub("\n", _INLINE_SPACE.sub(" ", raw)).strip()[:limit].rstrip()


def one_line(raw: str | None, limit: int = 250) -> str:
    return " ".join(plain_text(raw, limit * 4).split())[:limit].rstrip()


def short_hash(value: str) -> str:
    return hashlib.sha256(value.encode()).hexdigest()


def url_key(url: str) -> str:
    """Aynı ilana giden bağlantıları eşitler: izleme parametreleri, www ve son eğik çizgi yok sayılır."""
    parts = urlsplit(url)
    query = sorted((k, v) for k, v in parse_qsl(parts.query) if not _TRACKING.match(k))
    host = (parts.hostname or "").removeprefix("www.")
    return short_hash(f"{host}{parts.path.rstrip('/')}?{urlencode(query)}")


def is_allowed_url(url: str | None, hosts: list[str]) -> bool:
    if not url or len(url) > 2048 or "\\" in url or any(ord(c) < 33 for c in url):
        return False
    try:
        parts = urlsplit(url)
        port = parts.port
    except ValueError:
        return False
    host = (parts.hostname or "").lower()
    if parts.scheme != "https" or parts.username is not None or port not in (None, 443):
        return False
    return any(host == h or (h.startswith("*.") and host.endswith(h[1:])) for h in hosts)
