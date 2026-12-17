# MarketMind AI

**Evidence-based commodity market intelligence powered by statistical analysis and AI.**

MarketMind AI is an AI engineering portfolio project that turns public commodity data and research into reproducible, evidence-based insights. It keeps computed facts separate from AI-generated explanations.

> **Status: first milestone implemented.** The repository currently loads a checked-in **synthetic daily WTI-like series** through a .NET ingestion adapter, persists provenance and vintages in PostgreSQL, computes causal rolling statistics and one anomaly flag in Python, and renders a React/Plotly dashboard. There are no live feeds, paid services, LLM calls, forecasts or research features yet. PostgreSQL is the only implemented database provider.

## What the first milestone does

- **Ingestion (.NET):** reads `samples/synthetic-wti-daily.csv` through the allowlisted `synthetic-wti` adapter, stores the raw snapshot content-addressed by SHA-256, records source URL, retrieval time, checksum and license note, normalizes rows and quarantines invalid ones.
- **Persistence (PostgreSQL):** stores instruments, snapshots, vintages, observations, ingestion runs, analysis runs and anomalies through provider-independent contracts. Provenance and `available_at` are preserved; as-of queries never return future-available data.
- **Analytics (Python FastAPI, private):** computes daily log returns, 20-session rolling price mean/std and a robust modified z-score anomaly flag on returns using a strictly past 60-session baseline. Handles zero MAD, insufficient history and missing weekdays explicitly.
- **Dashboard (React + Plotly):** shows simulated-data and freshness labels, summary statistics, the price chart with rolling mean and flagged anomaly, and an anomalies table.
- **Provider contracts from day one:** `IInstrumentRepository`, `IObservationStore`, `IResearchDocumentRepository`, `IForecastRunRepository`, `ITimeSeriesAnalytics`, `IVectorIndex`, `IUnitOfWork`, `IDatabaseCapabilities` and a provider registration extension. Research, forecast and vector ports fail closed.

On the checked-in sample, the method flags exactly one anomaly: **2026-06-17** (injected persistent +17% level shift), modified z-score **23.96** against threshold **3.5**, model `rolling-mad-v1.0.0`.

## Architecture

```mermaid
flowchart LR
    UI["React + TypeScript dashboard<br/>Plotly chart, TanStack Query, Zod"] -->|HTTP GET + X-Admin-Key for ingestion| API["ASP.NET Core API<br/>use cases, auth, transactions"]
    API -->|typed JSON + X-Internal-Token| AI["Python FastAPI analytics<br/>rolling stats + anomaly flag (private)"]
    API --> PG[("PostgreSQL 18<br/>provider adapter")]
    API --> RAW[("Raw snapshot storage<br/>data/raw-snapshots/sha256")]
    SAMPLE["samples/synthetic-wti-daily.csv<br/>simulated, CC0-1.0"] --> API
```

- The .NET API owns ingestion, persistence, authorization and database execution. Python receives typed batches and never connects to a database. TypeScript never connects to a database.
- Persistence contracts live in `MarketMind.Application`; the PostgreSQL adapter and its separate migrations assembly are the only projects that reference EF Core/Npgsql. See [docs/persistence-providers.md](docs/persistence-providers.md) and [docs/adr](docs/adr).

## Repository layout

| Path | Contents |
| --- | --- |
| `src/api/` | .NET 10 solution (`MarketMind.slnx`): Domain, Application, Infrastructure, Persistence.PostgreSql, Persistence.PostgreSql.Migrations, Api host. |
| `src/ai/` | Private FastAPI analytics service (`app/analytics/rolling.py`) and pytest suite. |
| `web/` | React 19 + Vite + TypeScript dashboard, Plotly chart, TanStack Query/Table, Zod, Playwright smoke test. |
| `tests/api/` | xUnit unit tests, shared provider contract suite, PostgreSQL contract test binding. |
| `samples/` | Deterministic synthetic WTI-like CSV, metadata and generator. |
| `evaluations/` | Evaluation design; no evaluation code yet. |
| `infra/` | Local infrastructure notes; Compose and Dockerfiles live at the root and next to services. |
| `docs/` | Architecture decision records, threat model, persistence provider documentation. |
| `.github/workflows/ci.yml` | CI: Python tests, .NET unit + provider contract matrix, web build, full-stack browser smoke. |

