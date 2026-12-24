"""Aynı ilanın farklı kaynaklardaki kopyalarını bulur.

URL eşitliği kesin kabul edilir. Diğer durumlarda bilinen alanların ağırlıklı benzerliği hesaplanır; bilinmeyen alan
puanı düşürmez, ağırlığı diğerlerine dağıtılır. Kesin olmayan eşleşmeler birleştirilmez, yönetici incelemesine gider.
"""

import re
import uuid
from dataclasses import dataclass, field
from datetime import datetime
from typing import Any

from rapidfuzz import fuzz

from app.utils.text import fold

AUTO_MERGE = 0.88
REVIEW = 0.72
_WEIGHTS = {"company": 0.35, "title": 0.30, "location": 0.15, "description": 0.15, "date": 0.05}


@dataclass(frozen=True)
class Fingerprint:
    company_id: uuid.UUID | None
    company_key: str | None
    title_key: str
    city: str | None
    district: str | None
    in_turkey: bool
    work_model: str | None
    seniority: str | None
    employment_type: str | None
    description: str
    published_at: datetime
    url_keys: frozenset[str] = field(default_factory=frozenset)


@dataclass(frozen=True)
class Match:
    score: float
    parts: dict[str, float]
    auto: bool
    review: bool

    @property
    def reasons(self) -> dict[str, Any]:
        return {name: round(value, 3) for name, value in self.parts.items()}


def _location(a: Fingerprint, b: Fingerprint) -> float | None:
    if a.in_turkey != b.in_turkey:
        return 0.0
    if a.city and b.city:
        if a.city != b.city:
            return 0.0
        return 0.5 if a.district and b.district and a.district != b.district else 1.0
    if not a.city and not b.city and a.work_model == b.work_model == "remote":
        return 1.0
    return None


def _date(a: Fingerprint, b: Fingerprint) -> float:
    days = abs((a.published_at - b.published_at).days)
    return 1.0 if days <= 3 else 0.7 if days <= 14 else 0.3 if days <= 45 else 0.0


def _conflict(a: Fingerprint, b: Fingerprint) -> bool:
    """Benzer görünse de farklı pozisyon olduğunu gösteren işaretler."""
    if a.seniority and b.seniority and a.seniority != b.seniority:
        return True
    if a.employment_type and b.employment_type and "internship" in (a.employment_type, b.employment_type) and a.employment_type != b.employment_type:
        return True
    return re.findall(r"\d+", a.title_key) != re.findall(r"\d+", b.title_key)


def compare(a: Fingerprint, b: Fingerprint) -> Match:
    if a.url_keys & b.url_keys:
        return Match(1.0, {"url": 1.0}, True, False)
    parts: dict[str, float] = {"title": fuzz.token_sort_ratio(a.title_key, b.title_key) / 100, "date": _date(a, b)}
    if a.company_key and b.company_key:
        same = a.company_id is not None and a.company_id == b.company_id
        parts["company"] = 1.0 if same else fuzz.token_sort_ratio(a.company_key, b.company_key) / 100
    location = _location(a, b)
    if location is not None:
        parts["location"] = location
    texts = [fold(x.description[:1500]) for x in (a, b)]
    if min(map(len, texts)) >= 80:
        parts["description"] = fuzz.token_set_ratio(*texts) / 100

    score = sum(_WEIGHTS[k] * v for k, v in parts.items()) / sum(_WEIGHTS[k] for k in parts)
    company, description = parts.get("company"), parts.get("description", 0.0)
    conflict = _conflict(a, b) or location == 0.0
    # Konum bilinmiyorsa aynı unvanın başka şehir ilanı olabilir; açıklama da örtüşmelidir.
    placed = location == 1.0 or (location is None and description >= 0.9)
    auto = score >= AUTO_MERGE and not conflict and company is not None and company >= 0.9 and parts["title"] >= 0.9 and placed
    plausible = company >= 0.8 if company is not None else parts["title"] >= 0.95 and description >= 0.85
    return Match(round(score, 4), parts, auto, not auto and not conflict and score >= REVIEW and plausible)
