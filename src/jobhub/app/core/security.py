"""Servisler arası kimlik doğrulama: her istek ortak anahtarla HMAC-SHA256 imzalanır.

İmzalanan metin: zaman damgası, tek kullanımlık değer, yöntem, ham yol + sorgu ve gövde özeti (satır sonuyla ayrılır).
Anahtar ağda taşınmaz; eski veya tekrarlanan istek reddedilir.
"""

import hashlib
import hmac
import time

from fastapi import HTTPException, Request

from app.core.config import get_settings

MAX_SKEW_SECONDS = 300
MAX_BODY_BYTES = 8 * 1024 * 1024
_seen: dict[str, float] = {}


def sign(key: str, timestamp: str, nonce: str, method: str, target: str, body: bytes) -> str:
    message = "\n".join((timestamp, nonce, method.upper(), target, hashlib.sha256(body).hexdigest()))
    return hmac.new(key.encode(), message.encode(), hashlib.sha256).hexdigest()


async def _read_body(request: Request) -> bytes:
    chunks, size = [], 0
    async for chunk in request.stream():
        size += len(chunk)
        if size > MAX_BODY_BYTES:
            raise HTTPException(413, "İstek gövdesi çok büyük.")
        chunks.append(chunk)
    body = b"".join(chunks)
    request._body = body  # FastAPI gövdeyi yeniden okuyabilsin
    return body


async def require_service(request: Request) -> None:
    denied = HTTPException(401, "Servis kimliği doğrulanamadı.")
    timestamp = request.headers.get("x-rotam-timestamp", "")
    nonce = request.headers.get("x-rotam-nonce", "")
    signature = request.headers.get("x-rotam-signature", "")
    now = time.time()
    if not timestamp.isascii() or not timestamp.isdigit() or len(timestamp) > 12:
        raise denied
    if abs(now - int(timestamp)) > MAX_SKEW_SECONDS or not 16 <= len(nonce) <= 64 or not signature.isascii():
        raise denied
    target = request.scope["raw_path"].decode("ascii")
    if request.scope["query_string"]:
        target += "?" + request.scope["query_string"].decode("ascii")
    expected = sign(get_settings().service_key.get_secret_value(), timestamp, nonce, request.method, target, await _read_body(request))
    if not hmac.compare_digest(expected, signature.lower()):
        raise denied
    for old in [n for n, at in _seen.items() if now - at > 2 * MAX_SKEW_SECONDS]:
        del _seen[old]
    if nonce in _seen:
        raise denied
    _seen[nonce] = now