## Quick start (host processes)

Prerequisites: .NET SDK 10, Python 3.12, Node.js 24, Docker (for PostgreSQL), and Playwright Chromium for the browser smoke test. Commands below are for Git Bash on Windows or a POSIX shell; use your own paths for `MARKETMIND_WORKSPACE_ROOT` if needed.

### 1. Start PostgreSQL

Start a disposable loopback container (do not reuse names of containers from other projects):

```bash
docker run -d --name marketmind-postgres-dev \
  -e POSTGRES_DB=marketmind \
  -e POSTGRES_USER=marketmind \
  -e POSTGRES_PASSWORD=marketmind_dev_password \
  -p 127.0.0.1:55433:5432 \
  postgres:18.1-alpine
```

Run the contract tests and/or let the API apply migrations at startup:

```bash
dotnet tool restore
dotnet ef database update \
  --project src/api/MarketMind.Persistence.PostgreSql.Migrations \
  --startup-project src/api/MarketMind.Persistence.PostgreSql.Migrations
```

(Or set `Persistence__AutoMigrate=true` when starting the API, as shown below.)

### 2. Start the Python analytics service

```bash
cd src/ai
python -m pip install -r requirements.txt
MARKETMIND_AI_TOKEN=local_ai_token python -m uvicorn app.main:app --host 127.0.0.1 --port 8091
```

`GET http://127.0.0.1:8091/health/live` returns `{"status":"ok",...}`. Internal API docs are disabled.

### 3. Build and start the .NET API

From the repository root (`.NET SDK 10.0.302` was used for verification):

```bash
dotnet build src/api/MarketMind.slnx -c Debug

MARKETMIND_DB_CONNECTION='Host=127.0.0.1;Port=55433;Database=marketmind;Username=marketmind;Password=marketmind_dev_password' \
MARKETMIND_ADMIN_KEY=local_admin_key \
MARKETMIND_AI_TOKEN=local_ai_token \
MARKETMIND_AI_BASEURL=http://127.0.0.1:8091 \
Persistence__AutoMigrate=true \
ASPNETCORE_URLS=http://127.0.0.1:5081 \
dotnet run --project src/api/MarketMind.Api -c Debug --no-build
```

`GET http://127.0.0.1:5081/health/ready` returns readiness with provider, capability and schema version. `GET /diagnostics` shows provider and capability state without secrets.

### 4. Run the ingestion job (admin only)

```bash
curl -X POST http://127.0.0.1:5081/ingestion/runs \
  -H 'Content-Type: application/json' \
  -H 'X-Admin-Key: local_admin_key' \
  -d '{"source":"synthetic-wti","seriesIds":["SYN-WTI-DAILY"]}'
# -> 202 {"jobId":"...","status":"queued","statusUrl":"/ingestion/runs/..."}

curl -H 'X-Admin-Key: local_admin_key' http://127.0.0.1:5081/ingestion/runs/<jobId>
```

A run is `queued` → `Running` → terminal (`Succeeded` or `Failed`). The run becomes `Succeeded` only after the analysis step ends; `analysisStatus` is `succeeded` or `failed`. For the checked-in sample, the first run inserts 509 observations, quarantines 0 rows and flags 1 anomaly. Re-running identical content is idempotent (`unchangedCount: 509`, same snapshot and instrument, new immutable analysis run).

### 5. Start the dashboard and run the browser smoke test

```bash
cd web
npm ci
npm run dev          # http://127.0.0.1:5175 (Vite dev server with API proxy)
# or: npm run build && npm run preview   # serves the production build on 5175
```

Run the Playwright smoke test against a server on port 5175:

```bash
cd web
npx playwright install chromium
npx playwright test
```

The smoke test asserts the simulated-data label, freshness badge, three Plotly traces (price, rolling mean, anomaly markers), the `ANOMALY` annotation, exactly one anomaly row for `2026-06-17` and the disclaimers in the footer.

## Docker Compose

`compose.yaml` defines PostgreSQL 18.1, the private Python service, the .NET API and an nginx-served web dashboard. Only the web entry point is published on loopback (`127.0.0.1:8080` by default); the API, Python service and database remain on the internal Compose network. The nginx container proxies the API paths to `api:8080`.

```bash
cp .env.example .env   # replace placeholder passwords, admin key and AI token
docker compose config  # validate rendered configuration
docker compose up --build
```

