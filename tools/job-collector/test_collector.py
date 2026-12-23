import unittest
from datetime import datetime, timezone
import sys
import os

sys.path.insert(0, os.path.dirname(__file__))
import collector  # noqa: E402


NOW = datetime(2026, 12, 23, 9, 0, 0, tzinfo=timezone.utc)


class CollectorTests(unittest.TestCase):
    def test_parses_jsonld_jobposting_and_filters_turkey(self):
        html_doc = """
        <html><head>
        <script type="application/ld+json">
        {
          "@context": "https://schema.org",
          "@graph": [
            {
              "@type": "JobPosting",
              "title": "Senior Backend Developer",
              "description": "<p>PostgreSQL ve .NET deneyimi</p>",
              "datePosted": "2026-12-20",
              "employmentType": "FULL_TIME",
              "jobLocationType": "TELECOMMUTE",
              "hiringOrganization": {"name": "Anadolu Tech"},
              "jobLocation": {"address": {"addressLocality": "İstanbul", "addressCountry": "TR"}},
              "baseSalary": {"currency": "TRY", "value": {"minValue": 70000, "maxValue": 95000}},
              "url": "https://kariyer.anadoluet.com.tr/ilan/101"
            },
            {
              "@type": "JobPosting",
              "title": "Foreign Role",
              "hiringOrganization": {"name": "Anadolu Tech"},
              "jobLocation": {"address": {"addressLocality": "Berlin", "addressCountry": "DE"}},
              "url": "https://kariyer.anadoluet.com.tr/ilan/102"
            },
            {
              "@type": "JobPosting",
              "title": "OffHost Role",
              "hiringOrganization": {"name": "Evil"},
              "jobLocation": {"address": {"addressLocality": "Ankara", "addressCountry": "TR"}},
              "url": "https://evil.example/103"
            }
          ]
        }
        </script></head><body></body></html>
        """
        jobs = collector.parse_jsonld_html(
            html_doc,
            "https://kariyer.anadoluet.com.tr/ilanlar",
            "anadolu-tech",
            "Anadolu Tech",
            "kariyer.anadoluet.com.tr",
            NOW,
            turkey_only=True,
        )
        self.assertEqual(len(jobs), 1)
        job = jobs[0]
        self.assertEqual(job.title, "Senior Backend Developer")
        self.assertEqual(job.company, "Anadolu Tech")
        self.assertEqual(job.workModel, "Uzaktan")
        self.assertEqual(job.employmentType, "Tam zamanlı")
        self.assertEqual(job.salaryRange, "70000-95000 TRY")
        self.assertTrue(job.inTurkey)

    def test_parses_workable_locations_and_skips_foreign(self):
        payload = {
            "name": "Vertigo Games",
            "jobs": [
                {
                    "title": "Unity Developer",
                    "shortcode": "ABC123",
                    "url": "https://apply.workable.com/j/ABC123",
                    "employment_type": "Full-time",
                    "telecommuting": False,
                    "published_on": "2026-12-10",
                    "description": "<p>Oyun motoru</p>",
                    "locations": [{"countryCode": "TR", "city": "Istanbul", "country": "Turkey"}],
                },
                {
                    "title": "German Role",
                    "shortcode": "GER1",
                    "url": "https://apply.workable.com/j/GER1",
                    "locations": [{"countryCode": "DE", "city": "Berlin", "country": "Germany"}],
                },
            ],
        }
        jobs = collector.parse_workable_json(payload, "workable-tr", "Workable", "apply.workable.com", NOW, turkey_only=True)
        self.assertEqual(len(jobs), 1)
        self.assertEqual(jobs[0].externalId, "ABC123")
        self.assertEqual(jobs[0].location, "Istanbul, Turkey")

    def test_parses_rss_and_rejects_doctype(self):
        rss = """<?xml version="1.0" encoding="utf-8"?>
        <rss version="2.0"><channel>
          <item>
            <title>Yazılım Mühendisi - Ankara</title>
            <link>https://kariyer.sirket.com.tr/jobs/1</link>
            <description>Ankara ekibimiz için</description>
            <guid>job-1</guid>
          </item>
          <item>
            <title>Remote Role - Berlin</title>
            <link>https://kariyer.sirket.com.tr/jobs/2</link>
            <description>Germany team</description>
            <guid>job-2</guid>
          </item>
        </channel></rss>"""
        jobs = collector.parse_rss_xml(rss, "sirket-rss", "Şirket", "kariyer.sirket.com.tr", NOW, turkey_only=True)
        self.assertEqual(len(jobs), 1)
        self.assertEqual(jobs[0].externalId, "job-1")
        with self.assertRaises(ValueError):
            collector.parse_rss_xml("<!DOCTYPE foo><rss/>", "sirket-rss", "Şirket", "kariyer.sirket.com.tr", NOW, True)

    def test_blocks_restricted_job_portals(self):
        for bad_url in (
            "https://www.linkedin.com/jobs/view/123",
            "https://www.kariyer.net/is-ilani/test",
            "http://kariyer.sirket.com.tr/http-only",
        ):
            self.assertFalse(collector.validate_public_https_url(bad_url))

    def test_respects_robots_disallow_and_antibot(self):
        class FakeClient(collector.SafeHttpClient):
            def check_robots(self, url: str):
                if "blocked" in url:
                    return False, 0.0
                return True, 0.0

            def get_text(self, url: str):
                if "challenge" in url:
                    return 200, "<html><title>Just a moment...</title><div class='cf-turnstile'></div></html>"
                return 200, "<html></html>"

        client = FakeClient(delay_seconds=0.0)
        with self.assertRaises(PermissionError):
            client.get_respecting_robots("https://kariyer.example.com/blocked")
        with self.assertRaises(PermissionError):
            client.get_respecting_robots("https://kariyer.example.com/challenge")


if __name__ == "__main__":
    unittest.main()
