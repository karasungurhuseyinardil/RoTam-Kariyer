#!/bin/sh
# JobHub__Embedded=true ise ilan servisi (src/jobhub) aynı konteynerde, yalnızca 127.0.0.1 üzerinden çalışır.
# Ayrı bir servis gerekmez; ortak anahtar her açılışta rastgele üretilir. İlan servisi dursa bile API çalışır.
db="${ConnectionStrings__Career:-$DATABASE_URL}"
if [ "$JobHub__Embedded" = "true" ] && [ -z "$JobHub__BaseUrl" ]; then
  case "$db" in
    postgres://* | postgresql://*)
      JobHub__BaseUrl=http://127.0.0.1:8099
      JobHub__ServiceKey=$(od -An -N32 -tx1 /dev/urandom | tr -d ' \n')
      export JobHub__BaseUrl JobHub__ServiceKey
      (
        # Bellek biterse önce ilan servisi sonlansın.
        echo 900 > /proc/self/oom_score_adj 2>/dev/null
        cd /srv/jobhub || exit
        # API'nin diğer gizli ayarları bu sürece aktarılmaz.
        while :; do
          env -i PATH="/opt/jobhub/bin:/usr/bin:/bin" PYTHONUNBUFFERED=1 PYTHONDONTWRITEBYTECODE=1 MALLOC_ARENA_MAX=2 \
            JOBHUB_DATABASE_URL="$db" JOBHUB_SERVICE_KEY="$JobHub__ServiceKey" JOBHUB_JOOBLE_API_KEY="$Providers__Jooble__ApiKey" \
            JOBHUB_DB_POOL_SIZE=2 JOBHUB_MAX_PARALLEL_SOURCES=1 \
            sh -c 'python -m alembic upgrade head && exec uvicorn app.main:app --host 127.0.0.1 --port 8099 --workers 1 --no-access-log'
          echo "İlan servisi durdu, 60 saniye sonra yeniden başlatılacak." >&2
          sleep 60
        done
      ) &
      ;;
    *) echo "JobHub__Embedded için bağlantı adresi postgresql:// ile başlamalıdır; ilan servisi başlatılmadı." >&2 ;;
  esac
fi
exec dotnet RoTam.Api.dll
