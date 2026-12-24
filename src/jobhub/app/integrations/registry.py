from dataclasses import dataclass, field
from typing import Any

from app.integrations import ats, feeds, open_apis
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
        feeds.IskurAdapter,
        feeds.PushAdapter,
    )
}
# Panelden yeni kaynak eklenirken seçilebilen türler.
CUSTOM_KINDS = ("career_page", "rss", "push")


def build_adapter(source: JobSource) -> JobSourceAdapter:
    return ADAPTERS[source.adapter](SourceConfig(source.code, source.allowed_hosts, source.config))


@dataclass(frozen=True)
class SeedSource:
    code: str
    name: str
    adapter: str
    hosts: list[str]
    priority: int
    enabled: bool = True
    interval_minutes: int = 480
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
        config={"companies": {"rollic": "Rollic", "bybit": "Bybit", "binance": "Binance", "okx": "OKX", "tripledotstudios": "Tripledot Studios"}},
    ),
    SeedSource(
        "ashby-tr",
        "Şirket kariyer sayfaları (Ashby)",
        "ashby",
        ["jobs.ashbyhq.com"],
        90,
        config={"companies": {"voodoo": "Voodoo", "circlegames": "Circle Games", "agavegames": "Agave Games", "fal-ai": "fal"}},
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
    SeedSource("recruitee-tr", "Şirket kariyer sayfaları (Recruitee)", "recruitee", ["*.recruitee.com"], 90, enabled=False, config={"companies": {}}),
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
    SeedSource("iskur", "İŞKUR", "iskur", ["www.iskur.gov.tr", "esube.iskur.gov.tr"], 80, enabled=False),
]
