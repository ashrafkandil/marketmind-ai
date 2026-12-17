# MarketMind AI — Run and Test in DEV

This guide explains how to build, run and test the first milestone on a development machine (DEV). All commands use Git Bash on Windows or a POSIX shell.

## 1. Prerequisites

| Tool | Version used |
| --- | --- |
| .NET SDK | 10.0.302 |
| Python | 3.12.10 |
| Node.js | 24 (with npm) |
| Docker | 29.10.1 with Compose v5.8.1 |
| Playwright Chromium | installed with `npx playwright install chromium` |

## 2. How the layers connect in DEV

```
Browser (http://127.0.0.1:5175)
   |
   |  HTTP GET/POST, same origin
   |  Vite dev/preview proxy forwards /instruments, /series, /anomalies,
   |  /health, /diagnostics, /ingestion to the API
   v
.NET API (http://127.0.0.1:5081)
   |                         |
   |  typed JSON +           |  EF Core + Npgsql
   |  X-Internal-Token       |  connection string MARKETMIND_DB_CONNECTION
   v                         v
Python AI (http://127.0.0.1:8091)   PostgreSQL (127.0.0.1:55433)
(private, no DB access)             (container marketmind-postgres-dev)
```

DEV ports and ports in Docker Compose are different. In Compose, only the web port `8080` is published.

| Service | DEV URL / port | Compose internal name |
| --- | --- | --- |
| PostgreSQL | `127.0.0.1:55433` | `postgres:5432` |
| Python analytics | `127.0.0.1:8091` | `ai:8091` |
| .NET API | `127.0.0.1:5081` | `api:8080` |
| Web | `127.0.0.1:5175` | `web:8080` (published as `127.0.0.1:8080`) |

Who owns what:

- **TypeScript (web)** calls the .NET API only. It never connects to a database or to Python.
- **.NET API** owns ingestion, authorization, transactions and database access. It calls Python over a private endpoint.
- **Python** receives typed batches and returns rolling statistics and anomaly flags. It never connects to a database.
- **PostgreSQL** is reached only through the provider contracts in `MarketMind.Application`; only the PostgreSQL adapter projects reference EF Core and Npgsql.

Secrets in DEV:

| Variable | Used by | Effect |
| --- | --- | --- |
| `MARKETMIND_ADMIN_KEY` | API | Header `X-Admin-Key` for `POST /ingestion/runs` and `GET /ingestion/runs/{id}`. Unset -> 503, wrong -> 401. |
| `MARKETMIND_AI_TOKEN` | API and Python | Header `X-Internal-Token` on API -> Python calls. Unset -> 503, wrong -> 401. |
| `MARKETMIND_DB_CONNECTION` | API, contract tests | PostgreSQL connection string. Never logged or returned. |

Use local placeholder values in DEV (for example `local_admin_key` and `local_ai_token`). Never commit real secrets.

## 3. Build steps

Run these from the repository root.

```bash
# .NET: restore and build (warnings are errors)
dotnet tool restore
dotnet build src/api/MarketMind.slnx -c Debug

# Python: install dependencies
cd src/ai && python -m pip install -r requirements.txt && cd ../..

# Web: install dependencies and build (tsc --noEmit + vite build)
cd web && npm ci && npm run build && cd ..
```

## 4. Start the stack in DEV (four terminals)

### Terminal 1 — PostgreSQL

Start a disposable loopback container. Do not reuse names of containers from other projects.

```bash
docker run -d --name marketmind-postgres-dev \
  -e POSTGRES_DB=marketmind \
  -e POSTGRES_USER=marketmind \
  -e POSTGRES_PASSWORD=marketmind_dev_password \
  -p 127.0.0.1:55433:5432 \
  postgres:18.1-alpine
```

The API applies migrations at startup when `Persistence__AutoMigrate=true`. To apply them by hand instead:

```bash
dotnet ef database update \
  --project src/api/MarketMind.Persistence.PostgreSql.Migrations \
  --startup-project src/api/MarketMind.Persistence.PostgreSql.Migrations
```

### Terminal 2 — Python analytics service

```bash
cd src/ai
MARKETMIND_AI_TOKEN=local_ai_token \
  python -m uvicorn app.main:app --host 127.0.0.1 --port 8091
```

Check: `curl http://127.0.0.1:8091/health/live` returns `{"status":"ok",...}`.

### Terminal 3 — .NET API

