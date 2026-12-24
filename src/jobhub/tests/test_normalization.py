from datetime import UTC, datetime, timedelta
from decimal import Decimal

import pytest

from app.schemas.job import RawJob
from app.services.normalization import company_key, experience_months, normalize, parse_salary, title_key
from app.utils.places import tidy_location
from app.utils.text import is_allowed_url, plain_text, url_key

NOW = datetime(2026, 12, 24, tzinfo=UTC)


def raw(**values) -> RawJob:
    return RawJob(**{"external_id": "1", "url": "https://a.com/1", "title": "Yazılım Geliştirici", **values})


@pytest.mark.parametrize("name", ["Örnek Yazılım A.Ş.", "ÖRNEK YAZILIM SAN. VE TİC. LTD. ŞTİ.", "Örnek Yazılım", "ornek yazilim anonim şirketi"])
def test_company_variants_share_a_key(name):
    assert company_key(name) == "ornek yazilim"


@pytest.mark.parametrize("name", [None, "", "Gizli Firma", "Confidential", "-"])
def test_unknown_company_has_no_key(name):
    assert company_key(name) is None


def test_title_key_ignores_gender_and_model_notes():
    assert title_key("Senior Developer (m/f/d)") == title_key("Senior Developer") == title_key("SENIOR DEVELOPER (Remote)")


@pytest.mark.parametrize(
    ("text", "months"),
    [
        ("En az 3 yıl deneyim", 36),
        ("5+ years of experience", 60),
        ("2-4 yıl tecrübe", 24),
        ("Deneyim şartı aranmıyor", 0),
        ("25 yıllık tecrübemizle hizmetinizdeyiz", None),
        ("Dinamik ekip", None),
    ],
)
def test_experience(text, months):
    assert experience_months(text) == months


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("45.000 - 60.000 TL", (Decimal(45000), Decimal(60000), "TRY")),
        ("$120,000 per year", (Decimal(10000), None, "USD")),
        ("Saatlik 200 TL", (None, None, "TRY")),
        ("Rekabetçi", (None, None, None)),
    ],
)
def test_salary(text, expected):
    assert parse_salary(text) == expected


def test_location_work_model_and_level():
    job = normalize(raw(title="Senior Backend Developer (Hibrit)", location="Kadıköy, İSTANBUL, Turkey", employment_type="Full-time"), NOW)
    assert (job.city, job.district, job.in_turkey) == ("İstanbul", "Kadıköy", True)
    assert (job.work_model, job.seniority, job.employment_type) == ("hybrid", "senior", "full_time")


def test_unknown_fields_stay_empty():
    job = normalize(raw(), NOW)
    assert (job.city, job.work_model, job.seniority, job.employment_type, job.salary_min, job.education_level) == (None,) * 6
    assert job.published_at == NOW


def test_future_publish_date_is_clamped():
    assert normalize(raw(published_at=NOW + timedelta(days=3)), NOW).published_at == NOW


def test_yearly_salary_becomes_monthly():
    job = normalize(raw(salary_min=60000, salary_max=120000, currency="usd", salary_period="year"), NOW)
    assert (job.salary_min, job.salary_max, job.currency) == (5000, 10000, "USD")


def test_skills_are_deduplicated():
    assert normalize(raw(skills=["react-js", "React"]), NOW).skills == ["React"]


def test_plain_text_drops_scripts_and_keeps_lines():
    assert plain_text("<p>Bir</p><script>alert(1)</script><ul><li>İki</li></ul>") == "Bir\nİki"


def test_url_key_ignores_tracking():
    assert url_key("https://www.a.com/is/1/?utm_source=x") == url_key("https://a.com/is/1")
    assert url_key("https://a.com/is?id=1") != url_key("https://a.com/is?id=2")


@pytest.mark.parametrize(
    "url", ["http://a.com/1", "https://evil.com/1", "https://a.com@evil.com/", "https://a.com:8443/", "javascript:alert(1)", "https://xa.com/"]
)
def test_foreign_urls_are_rejected(url):
    assert not is_allowed_url(url, ["a.com"])


def test_location_text_is_tidied():
    assert tidy_location("Istanbul, ., Turkey", True) == "İstanbul, Türkiye"
    assert tidy_location("Beykoz, Istanbul, İSTANBUL, Türkiye", True) == "Beykoz, İstanbul, Türkiye"
    assert tidy_location("Berlin, Berlin", False) == "Berlin"
    assert tidy_location("., -", True) == ""
