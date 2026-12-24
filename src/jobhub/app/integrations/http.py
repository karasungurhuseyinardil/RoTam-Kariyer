"""Kaynaklara giden bütün istekler buradan geçer: hız sınırı, yeniden deneme, robots.txt, boyut ve adres denetimi."""

import asyncio
import ipaddress
import re
import socket
import time
from email.utils import parsedate_to_datetime
from typing import Any
from urllib.parse import urljoin, urlsplit

import httpx

from app.utils.text import is_allowed_url

MAX_RESPONSE_BYTES = 12 * 1024 * 1024
RETRY_STATUSES = {429, 500, 502, 503, 504}
# "g-recaptcha-response" açık bir sayfadaki iletişim formunun alanıdır; sayfanın kendisi doğrulama istemez.
_CHALLENGE = re.compile(r"cf-turnstile|g-recaptcha(?!-response)|hcaptcha|just a moment\.\.\.|verify you are human|attention required!", re.I)


class FetchError(Exception):
    """Kaynak okunamadı. code kayıt ve yönetim paneli için kısa sınıflandırmadır; adres ve anahtar içermez."""

    def __init__(self, code: str, message: str):
        super().__init__(message)
        self.code = code


class RedirectError(FetchError):
    def __init__(self, host: str, status: int, location: str):
        super().__init__("http_error", f"{host} HTTP {status} döndürdü.")
        self.location = location


class RobotsRules:
    """RFC 9309: en uzun eşleşen kural kazanır, eşitlikte izin verilir. '*' ve '$' desteklenir."""

    def __init__(self, content: str, agent: str):
        groups: dict[str, list[tuple[bool, str]]] = {}
        delays: dict[str, float] = {}
        agents: list[str] = []
        in_rules = False
        for line in content.splitlines():
            key, _, value = line.split("#", 1)[0].partition(":")
            key, value = key.strip().lower(), value.strip()
            if key == "user-agent":
                if in_rules:
                    agents, in_rules = [], False
                agents.append(value.lower())
                groups.setdefault(value.lower(), [])
            elif key in ("allow", "disallow") and agents:
                in_rules = True
                if value:
                    for name in agents:
                        groups[name].append((key == "allow", value))
            elif key == "crawl-delay" and agents:
                in_rules = True
                for name in agents:
                    try:
                        delays[name] = min(float(value), 60)
                    except ValueError:
                        continue
        token = agent.split("/")[0].lower()
        match = next((name for name in groups if name != "*" and name in token), "*")
        self.rules = groups.get(match, [])
        self.delay = delays.get(match, 0.0)

    @staticmethod
    def _pattern(rule: str) -> re.Pattern[str]:
        anchored = rule.endswith("$")
        body = re.escape(rule.removesuffix("$")).replace(r"\*", ".*")
        return re.compile(body + ("$" if anchored else ""))

    def allows(self, target: str) -> bool:
        best = max(((len(r), allow) for allow, r in self.rules if self._pattern(r).match(target)), default=(0, True))
        return best[1]


async def _resolves_publicly(host: str) -> bool:
    try:
        infos = await asyncio.get_running_loop().getaddrinfo(host, 443, type=socket.SOCK_STREAM)
    except socket.gaierror as exc:
        raise FetchError("dns", f"{host} çözümlenemedi.") from exc
    return all(ipaddress.ip_address(info[4][0]).is_global for info in infos)


