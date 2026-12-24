FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/backend/RoTam.sln src/backend/
COPY src/backend/RoTam.Domain/RoTam.Domain.csproj src/backend/RoTam.Domain/
COPY src/backend/RoTam.Application/RoTam.Application.csproj src/backend/RoTam.Application/
COPY src/backend/RoTam.Infrastructure/RoTam.Infrastructure.csproj src/backend/RoTam.Infrastructure/
COPY src/backend/RoTam.Api/RoTam.Api.csproj src/backend/RoTam.Api/
RUN dotnet restore src/backend/RoTam.Api/RoTam.Api.csproj
COPY src/backend/ src/backend/
RUN dotnet publish src/backend/RoTam.Api/RoTam.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# İlan servisi (src/jobhub) isteğe bağlı olarak aynı konteynerde çalışır; bkz. start.sh
COPY src/jobhub/requirements.txt /tmp/requirements.txt
RUN apt-get update && apt-get install -y --no-install-recommends python3 python3-venv \
 && python3 -m venv /opt/jobhub && /opt/jobhub/bin/pip install --no-cache-dir -r /tmp/requirements.txt \
 && rm -rf /var/lib/apt/lists/* /tmp/requirements.txt
COPY src/jobhub/alembic.ini /srv/jobhub/
COPY src/jobhub/migrations /srv/jobhub/migrations
COPY src/jobhub/app /srv/jobhub/app
RUN useradd -m -u 1001 rotam && mkdir -p /var/rotam/cv && chown -R rotam:rotam /var/rotam
USER rotam
COPY --from=build /app/publish .
COPY src/backend/start.sh /usr/local/bin/start.sh
ENV ASPNETCORE_URLS=http://+:8080
ENV Storage__CvRoot=/var/rotam/cv
EXPOSE 8080
ENTRYPOINT ["sh", "/usr/local/bin/start.sh"]
