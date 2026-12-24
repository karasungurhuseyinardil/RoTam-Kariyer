"""herkese açık sayfalardan okunan kaynaklar

Revision ID: 0002
Revises: 0001
"""

import json

import sqlalchemy as sa
from alembic import op

revision = "0002"
down_revision = "0001"
branch_labels = None
depends_on = None

_COMPANIES = {
    "ashby-tr": {"biggergames": "Bigger Games", "codeway": "Codeway"},
    "greenhouse-tr": {"wpp": "WPP"},
    "recruitee-tr": {"parasut": "Paraşüt"},
}


def upgrade() -> None:
    op.add_column("job_sources", sa.Column("cursor", sa.Integer(), server_default="0", nullable=False), schema="jobhub")
    # Yeni kaynaklar servis açılırken eklenir. Burada yalnızca önceden kurulmuş veritabanındaki satırlar güncellenir.
    for code, companies in _COMPANIES.items():
        op.execute(
            sa.text(
                "UPDATE jobhub.job_sources SET config = jsonb_set(config, '{companies}', CAST(:added AS jsonb) || COALESCE(config->'companies', '{}')), "
                "next_sync_at = NULL WHERE code = :code"
            ).bindparams(added=json.dumps(companies), code=code)
        )
    op.execute("UPDATE jobhub.job_sources SET is_enabled = true WHERE code = 'recruitee-tr'")
    op.execute(
        "UPDATE jobhub.job_sources SET is_enabled = true, interval_minutes = 360, stale_after_days = 6, priority = 30, next_sync_at = NULL, "
        """config = '{"fresh_pages": 25, "archive_pages": 125}' WHERE code = 'iskur'"""
    )


def downgrade() -> None:
    op.execute("UPDATE jobhub.job_sources SET is_enabled = false WHERE code IN ('iskur', 'recruitee-tr')")
    op.drop_column("job_sources", "cursor", schema="jobhub")