class Fetcher:
    def __init__(self, user_agent: str, *, min_interval: float = 0.4, transport: httpx.AsyncBaseTransport | None = None):
        self._agent = user_agent
        self._interval = min_interval
        self._mocked = transport is not None
        self._client = httpx.AsyncClient(
            headers={"User-Agent": user_agent, "Accept-Language": "tr,en;q=0.8"},
            timeout=httpx.Timeout(30, connect=10),
            follow_redirects=False,
            transport=transport,
        )
        self._next: dict[str, float] = {}
        self._robots: dict[str, RobotsRules] = {}
        self._public: set[str] = set()

    async def __aenter__(self) -> "Fetcher":
        return self

    async def __aexit__(self, *_: object) -> None:
        await self._client.aclose()

    async def _wait_turn(self, host: str, delay: float) -> None:
        now = time.monotonic()
        slot = max(now, self._next.get(host, 0.0))
        self._next[host] = slot + delay
        await asyncio.sleep(slot - now)

    async def request(self, method: str, url: str, *, retries: int = 2, delay: float = 0, **kwargs: Any) -> httpx.Response:
        host = (urlsplit(url).hostname or "").lower()
        if not is_allowed_url(url, [host]):
            raise FetchError("invalid_url", "Yalnızca genel HTTPS adresleri okunur.")
        if host not in self._public and not self._mocked:
            if not await _resolves_publicly(host):
                raise FetchError("invalid_url", "İç ağ adreslerine istek gönderilmez.")
            self._public.add(host)
        for attempt in range(retries + 1):
            await self._wait_turn(host, max(self._interval, delay))
            try:
                response = await self._send(method, url, **kwargs)
            except httpx.TransportError as exc:
                if attempt == retries:
                    raise FetchError("network", f"{host} bağlantısı kurulamadı ({type(exc).__name__}).") from exc
                await asyncio.sleep(2**attempt)
                continue
            if response.status_code in RETRY_STATUSES and attempt < retries:
                wait = self._retry_after(response, attempt)
                if wait <= 60:
                    await asyncio.sleep(wait)
                    continue
            return self._checked(response, host)
        raise AssertionError("unreachable")

    async def _send(self, method: str, url: str, **kwargs: Any) -> httpx.Response:
        async with self._client.stream(method, url, **kwargs) as response:
            chunks, size = [], 0
            async for chunk in response.aiter_bytes():
                size += len(chunk)
                if size > MAX_RESPONSE_BYTES:
                    raise FetchError("too_large", "Kaynak yanıtı boyut sınırını aştı.")
                chunks.append(chunk)
            headers = [(k, v) for k, v in response.headers.raw if k.lower() not in (b"content-encoding", b"content-length")]
            return httpx.Response(response.status_code, headers=headers, content=b"".join(chunks))

    @staticmethod
    def _retry_after(response: httpx.Response, attempt: int) -> float:
        raw = response.headers.get("retry-after", "")
        if raw.isdigit():
            return float(raw)
        try:
            return max(0.0, parsedate_to_datetime(raw).timestamp() - time.time())
        except (TypeError, ValueError):
            return 2.0 ** (attempt + 1)

    @staticmethod
    def _checked(response: httpx.Response, host: str) -> httpx.Response:
        status = response.status_code
        if status == 429:
            raise FetchError("rate_limited", f"{host} istek sınırına ulaşıldı.")
        if status in (401, 403):
            raise FetchError("forbidden", f"{host} erişimi reddetti (HTTP {status}). Engel aşılmaya çalışılmaz.")
        if status in (404, 410):
            raise FetchError("not_found", f"{host} adresi bulunamadı (HTTP {status}).")
        if status in (301, 302, 303, 307, 308):
            raise RedirectError(host, status, response.headers.get("location", ""))
        if not 200 <= status < 300:
            raise FetchError("http_error", f"{host} HTTP {status} döndürdü.")
        return response

    async def json(self, url: str, method: str = "GET", **kwargs: Any) -> Any:
        response = await self.request(method, url, **kwargs)
        try:
            return response.json()
        except ValueError as exc:
            raise FetchError("invalid_payload", "Kaynak geçerli JSON döndürmedi.") from exc

    async def crawl(self, url: str, form: dict[str, str] | None = None, *, redirects: int = 0) -> str:
        """HTML ve RSS sayfaları: önce robots.txt, sonra bot doğrulama sayfası denetimi. form verilirse arama formu gönderilir.

        redirects, aynı site içinde izlenecek en çok yönlendirme sayısıdır; hedef de robots.txt denetiminden geçer.
        """
        parts = urlsplit(url)
        origin = f"https://{(parts.hostname or '').lower()}"
        if origin not in self._robots:
            try:
                content = (await self.request("GET", origin + "/robots.txt")).text
            except FetchError as exc:
                if exc.code != "not_found":
                    raise FetchError("robots_unavailable", "robots.txt okunamadığı için kaynak atlandı.") from exc
                content = ""
            self._robots[origin] = RobotsRules(content, self._agent)
        rules = self._robots[origin]
        if not rules.allows((parts.path or "/") + (f"?{parts.query}" if parts.query else "")):
            raise FetchError("robots_denied", "robots.txt bu adresin otomatik okunmasına izin vermiyor.")
        method = "GET" if form is None else "POST"
        try:
            text = (await self.request(method, url, delay=max(1.0, rules.delay), data=form)).text
        except RedirectError as exc:
            target = urljoin(url, exc.location)
            if redirects < 1 or not is_allowed_url(target, [(parts.hostname or "").lower()]):
                raise
            return await self.crawl(target, redirects=redirects - 1)
        if len(text) < 60_000 and _CHALLENGE.search(text):
            raise FetchError("bot_protection", "Sayfa bot doğrulaması istiyor; aşılmaya çalışılmaz.")
        return text
