# MarketMind AI — Progress

Last updated: 2026-12-17
Branch: `initial-load` (work is not committed)

## Current status

Milestone 1 is complete and verified on this machine.

The repository loads a checked-in synthetic daily WTI-like series through a .NET ingestion adapter, stores provenance and vintages in PostgreSQL, computes causal rolling statistics and one anomaly flag in Python, and shows the result in a React/Plotly dashboard.

This slice uses **simulated data only**. It has no live feeds, no paid services, no LLM calls, no forecasts and no research features.

## Completed by layer

### 1. Sample data (`samples/`)
- [x] `synthetic-wti-daily.csv`: 509 weekday rows, `2025-01-02` to `2026-12-15`.
- [x] Deterministic generator `generate_synthetic_wti.py` (seed `20260617`, base 74.0, daily vol 0.0075).
- [x] One injected +17% persistent level shift on `2026-06-17`.
- [x] Metadata with license note (CC0-1.0) and `samples/README.md`.

### 2. .NET API (`src/api/`)
- [x] Solution `MarketMind.slnx` with Domain, Application, Infrastructure, Persistence.PostgreSql, Persistence.PostgreSql.Migrations and Api host.
- [x] Allowlisted `synthetic-wti` source adapter; raw snapshot stored by SHA-256 under `data/raw-snapshots/sha256/...`.
- [x] Ingestion run lifecycle: `queued` -> `Running` -> `Succeeded` or `Failed`.
- [x] Analysis runs inside the same run. A run ends as `Succeeded` only after the analysis step ends; `analysisStatus` is `succeeded` or `failed`.
- [x] Provider contracts from day one: `IInstrumentRepository`, `IObservationStore`, `IResearchDocumentRepository`, `IForecastRunRepository`, `ITimeSeriesAnalytics`, `IVectorIndex`, `IUnitOfWork`, `IDatabaseCapabilities`, plus a provider registration extension.
- [x] Research, forecast and vector contracts fail closed (`NotSupportedFeatureException`).
- [x] Endpoints: `/health/live`, `/health/ready`, `/diagnostics`, `/instruments`, `/series/{id}/observations`, `/series/{id}/analytics`, `/anomalies`, `POST /ingestion/runs`, `GET /ingestion/runs/{id}`.
- [x] Admin auth with `X-Admin-Key` (SHA-256 + constant-time compare). Unset key -> `503`, wrong key -> `401`.
- [x] Private API -> Python call with `X-Internal-Token`. Unset token -> `503`, wrong token -> `401`.

### 3. PostgreSQL persistence (`src/api/MarketMind.Persistence.PostgreSql*`)
- [x] EF Core + Npgsql repositories, capabilities and registrations.
- [x] Separate migrations assembly with `InitialCreate` migration (`20261216230623_InitialCreate`, schema `0001_initial`).
- [x] Tables: instruments, snapshots, vintages, observations, ingestion runs, analysis runs, anomalies.
- [x] Composite observation key `(tenant_id, instrument_id, observed_at, vintage_id)`; UTC `timestamptz`; `numeric(18,6)`; `jsonb`; `tenant_id` on every table.
- [x] As-of query: only `available_at <= asOf`; latest `available_at` wins, then highest `vintage_id`.
- [x] `row_version` concurrency token on instruments.
- [x] Invalid rows are quarantined; re-ingesting identical content is idempotent.

### 4. Python analytics (`src/ai/`)
- [x] Private FastAPI service: `/health/live`, `/health/ready`, `/internal/v1/analytics/rolling`.
- [x] Daily log returns; 20-session rolling price mean and population std (includes current session).
- [x] Anomaly rule `robust-zscore-mad-returns-v1` (model `rolling-mad-v1.0.0`): modified z-score on returns with a strictly past 60-session baseline.
- [x] Handles zero MAD (mean absolute deviation fallback), zero variation (`zero-variation`), short history (`insufficient-history`) and missing weekdays.
- [x] Threshold 3.5; no forward fill.
- [x] No database access in Python.

