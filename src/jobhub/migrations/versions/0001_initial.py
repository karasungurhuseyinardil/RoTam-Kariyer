"""initial

Revision ID: 0001
Revises: 
"""

import sqlalchemy as sa
from alembic import op
from sqlalchemy.dialects import postgresql
revision = '0001'
down_revision = None
branch_labels = None
depends_on = None


def upgrade() -> None:
    op.execute('CREATE SEQUENCE jobhub.job_revision')
    op.create_table('companies',
    sa.Column('id', sa.Uuid(), nullable=False),
    sa.Column('name', sa.String(length=250), nullable=False),
    sa.Column('logo_url', sa.String(length=1000), nullable=True),
    sa.Column('is_verified', sa.Boolean(), nullable=False),
    sa.Column('created_at', sa.DateTime(timezone=True), nullable=False),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_companies')),
    schema='jobhub'
    )
    op.create_index(op.f('ix_companies_name'), 'companies', ['name'], unique=False, schema='jobhub')
    op.create_table('hub_state',
    sa.Column('id', sa.Integer(), nullable=False),
    sa.Column('epoch', sa.Uuid(), nullable=False),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_hub_state')),
    schema='jobhub'
    )
    op.create_table('job_sources',
    sa.Column('id', sa.Uuid(), nullable=False),
    sa.Column('code', sa.String(length=80), nullable=False),
    sa.Column('name', sa.String(length=250), nullable=False),
    sa.Column('adapter', sa.String(length=40), nullable=False),
    sa.Column('allowed_hosts', postgresql.ARRAY(sa.String(length=253)), nullable=False),
    sa.Column('config', postgresql.JSONB(astext_type=sa.Text()), nullable=False),
    sa.Column('is_enabled', sa.Boolean(), nullable=False),
    sa.Column('interval_minutes', sa.Integer(), nullable=False),
    sa.Column('priority', sa.Integer(), nullable=False),
    sa.Column('stale_after_days', sa.Integer(), nullable=False),
    sa.Column('next_sync_at', sa.DateTime(timezone=True), nullable=True),
    sa.Column('running_since', sa.DateTime(timezone=True), nullable=True),
    sa.Column('last_success_at', sa.DateTime(timezone=True), nullable=True),
    sa.Column('last_failure_at', sa.DateTime(timezone=True), nullable=True),
    sa.Column('last_error', sa.String(length=500), nullable=True),
    sa.Column('consecutive_failures', sa.Integer(), nullable=False),
    sa.Column('created_at', sa.DateTime(timezone=True), nullable=False),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_job_sources')),
    sa.UniqueConstraint('code', name=op.f('uq_job_sources_code')),
    schema='jobhub'
    )
    op.create_table('skills',
    sa.Column('id', sa.Integer(), nullable=False),
    sa.Column('slug', sa.String(length=100), nullable=False),
    sa.Column('name', sa.String(length=100), nullable=False),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_skills')),
    sa.UniqueConstraint('slug', name=op.f('uq_skills_slug')),
    schema='jobhub'
    )
    op.create_table('company_aliases',
    sa.Column('key', sa.String(length=250), nullable=False),
    sa.Column('company_id', sa.Uuid(), nullable=False),
    sa.ForeignKeyConstraint(['company_id'], ['jobhub.companies.id'], name=op.f('fk_company_aliases_company_id'), ondelete='CASCADE'),
    sa.PrimaryKeyConstraint('key', name=op.f('pk_company_aliases')),
    schema='jobhub'
    )
    op.create_index(op.f('ix_company_aliases_company_id'), 'company_aliases', ['company_id'], unique=False, schema='jobhub')
    op.create_table('jobs',
    sa.Column('id', sa.Uuid(), nullable=False),
    sa.Column('company_id', sa.Uuid(), nullable=True),
    sa.Column('primary_link_id', sa.Uuid(), nullable=True),
    sa.Column('title', sa.String(length=250), nullable=False),
    sa.Column('title_key', sa.String(length=250), nullable=False),
    sa.Column('description', sa.Text(), nullable=False),
    sa.Column('location', sa.String(length=250), nullable=False),
    sa.Column('city', sa.String(length=60), nullable=True),
    sa.Column('district', sa.String(length=60), nullable=True),
    sa.Column('in_turkey', sa.Boolean(), nullable=False),
    sa.Column('employment_type', sa.String(length=20), nullable=True),
    sa.Column('work_model', sa.String(length=20), nullable=True),
    sa.Column('seniority', sa.String(length=20), nullable=True),
    sa.Column('salary_min', sa.Numeric(precision=18, scale=2), nullable=True),
    sa.Column('salary_max', sa.Numeric(precision=18, scale=2), nullable=True),
    sa.Column('currency', sa.String(length=3), nullable=True),
    sa.Column('salary_text', sa.String(length=120), nullable=True),
    sa.Column('experience_months', sa.Integer(), nullable=True),
    sa.Column('education_level', sa.String(length=20), nullable=True),
    sa.Column('sector', sa.String(length=100), nullable=True),
    sa.Column('category_hint', sa.String(length=40), nullable=True),
    sa.Column('published_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('expires_at', sa.DateTime(timezone=True), nullable=True),
    sa.Column('first_seen_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('last_seen_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('is_active', sa.Boolean(), nullable=False),
    sa.Column('is_verified', sa.Boolean(), nullable=False),
    sa.Column('is_hidden', sa.Boolean(), nullable=False),
    sa.Column('deleted_at', sa.DateTime(timezone=True), nullable=True),
    sa.Column('merged_into_id', sa.Uuid(), nullable=True),
    sa.Column('revision', sa.BigInteger(), server_default=sa.text("nextval('jobhub.job_revision')"), nullable=False),
    sa.ForeignKeyConstraint(['company_id'], ['jobhub.companies.id'], name=op.f('fk_jobs_company_id')),
    sa.ForeignKeyConstraint(['merged_into_id'], ['jobhub.jobs.id'], name=op.f('fk_jobs_merged_into_id')),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_jobs')),
    sa.UniqueConstraint('revision', name=op.f('uq_jobs_revision')),
    schema='jobhub'
    )
    op.create_index('ix_jobs_active_city', 'jobs', ['is_active', 'city'], unique=False, schema='jobhub')
    op.create_index('ix_jobs_active_employment', 'jobs', ['is_active', 'employment_type'], unique=False, schema='jobhub')
    op.create_index('ix_jobs_active_published', 'jobs', ['is_active', 'in_turkey', 'published_at'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_jobs_company_id'), 'jobs', ['company_id'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_jobs_first_seen_at'), 'jobs', ['first_seen_at'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_jobs_merged_into_id'), 'jobs', ['merged_into_id'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_jobs_title_key'), 'jobs', ['title_key'], unique=False, schema='jobhub')
    op.create_table('source_sync_history',
    sa.Column('id', sa.Uuid(), nullable=False),
    sa.Column('source_id', sa.Uuid(), nullable=False),
    sa.Column('trigger', sa.String(length=20), nullable=False),
    sa.Column('status', sa.String(length=20), nullable=False),
    sa.Column('started_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('finished_at', sa.DateTime(timezone=True), nullable=True),
    sa.Column('fetched', sa.Integer(), nullable=False),
    sa.Column('created', sa.Integer(), nullable=False),
    sa.Column('updated', sa.Integer(), nullable=False),
    sa.Column('unchanged', sa.Integer(), nullable=False),
    sa.Column('merged', sa.Integer(), nullable=False),
    sa.Column('rejected', sa.Integer(), nullable=False),
    sa.Column('deactivated', sa.Integer(), nullable=False),
    sa.Column('error', sa.String(length=500), nullable=True),
    sa.ForeignKeyConstraint(['source_id'], ['jobhub.job_sources.id'], name=op.f('fk_source_sync_history_source_id'), ondelete='CASCADE'),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_source_sync_history')),
    schema='jobhub'
    )
    op.create_index('ix_source_sync_history_source_started', 'source_sync_history', ['source_id', 'started_at'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_source_sync_history_started_at'), 'source_sync_history', ['started_at'], unique=False, schema='jobhub')
    op.create_table('duplicate_candidates',
    sa.Column('id', sa.Uuid(), nullable=False),
    sa.Column('job_a_id', sa.Uuid(), nullable=False),
    sa.Column('job_b_id', sa.Uuid(), nullable=False),
    sa.Column('score', sa.Float(), nullable=False),
    sa.Column('reasons', postgresql.JSONB(astext_type=sa.Text()), nullable=False),
    sa.Column('status', sa.String(length=10), nullable=False),
    sa.Column('created_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('reviewed_at', sa.DateTime(timezone=True), nullable=True),
    sa.ForeignKeyConstraint(['job_a_id'], ['jobhub.jobs.id'], name=op.f('fk_duplicate_candidates_job_a_id'), ondelete='CASCADE'),
    sa.ForeignKeyConstraint(['job_b_id'], ['jobhub.jobs.id'], name=op.f('fk_duplicate_candidates_job_b_id'), ondelete='CASCADE'),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_duplicate_candidates')),
    sa.UniqueConstraint('job_a_id', 'job_b_id', name=op.f('uq_duplicate_candidates_job_a_id_job_b_id')),
    schema='jobhub'
    )
    op.create_index(op.f('ix_duplicate_candidates_job_b_id'), 'duplicate_candidates', ['job_b_id'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_duplicate_candidates_status'), 'duplicate_candidates', ['status'], unique=False, schema='jobhub')
    op.create_table('job_skills',
    sa.Column('job_id', sa.Uuid(), nullable=False),
    sa.Column('skill_id', sa.Integer(), nullable=False),
    sa.ForeignKeyConstraint(['job_id'], ['jobhub.jobs.id'], name=op.f('fk_job_skills_job_id'), ondelete='CASCADE'),
    sa.ForeignKeyConstraint(['skill_id'], ['jobhub.skills.id'], name=op.f('fk_job_skills_skill_id'), ondelete='CASCADE'),
    sa.PrimaryKeyConstraint('job_id', 'skill_id', name=op.f('pk_job_skills')),
    schema='jobhub'
    )
    op.create_index(op.f('ix_job_skills_skill_id'), 'job_skills', ['skill_id'], unique=False, schema='jobhub')
    op.create_table('job_source_links',
    sa.Column('id', sa.Uuid(), nullable=False),
    sa.Column('job_id', sa.Uuid(), nullable=False),
    sa.Column('source_id', sa.Uuid(), nullable=False),
    sa.Column('external_id', sa.String(length=200), nullable=False),
    sa.Column('scope', sa.String(length=120), nullable=False),
    sa.Column('url', sa.String(length=2048), nullable=False),
    sa.Column('url_key', sa.String(length=64), nullable=False),
    sa.Column('payload', postgresql.JSONB(astext_type=sa.Text()), nullable=False),
    sa.Column('content_hash', sa.String(length=64), nullable=False),
    sa.Column('published_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('expires_at', sa.DateTime(timezone=True), nullable=True),
    sa.Column('first_seen_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('last_seen_at', sa.DateTime(timezone=True), nullable=False),
    sa.Column('is_active', sa.Boolean(), nullable=False),
    sa.ForeignKeyConstraint(['job_id'], ['jobhub.jobs.id'], name=op.f('fk_job_source_links_job_id'), ondelete='CASCADE'),
    sa.ForeignKeyConstraint(['source_id'], ['jobhub.job_sources.id'], name=op.f('fk_job_source_links_source_id')),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_job_source_links')),
    sa.UniqueConstraint('source_id', 'external_id', name=op.f('uq_job_source_links_source_id_external_id')),
    schema='jobhub'
    )
    op.create_index(op.f('ix_job_source_links_job_id'), 'job_source_links', ['job_id'], unique=False, schema='jobhub')
    op.create_index('ix_job_source_links_source_active', 'job_source_links', ['source_id', 'is_active', 'last_seen_at'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_job_source_links_url_key'), 'job_source_links', ['url_key'], unique=False, schema='jobhub')
    op.create_table('scraping_logs',
    sa.Column('id', sa.BigInteger(), nullable=False),
    sa.Column('source_id', sa.Uuid(), nullable=False),
    sa.Column('sync_id', sa.Uuid(), nullable=True),
    sa.Column('level', sa.String(length=10), nullable=False),
    sa.Column('code', sa.String(length=40), nullable=False),
    sa.Column('message', sa.String(length=500), nullable=False),
    sa.Column('created_at', sa.DateTime(timezone=True), nullable=False),
    sa.ForeignKeyConstraint(['source_id'], ['jobhub.job_sources.id'], name=op.f('fk_scraping_logs_source_id'), ondelete='CASCADE'),
    sa.ForeignKeyConstraint(['sync_id'], ['jobhub.source_sync_history.id'], name=op.f('fk_scraping_logs_sync_id'), ondelete='CASCADE'),
    sa.PrimaryKeyConstraint('id', name=op.f('pk_scraping_logs')),
    schema='jobhub'
    )
    op.create_index(op.f('ix_scraping_logs_created_at'), 'scraping_logs', ['created_at'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_scraping_logs_source_id'), 'scraping_logs', ['source_id'], unique=False, schema='jobhub')
    op.create_index(op.f('ix_scraping_logs_sync_id'), 'scraping_logs', ['sync_id'], unique=False, schema='jobhub')
    op.execute('INSERT INTO jobhub.hub_state (id, epoch) VALUES (1, gen_random_uuid())')


def downgrade() -> None:
    op.drop_index(op.f('ix_scraping_logs_sync_id'), table_name='scraping_logs', schema='jobhub')
    op.drop_index(op.f('ix_scraping_logs_source_id'), table_name='scraping_logs', schema='jobhub')
    op.drop_index(op.f('ix_scraping_logs_created_at'), table_name='scraping_logs', schema='jobhub')
    op.drop_table('scraping_logs', schema='jobhub')
    op.drop_index(op.f('ix_job_source_links_url_key'), table_name='job_source_links', schema='jobhub')
    op.drop_index('ix_job_source_links_source_active', table_name='job_source_links', schema='jobhub')
    op.drop_index(op.f('ix_job_source_links_job_id'), table_name='job_source_links', schema='jobhub')
    op.drop_table('job_source_links', schema='jobhub')
    op.drop_index(op.f('ix_job_skills_skill_id'), table_name='job_skills', schema='jobhub')
    op.drop_table('job_skills', schema='jobhub')
    op.drop_index(op.f('ix_duplicate_candidates_status'), table_name='duplicate_candidates', schema='jobhub')
    op.drop_index(op.f('ix_duplicate_candidates_job_b_id'), table_name='duplicate_candidates', schema='jobhub')
    op.drop_table('duplicate_candidates', schema='jobhub')
    op.drop_index(op.f('ix_source_sync_history_started_at'), table_name='source_sync_history', schema='jobhub')
    op.drop_index('ix_source_sync_history_source_started', table_name='source_sync_history', schema='jobhub')
    op.drop_table('source_sync_history', schema='jobhub')
    op.drop_index(op.f('ix_jobs_title_key'), table_name='jobs', schema='jobhub')
    op.drop_index(op.f('ix_jobs_merged_into_id'), table_name='jobs', schema='jobhub')
    op.drop_index(op.f('ix_jobs_first_seen_at'), table_name='jobs', schema='jobhub')
    op.drop_index(op.f('ix_jobs_company_id'), table_name='jobs', schema='jobhub')
    op.drop_index('ix_jobs_active_published', table_name='jobs', schema='jobhub')
    op.drop_index('ix_jobs_active_employment', table_name='jobs', schema='jobhub')
    op.drop_index('ix_jobs_active_city', table_name='jobs', schema='jobhub')
    op.drop_table('jobs', schema='jobhub')
    op.drop_index(op.f('ix_company_aliases_company_id'), table_name='company_aliases', schema='jobhub')
    op.drop_table('company_aliases', schema='jobhub')
    op.drop_table('skills', schema='jobhub')
    op.drop_table('job_sources', schema='jobhub')
    op.drop_table('hub_state', schema='jobhub')
    op.drop_index(op.f('ix_companies_name'), table_name='companies', schema='jobhub')
    op.drop_table('companies', schema='jobhub')
    op.execute('DROP SEQUENCE jobhub.job_revision')
