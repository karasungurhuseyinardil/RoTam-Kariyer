# RoTam ilan servisi (jobhub)

Özel sektör ilanlarını izinli kaynaklardan toplar, ortak biçime çevirir, aynı ilanları birleştirir ve RoTam API'sine verir. Tarayıcıya açık değildir; yalnızca RoTam API'si imzalı istekle çağırır. Kullanıcı, üyelik ve ödeme bilgisi tutmaz.

Mimari, kaynakların durumu ve yeni kaynak ekleme: [docs/ilan-servisi.md](../../docs/ilan-servisi.md)

## Yerelde çalıştırma

Python 3.12+ ve RoTam'ın kullandığı PostgreSQL gerekir.

    cd src/jobhub
    python -m venv .venv
    .venv\Scripts\pip install -r requirements-dev.txt
    copy .env.example .env        # JOBHUB_DATABASE_URL ve JOBHUB_SERVICE_KEY değerlerini doldurun
    .venv\Scripts\alembic upgrade head
    .venv\Scripts\uvicorn app.main:app --port 8099

RoTam API'sinde `JobHub__BaseUrl=http://localhost:8099` ve aynı değerle `JobHub__ServiceKey` tanımlanır.

## Test

    .venv\Scripts\ruff check .
    .venv\Scripts\python -m pytest

Testler `JOBHUB_DATABASE_URL` veritabanını kullanır, şemayı kurar ve tablolarını boşaltır; veritabanının adında `test` geçmesi zorunludur. Dış sitelere istek atılmaz.
