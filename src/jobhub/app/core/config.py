"""Ortam değişkenlerinden okunan ayarlar. Gizli değerlerin varsayılanı yoktur."""

import os
from functools import lru_cache

from pydantic import Field, SecretStr, field_validator
from pydantic_settings import BaseSettings, SettingsConfigDict


class Settings(BaseSettings):
    model_config = SettingsConfigDict(env_prefix="JOBHUB_", env_file=".env", extra="ignore")

    database_url: SecretStr
    service_key: SecretStr
    db_pool_size: int = Field(default=3, ge=1, le=20)
    scheduler_enabled: bool = True
    scheduler_tick_minutes: int = Field(default=5, ge=1, le=120)
    max_parallel_sources: int = Field(default=2, ge=1, le=8)
    docs_enabled: bool = False
    user_agent: str = "RoTamKariyerBot/1.0"
    jooble_api_key: SecretStr | None = None
    log_level: str = "INFO"
    log_retention_days: int = Field(default=30, ge=1, le=365)
    closed_retention_days: int = Field(default=30, ge=7, le=730)
    history_retention_days: int = Field(default=90, ge=7, le=730)

    @field_validator("service_key")
    @classmethod
    def _long_key(cls, value: SecretStr) -> SecretStr:
        if len(value.get_secret_value()) < 32:
            raise ValueError("JOBHUB_SERVICE_KEY en az 32 karakter olmalıdır.")
        return value


@lru_cache
def get_settings() -> Settings:
    return Settings()  # type: ignore[call-arg]


def partner_setting(code: str, name: str) -> str | None:
    """Örn. kariyer-net + FEED_URL için JOBHUB_PARTNER_KARIYER_NET_FEED_URL."""
    value = os.environ.get(f"JOBHUB_PARTNER_{code.replace('-', '_').upper()}_{name}", "").strip()
    return value or None
