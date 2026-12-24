from datetime import datetime
from decimal import Decimal
from typing import Literal

from pydantic import BaseModel, ConfigDict
from pydantic.alias_generators import to_camel

EmploymentType = Literal["full_time", "part_time", "contract", "internship", "seasonal", "freelance"]
WorkModel = Literal["remote", "hybrid", "onsite"]
Seniority = Literal["entry", "junior", "mid", "senior", "lead"]
EducationLevel = Literal["Secondary", "Associate", "Bachelor", "Graduate"]


class CamelModel(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, from_attributes=True)


class RawJob(BaseModel):
    """Adapter'ın kaynaktan okuduğu, henüz yorumlanmamış ilan."""

    external_id: str
    url: str
    title: str
    company: str | None = None
    company_logo: str | None = None
    description: str | None = None
    location: str | None = None
    in_turkey: bool | None = None
    employment_type: str | None = None
    work_model: str | None = None
    seniority: str | None = None
    salary_text: str | None = None
    salary_min: Decimal | None = None
    salary_max: Decimal | None = None
    currency: str | None = None
    salary_period: Literal["month", "year"] = "month"
    skills: list[str] = []
    sector: str | None = None
    category_hint: str | None = None
    published_at: datetime | None = None
    # Kaynak kesin tarih vermiyor, yaklaşık aralık biliniyor. İlk atanan tarih korunur, değişiklik sayılmaz.
    published_estimated: bool = False
    expires_at: datetime | None = None
    scope: str = ""


class NormalizedJob(BaseModel):
    """Bütün kaynakların dönüştürüldüğü ortak ilan modeli."""

    external_id: str
    scope: str
    url: str
    title: str
    company: str | None
    company_logo: str | None
    description: str
    location: str
    city: str | None
    district: str | None
    in_turkey: bool
    employment_type: EmploymentType | None
    work_model: WorkModel | None
    seniority: Seniority | None
    salary_min: Decimal | None
    salary_max: Decimal | None
    currency: str | None
    salary_text: str | None
    experience_months: int | None
    education_level: EducationLevel | None
    skills: list[str]
    sector: str | None
    category_hint: str | None
    published_at: datetime
    expires_at: datetime | None
