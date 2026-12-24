from collections.abc import Mapping
from dataclasses import dataclass, field
from datetime import datetime
from typing import Any

from app.integrations import ats, feeds, open_apis, scrapers
from app.integrations.base import JobSourceAdapter, SourceConfig
from app.models import JobSource

ADAPTERS: dict[str, type[JobSourceAdapter]] = {
    adapter.kind: adapter
    for adapter in (
        ats.SmartRecruitersAdapter,
        ats.LeverAdapter,
        ats.GreenhouseAdapter,
        ats.AshbyAdapter,
        ats.WorkableAdapter,
        ats.RecruiteeAdapter,
        open_apis.RemotiveAdapter,
        open_apis.ArbeitnowAdapter,
        open_apis.JobicyAdapter,
        open_apis.HimalayasAdapter,
        open_apis.JoobleAdapter,
        feeds.CareerPageAdapter,
        feeds.RssAdapter,
        feeds.KariyerNetAdapter,
        feeds.LinkedInAdapter,
        feeds.IndeedAdapter,
        feeds.ElemanNetAdapter,
        feeds.SecretCVAdapter,
        feeds.YenibirisAdapter,
        feeds.IsinOlsunAdapter,
        feeds.YouthallAdapter,
        feeds.TechcareerAdapter,
        feeds.WellfoundAdapter,
        scrapers.IskurScraper,
        scrapers.YirmiDortSaatteIsScraper,
        scrapers.KocKariyerimScraper,
        scrapers.HrPeakScraper,
        scrapers.SuccessFactorsScraper,
        scrapers.BaykarScraper,
        feeds.PushAdapter,
    )
}
# Panelden yeni kaynak eklenirken seçilebilen türler.
CUSTOM_KINDS = ("career_page", "rss", "push")


def build_adapter(source: JobSource, known: Mapping[str, datetime] | None = None) -> JobSourceAdapter:
    return ADAPTERS[source.adapter](SourceConfig(source.code, source.allowed_hosts, source.config, source.cursor, known or {}))


@dataclass(frozen=True)
class SeedSource:
    code: str
    name: str
    adapter: str
    hosts: list[str]
    priority: int
    enabled: bool = True
    interval_minutes: int = 480
    stale_after_days: int = 14
    config: dict[str, Any] = field(default_factory=dict)


