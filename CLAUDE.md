# CLAUDE.md

Guidance for coding agents and contributors working in this repository.

## Current scope

The **first milestone is complete**: load the checked-in synthetic daily WTI-like series through a .NET ingestion adapter, persist provenance and vintages in PostgreSQL, compute causal rolling statistics and one anomaly flag in Python, and render a React/Plotly dashboard with that anomaly.

Do **not** start the next milestones without review:

- Live or scheduled EIA/FRED feeds, paid data, or arbitrary URL fetching.
- LLM summaries, research retrieval, embeddings, pgvector or vector search.
- Forecast models, forecast-run endpoints or evaluation scripts.
- SQL Server, MySQL/MariaDB, Oracle or TimescaleDB adapters.

The research, forecast and vector persistence ports exist as fail-closed contracts only. Keep them that way in this slice.

## Architecture rules

- **C# (.NET 10)** owns persistence, transactions, authorization and database execution. **Python (FastAPI)** owns analytics and receives typed JSON over a private endpoint with `X-Internal-Token`. It never connects to a database. **TypeScript** never connects to a database; it calls the .NET API only.
- Dependencies point inward: `Domain` has no provider or infrastructure references; `Application` defines use-case contracts and DTOs; `Infrastructure` holds source adapters, raw snapshot storage and the Python client; `MarketMind.Persistence.PostgreSql` holds EF Core + Npgsql repositories, SQL, capabilities and registrations; `MarketMind.Persistence.PostgreSql.Migrations` holds EF migrations only.
- Never expose `IQueryable`, `DbContext`, SQL strings or Npgsql types to Domain or Application. No generic CRUD repository. Use the existing use-case-specific ports: `IInstrumentRepository`, `IObservationStore`, `IResearchDocumentRepository`, `IForecastRunRepository`, `ITimeSeriesAnalytics`, `IVectorIndex`, `IUnitOfWork`, `IDatabaseCapabilities`.
- Keep raw SQL inside PostgreSQL adapters. Keep provider packages and migrations separate.
- Startup selects the provider via `Persistence:Provider`; unknown providers must fail closed. Readiness must fail closed on pending migrations or missing required capabilities.
- No portability claim until a second real adapter passes the shared contract suite. Configuration switching does not migrate data.
- In-memory fakes are for unit tests only.

## Data and analytics invariants

- Observation identity: `(tenant_id, instrument_id, observed_at, vintage_id)`. Keep `observed_at` separate from `available_at`; never derive availability from observation time. As-of reads return only rows with `available_at <= asOf`, choosing the latest `available_at` then highest `vintage_id` per observation date.
- Exact decimals (`numeric(18,6)`, serialized as JSON strings), UTC timestamps, tenant scoping on every query, deterministic IDs for idempotent ingestion.
- Causal analytics only: the anomaly baseline uses returns strictly before the current session. Missing weekdays are reported explicitly; never forward-fill. Zero MAD falls back to mean absolute deviation; zero variation produces no score.
- All sample data is simulated. Keep the `SIMULATED DATA` label on instruments, snapshots, analysis runs, API freshness and dashboard UI.
- Secrets stay server-side. Admin endpoints and the Python internal endpoint fail closed (503) when their secret is unset.

## Commands

```bash
# Python tests (from src/ai)
cd src/ai && python -m pytest

# Run Python analytics service
cd src/ai && MARKETMIND_AI_TOKEN=local_ai_token python -m uvicorn app.main:app --host 127.0.0.1 --port 8091

# .NET build
dotnet build src/api/MarketMind.slnx -c Debug

# .NET tests (contract tests need a real PostgreSQL database)
MARKETMIND_TEST_DB_CONNECTION='Host=127.0.0.1;Port=55433;Database=marketmind;Username=marketmind;Password=marketmind_dev_password;Include Error Detail=false' \
  dotnet test src/api/MarketMind.slnx --no-build -c Debug

# Run API (from repository root)
MARKETMIND_DB_CONNECTION='Host=127.0.0.1;Port=55433;Database=marketmind;Username=marketmind;Password=marketmind_dev_password' \
MARKETMIND_ADMIN_KEY=local_admin_key MARKETMIND_AI_TOKEN=local_ai_token \
MARKETMIND_AI_BASEURL=http://127.0.0.1:8091 Persistence__AutoMigrate=true \
ASPNETCORE_URLS=http://127.0.0.1:5081 \
  dotnet run --project src/api/MarketMind.Api -c Debug --no-build

# Web build, preview and browser smoke
cd web && npm ci && npm run build && npm run preview
cd web && npx playwright test
```

Contract tests skip when `MARKETMIND_TEST_DB_CONNECTION` is unset. Do not count skipped tests as passed. Details are in `README.md` and `infra/README.md`.

## Conventions

- .NET: `TreatWarningsAsErrors=true`, nullable enabled, async I/O with `CancellationToken`, typed DTOs, DI. Errors map through `ErrorHandlingMiddleware` to problem details.
- Python: Pydantic schemas at the service boundary, NumPy/Polars for computation, pytest tests. Keep the algorithm in `app/analytics/rolling.py`.
- Web: strict TypeScript, Zod validation of every API response, TanStack Query for data loading, Plotly for charts. Plotly adds `js-plotly-plot` to the chart container itself; anomaly labels are layout annotations.
- Tests: unit tests in `tests/api/MarketMind.Tests` and `src/ai/tests`; provider contract tests in `tests/api/MarketMind.Persistence.Contracts` bound to PostgreSQL in `tests/api/MarketMind.Persistence.PostgreSql.Tests`; browser smoke in `web/e2e/smoke.spec.ts`.
- Never commit `.env`, credentials or `data/`.

## Safety

- Do not push, deploy, spend money or make destructive changes without explicit approval.
- Do not touch Docker containers that belong to other projects. Use a dedicated name for disposable dev PostgreSQL containers.
- Never invent benchmark, precision, recall or latency results. Report only observed outputs.