```bash
MARKETMIND_DB_CONNECTION='Host=127.0.0.1;Port=55433;Database=marketmind;Username=marketmind;Password=marketmind_dev_password' \
MARKETMIND_ADMIN_KEY=local_admin_key \
MARKETMIND_AI_TOKEN=local_ai_token \
MARKETMIND_AI_BASEURL=http://127.0.0.1:8091 \
Persistence__AutoMigrate=true \
ASPNETCORE_URLS=http://127.0.0.1:5081 \
  dotnet run --project src/api/MarketMind.Api -c Debug --no-build
```

Check: `curl http://127.0.0.1:5081/health/ready` returns 200 with `schemaVersion` `0001_initial`.

### Terminal 4 — Web dashboard

```bash
cd web
npm run dev       # Vite dev server with API proxy
# or, for the production build:
npm run build && npm run preview
```

Open `http://127.0.0.1:5175`. Before the first ingestion run the chart is empty. This is expected.

## 5. Run one ingestion job

The admin key is required.

```bash
# Start the job -> 202 with jobId and statusUrl
curl -X POST http://127.0.0.1:5081/ingestion/runs \
  -H 'Content-Type: application/json' \
  -H 'X-Admin-Key: local_admin_key' \
  -d '{"source":"synthetic-wti","seriesIds":["SYN-WTI-DAILY"]}'

# Check the run
curl -H 'X-Admin-Key: local_admin_key' http://127.0.0.1:5081/ingestion/runs/<jobId>
```

Expected for the checked-in sample:

- Status moves `queued` -> `Running` -> `Succeeded`.
- `insertedCount` 509, `quarantinedCount` 0, `analysisStatus` `succeeded`.
- A second run with the same content gives `unchangedCount` 509.

Then check the data:

```bash
curl http://127.0.0.1:5081/instruments
curl http://127.0.0.1:5081/anomalies
curl http://127.0.0.1:5081/diagnostics
```

Expected: one instrument labelled `SIMULATED DATA`; exactly one anomaly on `2026-06-17` with score about 23.96 and threshold 3.5.

Refresh the dashboard. You should see the price line, the rolling mean, the red `ANOMALY` label on `2026-06-17` and one row in the anomalies table.

## 6. Test steps

### Python tests

```bash
cd src/ai && python -m pytest
```

Expected: 14 passed.

### .NET unit and contract tests

The contract tests need a real PostgreSQL database. They skip when `MARKETMIND_TEST_DB_CONNECTION` is unset. Do not count skipped tests as passed.

```bash
MARKETMIND_TEST_DB_CONNECTION='Host=127.0.0.1;Port=55433;Database=marketmind;Username=marketmind;Password=marketmind_dev_password;Include Error Detail=false' \
  dotnet test src/api/MarketMind.slnx --no-build -c Debug
```

Expected: 18 unit tests passed and 17 PostgreSQL contract tests passed.

### Web browser smoke test

The test needs a server on port 5175 (dev or preview) and data from one ingestion run.

```bash
cd web
npx playwright install chromium
npx playwright test
```

Expected: 1 passed. The test checks the simulated-data label, freshness badge, three Plotly traces, the `ANOMALY` annotation, one anomaly row for `2026-06-17` and the footer disclaimers.

## 7. Optional: Docker Compose stack

Compose was configuration-checked only. The images were not built and the stack was not started during first-milestone verification.

```bash
cp .env.example .env   # replace the placeholder passwords, admin key and AI token
docker compose config  # validate the rendered configuration
docker compose up --build
```

Then send the same ingestion request to `http://127.0.0.1:8080/ingestion/runs` and open `http://127.0.0.1:8080`.

## 8. Stop the stack

Stop the three host processes with `Ctrl+C` in their terminals. Then remove only the DEV database container:

```bash
docker rm -f marketmind-postgres-dev
```

Do not remove or change containers that belong to other projects.

## 9. Common problems

| Symptom | Cause | Fix |
| --- | --- | --- |
| Admin endpoint returns 503 | `MARKETMIND_ADMIN_KEY` is not set | Start the API with the variable set. |
| Admin endpoint returns 401 | Wrong `X-Admin-Key` header | Use the same value as the API process. |
| Ingestion run shows `analysisStatus: failed` | Python service is down or token is wrong | Check `MARKETMIND_AI_BASEURL` and `MARKETMIND_AI_TOKEN` on both services. |
| `POST /ingestion/runs` returns 400 | Source is not allowlisted | Use `synthetic-wti`. |
| Readiness returns 503 | Database down, migration pending or capability missing | Check `/health/ready` details and the API logs. |
| Contract tests are skipped | `MARKETMIND_TEST_DB_CONNECTION` is unset | Export the variable before `dotnet test`. |
| Dashboard is empty | No ingestion run yet | Run step 5, then refresh. |
| Port 5175 is busy | Another dev server uses the port | Stop it; `strictPort` is enabled. |