# İlk kurulumda eklenir; sonraki değişiklikler yönetim panelinden yapılır ve üzerine yazılmaz.
SEEDS = [
    SeedSource(
        "smartrecruiters-tr",
        "Şirket kariyer sayfaları (SmartRecruiters)",
        "smartrecruiters",
        ["jobs.smartrecruiters.com"],
        90,
        config={
            "companies": {
                "AccorHotel": "Accor Otelleri",
                "BoschGroup": "Bosch",
                "DeliveryHero": "Delivery Hero",
                "Securitas": "Securitas",
                "AveryDennison": "Avery Dennison",
                "HMGroup": "H&M",
                "Kronospan": "Kronospan",
                "AbbVie": "AbbVie",
                "NielsenIQ": "NielsenIQ",
                "Eurofins": "Eurofins",
                "SGS": "SGS",
                "Veolia": "Veolia",
            }
        },
    ),
    SeedSource(
        "lever-tr",
        "Şirket kariyer sayfaları (Lever)",
        "lever",
        ["jobs.lever.co", "jobs.eu.lever.co"],
        90,
        config={
            "companies": {
                "trendyol": "Trendyol",
                "insiderone": "Insider One",
                "getmidas": "Midas",
                "dreamgames": "Dream Games",
                "commencis": "Commencis",
                "loopgames": "Loop Games",
                "picus": "Picus Security",
                "iyzico": "iyzico",
                "appsamurai": "AppSamurai",
                "cypher-games": "Cypher Games",
                "spyke-games": "Spyke Games",
            }
        },
    ),
    SeedSource(
        "greenhouse-tr",
        "Şirket kariyer sayfaları (Greenhouse)",
        "greenhouse",
        ["job-boards.greenhouse.io"],
        90,
        config={"companies": {"rollic": "Rollic", "bybit": "Bybit", "binance": "Binance", "okx": "OKX", "tripledotstudios": "Tripledot Studios", "wpp": "WPP"}},
    ),
    SeedSource(
        "ashby-tr",
        "Şirket kariyer sayfaları (Ashby)",
        "ashby",
        ["jobs.ashbyhq.com"],
        90,
        config={
            "companies": {
                "voodoo": "Voodoo",
                "circlegames": "Circle Games",
                "agavegames": "Agave Games",
                "fal-ai": "fal",
                "biggergames": "Bigger Games",
                "codeway": "Codeway",
            }
        },
    ),
    SeedSource(
        "workable-tr",
        "Şirket kariyer sayfaları (Workable)",
        "workable",
        ["apply.workable.com"],
        90,
        config={
            "companies": {
                "vertigogames": "Vertigo Games",
                "wingie-enuygun-group": "Wingie Enuygun",
                "enuygun": "Enuygun",
                "papara": "Papara",
                "getir": "Getir",
                "hepsiburada": "Hepsiburada",
                "peak": "Peak",
                "iyzico": "iyzico",
            }
        },
    ),
    SeedSource("recruitee-tr", "Şirket kariyer sayfaları (Recruitee)", "recruitee", ["*.recruitee.com"], 90, config={"companies": {"parasut": "Paraşüt"}}),
    SeedSource("jooble-tr", "Jooble Türkiye", "jooble", ["tr.jooble.org"], 40),
    SeedSource("jobicy", "Jobicy Uzaktan İlanlar", "jobicy", ["jobicy.com"], 50),
    SeedSource("himalayas", "Himalayas Teknoloji İlanları", "himalayas", ["himalayas.app"], 50),
    SeedSource(
        "arbeitnow",
        "Arbeitnow Teknoloji ve Uzaktan İlanlar",
        "arbeitnow",
        ["www.arbeitnow.com", "www.arbeitnow.co.uk", "www.arbeitnow.fr", "www.arbeitnow.ch", "www.arbeitnow.nl"],
        50,
    ),
    SeedSource("remotive", "Remotive Uzaktan İlanlar", "remotive", ["remotive.com"], 50, enabled=False),
    SeedSource("isveren", "İşverenden doğrudan", "push", ["rotam-web.onrender.com"], 100),
    SeedSource("kariyer-net", "Kariyer.net", "kariyer_net", ["www.kariyer.net"], 70, enabled=False),
    SeedSource("linkedin", "LinkedIn İş İlanları", "linkedin", ["www.linkedin.com", "tr.linkedin.com"], 60, enabled=False),
    SeedSource("indeed-tr", "Indeed Türkiye", "indeed", ["tr.indeed.com"], 50, enabled=False),
    SeedSource("eleman-net", "Eleman.net", "eleman_net", ["www.eleman.net"], 60, enabled=False),
    SeedSource("secretcv", "Secretcv", "secretcv", ["www.secretcv.com"], 60, enabled=False),
    SeedSource("yenibiris", "Yenibiris", "yenibiris", ["www.yenibiris.com"], 60, enabled=False),
    SeedSource("isin-olsun", "İşin Olsun", "isin_olsun", ["isinolsun.com", "www.isinolsun.com"], 60, enabled=False),
    SeedSource("youthall", "Youthall", "youthall", ["www.youthall.com"], 60, enabled=False),
    SeedSource("techcareer", "Techcareer", "techcareer", ["www.techcareer.net"], 60, enabled=False),
    SeedSource("wellfound", "Wellfound", "wellfound", ["wellfound.com"], 50, enabled=False),
    SeedSource(
        "iskur",
        "İŞKUR",
        "iskur",
        ["esube.iskur.gov.tr"],
        30,
        interval_minutes=360,
        stale_after_days=6,
        config={"fresh_pages": 25, "archive_pages": 125},
    ),
    SeedSource("24saatteis", "24 Saatte İş", "24saatteis", ["www.24saatteis.com"], 65, interval_minutes=180),
    SeedSource("koc-kariyerim", "Koç Kariyerim", "koc_kariyerim", ["www.kockariyerim.com"], 90),
    SeedSource(
        "hrpeak-tr",
        "Şirket kariyer sayfaları (HRPeak)",
        "hrpeak",
        ["kariyer.roketsan.com.tr", "kariyer.bim.com.tr", "*.hrpeak.com"],
        90,
        config={
            "companies": {
                "medipol.hrpeak.com": "Medipol Eğitim ve Sağlık Grubu",
                "kariyer.roketsan.com.tr": "Roketsan",
                "kariyer.bim.com.tr": "BİM",
                "tei.hrpeak.com": "TEI - TUSAŞ Motor Sanayii",
                "onurmarket.hrpeak.com": "Onur Market",
            }
        },
    ),
    SeedSource(
        "successfactors-tr",
        "Şirket kariyer sayfaları (SuccessFactors)",
        "successfactors",
        ["careers.eczacibasi.com", "careers.ronesans.com", "careers.borusan.com", "careers.calik.com", "kariyer.gratis.com"],
        90,
        config={
            "companies": {
                "careers.eczacibasi.com": "Eczacıbaşı",
                "careers.ronesans.com": "Rönesans Holding",
                "careers.borusan.com": "Borusan",
                "careers.calik.com": "Çalık Holding",
                "kariyer.gratis.com": "Gratis",
            }
        },
    ),
    SeedSource("baykar", "Baykar Kariyer", "baykar", ["kariyer.baykartech.com"], 90),
]
