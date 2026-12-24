import json
import os
import secrets
import subprocess
import sys
import time
from pathlib import Path

import httpx
import pytest

os.environ.setdefault("JOBHUB_DATABASE_URL", "postgresql://postgres@127.0.0.1:55432/jobhub_test")
os.environ["JOBHUB_SERVICE_KEY"] = "test-key-" * 5
os.environ["JOBHUB_SCHEDULER_ENABLED"] = "false"

from sqlalchemy import text  # noqa: E402

from app.core.db import get_engine, get_sessionmaker  # noqa: E402
from app.core.security import sign  # noqa: E402
from app.main import app  # noqa: E402
from app.services import sync  # noqa: E402

KEY = os.environ["JOBHUB_SERVICE_KEY"]


@pytest.fixture(scope="session", autouse=True)
def _guard() -> None:
    """Testler tabloları boşaltır; yanlışlıkla gerçek veritabanında çalışmasın. Şema migration ile kurulur."""
    if "test" not in (get_engine().url.database or ""):
        pytest.exit("JOBHUB_DATABASE_URL adı 'test' içeren bir veritabanı olmalı.", 2)
    subprocess.run([sys.executable, "-m", "alembic", "upgrade", "head"], cwd=Path(__file__).parents[1], check=True)


@pytest.fixture
async def db():
    async with get_engine().begin() as connection:
        await connection.execute(
            text(
                "TRUNCATE jobhub.job_sources, jobhub.companies, jobhub.company_aliases, jobhub.skills, jobhub.jobs, jobhub.job_skills, "
                "jobhub.job_source_links, jobhub.duplicate_candidates, jobhub.source_sync_history, jobhub.scraping_logs CASCADE"
            )
        )
    await sync.ensure_sources()
    async with get_sessionmaker()() as session:
        yield session


class Client:
    def __init__(self, http: httpx.AsyncClient):
        self.http = http

    async def __call__(self, method: str, path: str, body: object = None, **override: str) -> httpx.Response:
        content = json.dumps(body, default=str).encode() if body is not None else b""
        target = "/internal/v1" + path
        stamp, nonce = override.get("stamp", str(int(time.time()))), override.get("nonce", secrets.token_hex(16))
        signature = sign(override.get("key", KEY), stamp, nonce, method, override.get("signed", target), content)
        headers = {"X-RoTam-Timestamp": stamp, "X-RoTam-Nonce": nonce, "X-RoTam-Signature": signature, "Content-Type": "application/json"}
        return await self.http.request(method, target, content=content, headers=headers)


@pytest.fixture
async def api(db):
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app), base_url="http://hub") as http:
        yield Client(http)
