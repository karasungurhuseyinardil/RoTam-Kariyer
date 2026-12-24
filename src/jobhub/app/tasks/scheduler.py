from apscheduler.schedulers.asyncio import AsyncIOScheduler
from apscheduler.triggers.cron import CronTrigger
from apscheduler.triggers.interval import IntervalTrigger

from app.core.config import get_settings
from app.models import utcnow
from app.services import sync


def build_scheduler() -> AsyncIOScheduler:
    """Zamanı gelen kaynakları düzenli aralıkla başlatır. Birden fazla örnek çalışsa da kaynak kilidi tek eşitleme sağlar."""
    scheduler = AsyncIOScheduler(timezone="Europe/Istanbul", job_defaults={"coalesce": True, "max_instances": 1, "misfire_grace_time": 300})
    scheduler.add_job(sync.sync_due, IntervalTrigger(minutes=get_settings().scheduler_tick_minutes), id="sync-due", next_run_time=utcnow())
    scheduler.add_job(sync.close_expired, IntervalTrigger(hours=1), id="close-expired")
    scheduler.add_job(sync.cleanup, CronTrigger(hour=4, minute=10), id="cleanup")
    return scheduler
