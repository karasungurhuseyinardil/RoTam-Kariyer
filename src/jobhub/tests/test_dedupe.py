import uuid
from dataclasses import replace
from datetime import UTC, datetime, timedelta

from app.services.dedupe import Fingerprint, compare

NOW = datetime(2026, 12, 24, tzinfo=UTC)
TEXT = "Ekibimize katılacak, Python ve PostgreSQL ile servis geliştirecek, testlerini yazacak bir mühendis arıyoruz. Bulut deneyimi artıdır."
COMPANY = uuid.uuid4()
BASE = Fingerprint(COMPANY, "ornek yazilim", "backend developer", "İstanbul", None, True, "hybrid", None, "full_time", TEXT, NOW, frozenset({"a"}))


def other(**values) -> Fingerprint:
    return replace(BASE, **{"url_keys": frozenset({"b"}), **values})


def test_same_url_is_certain():
    assert compare(BASE, replace(other(), title_key="baska", url_keys=frozenset({"a"}))).auto


def test_same_job_on_two_platforms_merges():
    assert compare(BASE, other(published_at=NOW - timedelta(days=2), description=TEXT + " Yan haklar.")).auto


def test_different_city_is_a_different_job():
    match = compare(BASE, other(city="Ankara"))
    assert not match.auto and not match.review


def test_different_level_is_a_different_job():
    assert not compare(replace(BASE, seniority="senior"), other(seniority="junior")).auto


def test_internship_and_full_time_do_not_merge():
    assert not compare(BASE, other(employment_type="internship")).auto


def test_numbered_titles_do_not_merge():
    assert not compare(replace(BASE, title_key="proje 1 muhendis"), other(title_key="proje 2 muhendis")).auto


def test_unknown_company_never_merges_without_url():
    match = compare(BASE, other(company_id=None, company_key=None))
    assert not match.auto and match.review


def test_unknown_city_needs_matching_description():
    assert not compare(BASE, other(city=None, description="")).auto
    assert compare(BASE, other(city=None)).auto


def test_similar_title_goes_to_review():
    match = compare(BASE, other(title_key="backend software developer", description="kisa"))
    assert match.review and not match.auto