Then run the same ingestion request against `http://127.0.0.1:8080/ingestion/runs` and open `http://127.0.0.1:8080`.

Compose and the Dockerfiles were validated with `docker compose config` only; the container stack was not started during first-milestone verification. See `infra/README.md` for details.

## Configuration

| Setting | Environment override | Default | Notes |
| --- | --- | --- | --- |
| `Persistence:Provider` | `Persistence__Provider` | `PostgreSql` | Any other value fails at startup. |
| `Persistence:ConnectionString` | `MARKETMIND_DB_CONNECTION` | empty | Required; never logged or returned. |
| `Persistence:AutoMigrate` | `Persistence__AutoMigrate` | `false` | Apply EF migrations at startup (used by Compose/CI smoke). |
| `Persistence:RequiredCapabilities` | `Persistence__RequiredCapabilities__N` | 7 core capabilities | Validated by `/health/ready`. |
| `Persistence:RequireVectorSearch` | `Persistence__RequireVectorSearch` | `false` | If `true`, readiness fails closed because vector search is not implemented. |
| `Persistence:StaleAfterHours` | — | `72` | Freshness threshold in observations responses. |
| `Ai:BaseUrl` | `MARKETMIND_AI_BASEURL` | `http://127.0.0.1:8091` | Private Python service base URL. |
| `Ai:RollingWindow` / `BaselineWindow` / `Threshold` / `MinBaselineObservations` | — | `20` / `60` / `3.5` / `30` | Sent to Python with each analysis request. |
| — | `MARKETMIND_ADMIN_KEY` | empty | Required for admin endpoints; unset → 503. |
| — | `MARKETMIND_AI_TOKEN` | empty | Required by API→Python calls and Python internal endpoint; unset → 503. |
| — | `MARKETMIND_WORKSPACE_ROOT` | discovered repo root | Root containing `samples/` and `data/`. |
| `Ingestion:MaxSnapshotBytes` | — | `5000000` | Snapshot size cap. |
| `Cors:AllowedOrigins` | — | `http://127.0.0.1:5175`, `http://localhost:5175` | Allowed browser origins for direct API access. |

`.env.example` lists the variables for host runs and Compose. Never commit real secrets.

## API

| Method | Path | Notes |
| --- | --- | --- |
| `GET` | `/health/live` | Liveness. |
| `GET` | `/health/ready` | Provider, capability version, schema version, missing capabilities, details. Returns `503` when not ready. |
| `GET` | `/diagnostics` | Provider, capability flags, required capabilities, stale threshold, config booleans, allowlisted sources, `simulatedDataOnly`. |
| `GET` | `/instruments` | Ingested instruments with unit, currency, frequency, timezone, simulated flag and data label. |
| `GET` | `/series/{id}/observations?from=&to=&asOf=&frequency=daily` | As-of observations, units and freshness (`latestObservedAt`, `latestAvailableAt`, `ageHours`, `isStale`, `isSimulated`, `dataLabel`). Only `daily` is supported; other frequencies return `400`. Values are exact decimal strings. |
| `GET` | `/series/{id}/analytics?method=robust-zscore-mad-returns-v1` | Latest stored analysis run: rolling points, missing sessions, anomalies. |
| `GET` | `/anomalies?instrument=&from=&to=&method=` | Stored anomalies with date, score, threshold, method, model version and explanation. |
| `POST` | `/ingestion/runs` | Admin (`X-Admin-Key`). Body `{"source":"synthetic-wti","seriesIds":["SYN-WTI-DAILY"]}`. Returns `202` with `jobId` and `statusUrl`. Source names are allowlisted; other values return `400`. |
| `GET` | `/ingestion/runs/{id}` | Admin (`X-Admin-Key`). Status, timestamps, counts, snapshot/instrument IDs, `analysisStatus`, `analysisRunId`, `errorMessage`. |

Not implemented in this slice: `POST /research`, `POST /forecast-runs`, `GET /forecast-runs/{id}`. The corresponding domain contracts exist; the registered scaffolded repositories throw `NotSupportedFeatureException`.

## Data, method and labels

