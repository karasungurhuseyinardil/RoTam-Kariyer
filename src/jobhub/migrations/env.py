import asyncio

from alembic import context
from sqlalchemy import Connection, text

from app.core.db import SCHEMA, get_engine
from app.models import Base


def _in_schema(name: str | None, kind: str, _: object) -> bool:
    return name == SCHEMA if kind == "schema" else True


def _run(connection: Connection) -> None:
    # Aynı veritabanındaki RoTam API tablolarına dokunulmaz: yalnızca jobhub şeması yönetilir.
    connection.execute(text(f"CREATE SCHEMA IF NOT EXISTS {SCHEMA}"))
    connection.commit()
    context.configure(connection=connection, target_metadata=Base.metadata, version_table_schema=SCHEMA, include_schemas=True, include_name=_in_schema)
    with context.begin_transaction():
        context.run_migrations()


async def _main() -> None:
    engine = get_engine()
    async with engine.connect() as connection:
        await connection.run_sync(_run)
    await engine.dispose()


asyncio.run(_main())
