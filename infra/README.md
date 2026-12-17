# Infrastructure

This folder describes the local and CI infrastructure for MarketMind AI. The executable definitions live at the repository root and next to each service.

| File | Purpose |
| --- | --- |
| `compose.yaml` | Local stack: PostgreSQL 18.1, private Python analytics service, .NET API, nginx-served web dashboard. Only the web entry point is published (`127.0.0.1:8080` by default). |
| `src/api/Dockerfile` | Multi-stage .NET 10 SDK build, ASP.NET 10 runtime image, non-root user. Contains the checked-in synthetic sample under `/app/samples`. |
| `src/ai/Dockerfile` | Python 3.12 image for the private FastAPI service, non-root user. No database client access. |
| `web/Dockerfile`, `web/nginx.conf` | Node 24 build of the React app, served by nginx. Proxies `/instruments`, `/series`, `/anomalies`, `/health`, `/diagnostics` and `/ingestion` to `api:8080`. |
| `.github/workflows/ci.yml` | Python tests, .NET unit and provider contract tests against a PostgreSQL service container, web build, and a full-stack browser smoke job. |

## Compose stack

```bash
cp .env.example .env   # replace the placeholder passwords, admin key and AI token
docker compose config  # validate the rendered configuration
docker compose up --build
```

Then run the admin ingestion job against the web entry point:

```bash
curl -X POST http://127.0.0.1:8080/ingestion/runs \
  -H 'Content-Type: application/json' \
  -H 'X-Admin-Key: <MARKETMIND_ADMIN_KEY>' \
  -d '{"source":"synthetic-wti","seriesIds":["SYN-WTI-DAILY"]}'
```

Open `http://127.0.0.1:8080`.

Notes:

- PostgreSQL 18 images keep `PGDATA` under `/var/lib/postgresql/18/docker`, so the named volume mounts `/var/lib/postgresql`.
- The API applies EF Core migrations at startup in Compose (`Persistence__AutoMigrate=true`). Migrations live in `src/api/MarketMind.Persistence.PostgreSql.Migrations`.
- Raw source snapshots are kept in the `raw-snapshots` volume at `/app/data/raw-snapshots`.
- The database, API and Python service have no published host ports in Compose. Use `docker compose exec postgres psql -U marketmind -d marketmind` for inspection.
- Compose and the images were syntax-checked with `docker compose config`; they were not started as part of the first milestone verification.

## Host development database

For host-based development and contract tests, start a disposable PostgreSQL container on loopback port 55433:

```bash
docker run -d --name marketmind-postgres-dev \
  -e POSTGRES_DB=marketmind \
  -e POSTGRES_USER=marketmind \
  -e POSTGRES_PASSWORD=marketmind_dev_password \
  -p 127.0.0.1:55433:5432 \
  postgres:18.1-alpine
```

The container name is only an example. Do not remove or modify containers that belong to other projects.

## Backups and recovery (planned for later milestones)

Raw snapshots are content-addressed by SHA-256 and can be re-inspected; PostgreSQL holds the canonical records. A backup/restore drill and a point-in-time recovery procedure are not implemented in the first milestone.