### 5. Web dashboard (`web/`)
- [x] React 19 + Vite + strict TypeScript, TanStack Query and Table, Zod validation of API responses.
- [x] Plotly chart with price line, rolling mean and anomaly markers with an `ANOMALY` label.
- [x] Simulated-data badge, freshness information, summary cards, anomalies table, disclaimers in the footer.
- [x] Vite dev/preview proxy from `/instruments`, `/series`, `/anomalies`, `/health`, `/diagnostics`, `/ingestion` to the API.

### 6. Tests
- [x] Python pytest: rolling algorithm, schemas, private API auth and behavior.
- [x] .NET unit tests (`MarketMind.Tests`).
- [x] Shared provider contract suite (`MarketMind.Persistence.Contracts`) bound to PostgreSQL (`MarketMind.Persistence.PostgreSql.Tests`).
- [x] Playwright smoke test (`web/e2e/smoke.spec.ts`).

### 7. Delivery and documentation
- [x] `compose.yaml`, `.env.example`, `.dockerignore`, Dockerfiles for API, AI and web, `web/nginx.conf`.
- [x] GitHub Actions workflow `.github/workflows/ci.yml`: jobs `python`, `api` (provider matrix with `postgresql`), `web`, `smoke`.
- [x] `README.md`, `CLAUDE.md`, `infra/README.md`, `evaluations/README.md`, `docs/adr/0001..0004`, `docs/threat-model.md`, `docs/persistence-providers.md`.

## Checks already run (actual results)

| Check | Result |
| --- | --- |
| `cd src/ai && python -m pytest` | 14 passed, 2 warnings (third-party deprecations) |
| `dotnet build src/api/MarketMind.slnx -c Debug` | Succeeded, 0 warnings (warnings are errors) |
| `dotnet test` unit tests | 18 passed |
| `dotnet test` PostgreSQL contract tests | 17 passed |
| `cd web && npm run build` | Exit 0 (Vite chunk-size warning from Plotly) |
| `cd web && npx playwright test` | 1 passed |
| Live API: `POST /ingestion/runs` without key | 401 |
| Live API: forbidden source | 400 |
| Live API: `POST /ingestion/runs` with key | 202, then `Succeeded` |
| First run | `insertedCount` 509, `quarantinedCount` 0, `analysisStatus` succeeded |
| Second run (same content) | `unchangedCount` 509 |
| `GET /anomalies` | Exactly 1 anomaly: `2026-06-17`, score 23.96, threshold 3.5 |
| `GET /series/{id}/observations` | 509 rows, decimal strings, `isSimulated: true` |
| `GET /series/{id}/analytics` | 509 points, 1 anomaly, no missing sessions |
| `GET /diagnostics` | 7 unique required capabilities, `simulatedDataOnly: true` |
| `Persistence__RequireVectorSearch=true` | Readiness fails closed (503) |
| `docker compose config -q` with secrets | Valid |
| `docker compose config -q` without secrets | Fails as expected |
| EF `migrations list` | `20261216230623_InitialCreate` found |

## Not verified yet

- Docker image builds for API, AI and web.
- `docker compose up` with the full stack.
- Any GitHub Actions run.
- No benchmark, precision, recall or latency numbers exist yet.

## Known limitations

- One synthetic series, one frequency (`daily`), one source adapter, one anomaly method.
- Jobs are queued in memory. Interrupted or queued runs are not recovered after an API restart.
- No run-history UI and no retry endpoint.
- Raw snapshots are files on the local disk (or a Compose volume), not object storage.
- Only PostgreSQL is implemented. No TimescaleDB, no SQL Server adapter.
- Read endpoints are open because they serve simulated data only. No user login, rate limit or TLS.
- The web bundle has one large Plotly chunk (Vite warning).
- `POST /research`, `POST /forecast-runs` and `GET /forecast-runs/{id}` are not implemented.

## Next milestone (proposed, not started)

Second-provider milestone: implement the SQL Server adapter with its own migrations, pass the shared contract suite and CI provider matrix, and build the canonical export/import workflow with checksums, row counts and a cutover rehearsal. Later: live public adapters, research/LLM summaries, forecasts and offline evaluations.

Do not start these without review.
