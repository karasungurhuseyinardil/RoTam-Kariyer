from collections.abc import AsyncIterator
from functools import lru_cache
from typing import Any
from urllib.parse import parse_qsl, urlencode, urlsplit, urlunsplit

from sqlalchemy import text
from sqlalchemy.ext.asyncio import AsyncEngine, AsyncSession, async_sessionmaker, create_async_engine

from app.core.config import get_settings

SCHEMA = "jobhub"
# Değişiklik imlecinin işlem sırasıyla aynı kalması için bütün yazmalar bu kilitle sıralanır.
WRITE_LOCK = 734215977


def normalize_url(raw: str) -> tuple[str, dict[str, Any]]:
    """Supabase/Render URI'sini asyncpg biçimine çevirir; sslmode ve .NET'e özgü parametreleri ayıklar."""
    parts = urlsplit(raw.strip())
    if parts.scheme.split("+")[0] not in ("postgres", "postgresql"):
        raise ValueError("JOBHUB_DATABASE_URL postgresql:// ile başlamalıdır.")
    args: dict[str, Any] = {"server_settings": {"application_name": "rotam-jobhub"}, "timeout": 20}
    query = []
    for key, value in parse_qsl(parts.query):
        if key.lower() == "sslmode":
            if value != "disable":
                args["ssl"] = value
        elif key.lower() in ("prepared_statement_cache_size",):
            query.append((key, value))
    if parts.port == 6543:  # transaction pooler hazırlanmış ifadeleri desteklemez
        args["statement_cache_size"] = 0
        query.append(("prepared_statement_cache_size", "0"))
    return urlunsplit(("postgresql+asyncpg", parts.netloc, parts.path, urlencode(query), "")), args


@lru_cache
def get_engine() -> AsyncEngine:
    settings = get_settings()
    url, args = normalize_url(settings.database_url.get_secret_value())
    return create_async_engine(url, connect_args=args, pool_size=settings.db_pool_size, max_overflow=2, pool_pre_ping=True, pool_recycle=900)


@lru_cache
def get_sessionmaker() -> async_sessionmaker[AsyncSession]:
    return async_sessionmaker(get_engine(), expire_on_commit=False)


async def get_session() -> AsyncIterator[AsyncSession]:
    async with get_sessionmaker()() as session:
        yield session


async def lock_writes(session: AsyncSession) -> None:
    """İşlem bitene kadar tek yazar. Revizyon sırası böylece commit sırasına eşit olur."""
    await session.execute(text("SELECT pg_advisory_xact_lock(:key)"), {"key": WRITE_LOCK})
