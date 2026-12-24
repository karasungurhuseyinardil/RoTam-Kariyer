import logging
from collections.abc import AsyncIterator
from contextlib import asynccontextmanager

from fastapi import Depends, FastAPI, HTTPException, Request
from fastapi.responses import JSONResponse
from sqlalchemy import text
from sqlalchemy.exc import SQLAlchemyError

from app.api import jobs, sources
from app.core.config import get_settings
from app.core.db import SCHEMA, get_engine
from app.core.security import require_service
from app.services.sync import ensure_sources
from app.tasks.scheduler import build_scheduler

logger = logging.getLogger("jobhub")


@asynccontextmanager
async def lifespan(_: FastAPI) -> AsyncIterator[None]:
    settings = get_settings()
    logging.basicConfig(level=settings.log_level, format="%(asctime)s %(levelname)s %(name)s %(message)s")
    # httpx INFO düzeyinde tam adresi yazar; Jooble anahtarı adresin içindedir.
    logging.getLogger("httpx").setLevel(logging.WARNING)
    await ensure_sources()
    scheduler = build_scheduler() if settings.scheduler_enabled else None
    if scheduler:
        scheduler.start()
    yield
    if scheduler:
        scheduler.shutdown(wait=False)
    await get_engine().dispose()


def create_app() -> FastAPI:
    docs = get_settings().docs_enabled
    app = FastAPI(
        title="RoTam İlan Servisi",
        version="1.0.0",
        lifespan=lifespan,
        docs_url="/docs" if docs else None,
        redoc_url=None,
        openapi_url="/openapi.json" if docs else None,
    )

    @app.get("/health/live", tags=["Sağlık"])
    async def live() -> dict[str, str]:
        return {"status": "ok"}

    @app.get("/health/ready", tags=["Sağlık"])
    async def ready() -> dict[str, str]:
        try:
            async with get_engine().connect() as connection:
                await connection.execute(text(f"SELECT epoch FROM {SCHEMA}.hub_state"))  # noqa: S608 - sabit şema adı
        except (SQLAlchemyError, OSError) as exc:
            raise HTTPException(503, "Veritabanı hazır değil.") from exc
        return {"status": "ready"}

    @app.exception_handler(SQLAlchemyError)
    async def database_error(_: Request, exc: SQLAlchemyError) -> JSONResponse:
        logger.error("veritabanı hatası: %s", type(exc).__name__, exc_info=exc)
        return JSONResponse({"detail": "Veritabanı işlemi tamamlanamadı."}, 503)

    for module in (sources, jobs):
        app.include_router(module.router, prefix="/internal/v1", dependencies=[Depends(require_service)])
    return app


app = create_app()
