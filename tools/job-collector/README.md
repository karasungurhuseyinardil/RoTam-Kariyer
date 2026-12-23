# RoTam Kariyer - İzinli Açık Kaynak İlan Toplayıcısı

Bu araç **üçüncü parti paket gerektirmeden** yalnızca Python 3 standart kütüphanesi ile çalışır ve RoTam Kariyer API'sinin `/api/v1/ingest/private-jobs` ucuna entegre olur.

## Desteklenen İzinli Kaynaklar
- `workable` (`apply.workable.com` Widget API)
- `recruitee` (`*.recruitee.com/api/offers/`)
- `lever` (`api.lever.co/v0/postings/`)
- `jsonld` (kurumsal kariyer sayfalarındaki `schema.org/JobPosting` verisi; önce `robots.txt` kontrolü yapar)
- `rss` (açık RSS 2.0 / Atom akışları; `robots.txt` kontrolü yapar)

> **Güvenlik ve uyum:** Araç yalnızca HTTPS adreslerini kabul eder, `robots.txt` kurallarına ve `Crawl-delay` sürelerine uyar, anti-bot / giriş duvarı bulunan portalları (ör. `linkedin.com`, `kariyer.net`) atlar ve hiçbir korumayı aşmaya çalışmaz.

## Kullanım

1. `sources.example.json` dosyasını kopyalayıp kendi izinli şirket kariyer sayfalarınızı veya ATS slug'larınızı ekleyin:
```powershell
Copy-Item tools\job-collector\sources.example.json tools\job-collector\sources.json
```

2. Yerel JSON/CSV dosyasına aktarmak için:
```powershell
python tools\job-collector\collector.py --config tools\job-collector\sources.json --output jobs.json --format json
```

3. Doğrudan RoTam Kariyer API'sine göndermek için (`Ingest:Key` ile aynı anahtar):
```powershell
$env:ROTAM_INGEST_KEY = "<en-az-32-karakter-ingest-anahtarin>"
python tools\job-collector\collector.py --config tools\job-collector\sources.json --push
```

4. Testleri çalıştırmak için:
```powershell
python -m unittest discover -s tools\job-collector -v
```