- **Sample:** 509 weekday rows, `2025-01-02` to `2026-12-15`, seed `20260617`, base 74.0 USD per barrel, daily volatility 0.0075, one injected +17% persistent level shift on `2026-06-17`. Details in [samples/README.md](samples/README.md).
- **Causal statistics:** daily log return from the previous available observation; 20-session rolling price mean and population std including the current session; anomaly baseline uses the previous 60 returns strictly before the current session.
- **Anomaly rule (`robust-zscore-mad-returns-v1`, model `rolling-mad-v1.0.0`):** modified z-score `0.6745 * (r - median) / scale`; scale is MAD when positive, otherwise mean absolute deviation from the median, otherwise `zero-variation` with no score; fewer than 30 prior returns gives `insufficient-history`. Flag when `|score| > 3.5`.
- **Missing dates:** expected weekdays (Monday–Friday UTC) without an observation are listed in `missingSessions` and counted in baseline windows; nothing is forward-filled. Exchange holidays are not modeled.
- **As-of selection:** only rows with `available_at <= asOf`; latest `available_at` wins, then highest `vintage_id`. Observation key is `(tenant_id, instrument_id, observed_at, vintage_id)`.
- **Labels:** every instrument, snapshot, analysis run, API freshness payload and dashboard view labels this series as simulated. Nothing here is financial advice.

## Tests and checks

```bash
# Python: 14 tests (rolling algorithm, schema validation, private API auth and behavior)
cd src/ai && python -m pytest

# .NET: build with warnings as errors, 18 unit tests, 17 PostgreSQL contract tests
dotnet build src/api/MarketMind.slnx -c Debug
MARKETMIND_TEST_DB_CONNECTION='Host=127.0.0.1;Port=55433;Database=marketmind;Username=marketmind;Password=marketmind_dev_password;Include Error Detail=false' \
  dotnet test src/api/MarketMind.slnx --no-build -c Debug

# Web: strict TypeScript + Vite build, then Playwright smoke (server on port 5175 required)
cd web && npm run build && npx playwright test
```

Contract tests skip when `MARKETMIND_TEST_DB_CONNECTION` is unset. CI (`.github/workflows/ci.yml`) runs the Python tests, the .NET build and contract tests against a PostgreSQL 18.1 service container (provider matrix), the web build, and a full-stack browser smoke job with synthetic ingestion.

## Limitations (first milestone)

- Synthetic data only: one series, one frequency (`daily`), one source adapter, one anomaly method. No exchange calendar or holidays.
- No live or scheduled ingestion; `POST /ingestion/runs` is the only trigger. Jobs are queued in memory and processed sequentially; queued or interrupted runs are not recovered after an API restart.
- Ingestion run status is stored in the database, but there is no run-history UI or retry endpoint.
- Research, LLM summaries, forecasting, evaluation scripts, pgvector and raw snapshot object storage are not implemented. Raw snapshots are files on the local filesystem.
- Only PostgreSQL is implemented. No TimescaleDB, no SQL Server adapter, and no cross-engine migration tooling; no portability claim.
- Revision support exists in the schema and as-of query path, but the synthetic source produces new snapshots only when content changes; there is no UI for revisions.
- Read endpoints are unauthenticated and serve simulated data only. There is no user authentication, rate limiting or TLS termination; secrets are single static keys/tokens.
- The web bundle exceeds Vite's 500 kB chunk-size warning because Plotly is bundled as one chunk.
- No benchmark, precision/recall or latency claims are made. TimescaleDB and native provider optimizations wait for measured workload.
- The Compose stack and Docker images were configuration-checked but not started during verification.

## Next milestone (proposal, not started)

Second-provider milestone: implement the SQL Server adapter with its own migrations, pass the shared contract suite and provider matrix CI, and build the canonical export/import workflow with checksums, counts and cutover rehearsal, reproducing the anomaly and forecast inputs on SQL Server. Live public data adapters, research/LLM summaries, forecasts and offline evaluations follow after review. See [docs/persistence-providers.md](docs/persistence-providers.md) and [evaluations/README.md](evaluations/README.md).

## License and data notes

- Synthetic sample data in `samples/` is released under CC0-1.0 and is generated by `samples/generate_synthetic_wti.py`. It contains no real market observations. Source licensing notes are stored on each snapshot and kept with the sample metadata.
- No third-party market data, no paid feeds and no employer data are used.
- This project is a research and engineering demonstration, not a trading platform or investment recommendation service.
