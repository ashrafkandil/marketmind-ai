# Persistence providers

MarketMind AI separates persistence contracts from provider implementations. The only implemented provider in the first milestone is **PostgreSQL**. No portability claim is made until a second real adapter passes the shared contract suite.

## Support matrix

| Provider | Driver / ORM | Status | Migrations assembly | Notes |
| --- | --- | --- | --- | --- |
| PostgreSQL | Npgsql, EF Core 10, raw parameterized Npgsql inside the adapter | **Supported** (first milestone) | `MarketMind.Persistence.PostgreSql.Migrations` | Ordinary tables and composite indexes. TimescaleDB optional after measured workload. |
| SQL Server | Microsoft.EntityFrameworkCore.SqlServer, Microsoft.Data.SqlClient | Planned (second-provider milestone) | Not created | Must pass the shared contract suite and a canonical import that reproduces the anomaly result. |
| MySQL / MariaDB | Evaluated later | Planned | Not created | — |
| Oracle | Evaluated later | Planned | Not created | — |
| In-memory fakes | None | Unit tests only | — | Never used for readiness or integration claims. |

Vector/search storage (`IVectorIndex`) and the research/forecast repositories are contracts only. Their PostgreSQL registrations throw `NotSupportedFeatureException` (HTTP 501 if later exposed) and their capability flags are `false`.

## Provider selection and readiness

- Startup composition lives in `src/api/MarketMind.Api/Composition/PersistenceProviderRegistration.cs`. `Persistence:Provider=PostgreSql` calls `AddPostgreSqlPersistence`; any other value throws at startup.
- The connection string comes from `MARKETMIND_DB_CONNECTION` (overrides configuration) or `Persistence:ConnectionString`. It must not be empty.
- Repositories, `IUnitOfWork` and `IDatabaseCapabilities` are scoped. There is no runtime provider switching mid-transaction.
- `GET /health/ready` calls `IDatabaseCapabilities.ValidateReadinessAsync` with `Persistence:RequiredCapabilities` (default: `Transactions`, `AsOfVintageQueries`, `DecimalExactness`, `UtcInstants`, `ConcurrencyTokens`, `BulkUpsert`, `TimeSeriesAggregation`) and `Persistence:RequireVectorSearch`. It returns `503` when migrations are pending, the `InitialCreate` migration is missing, a required capability is missing, or the database check fails. Provider error messages and connection strings are not exposed.
- `GET /diagnostics` reports provider name, capability version (`1`), schema version (`0001_initial`), capability flags, required capabilities, stale threshold, configuration booleans, allowlisted sources and `simulatedDataOnly`.

### Capability flags (PostgreSQL)

| Capability | Value |
| --- | --- |
| Transactions | true |
| AsOfVintageQueries | true |
| DecimalExactness | true |
| UtcInstants | true |
| ConcurrencyTokens | true |
| BulkUpsert | true |
| TimeSeriesAggregation | true |
| ResearchDocumentStorage | false |
| ForecastRunStorage | false |
| VectorSearch | false |

## Provider rules

- Domain and Application projects reference no provider package, EF Core type, `DbContext`, `IQueryable` or SQL string.
- `MarketMind.Persistence.PostgreSql` owns the EF model, configurations, raw SQL (as-of selection, upserts, time bucketing), capability reporting and the registration extension.
- EF Core migrations are generated only into `MarketMind.Persistence.PostgreSql.Migrations`. The design-time factory in that assembly is used by `dotnet ef`; it never runs in the application.
- Apply migrations explicitly (`dotnet ef database update`) or set `Persistence__AutoMigrate=true` (used by Compose and CI smoke). Migration history table: `__ef_migrations_history`.
- Provider packages and migrations must never be shared with future engines. Never assume EF migrations or SQL dialects are portable.

## Contract tests

`tests/api/MarketMind.Persistence.Contracts` contains the shared xUnit suite. `[ContractFact]` tests run only when `MARKETMIND_TEST_DB_CONNECTION` is set; otherwise they are reported as skipped. `tests/api/MarketMind.Persistence.PostgreSql.Tests` binds the suite to a real PostgreSQL container.

Coverage includes: instruments and concurrency token, snapshot deduplication, observation upserts and duplicate ingestion, vintages and as-of revisions, late arrivals, UTC normalization, decimal precision, null handling, pagination, uniqueness, tenant isolation, rollback and transaction behavior, quarantine rows, ingestion run terminal state, analysis runs and as-of filtering (`from`/`to`/`asOf`).

CI runs a provider matrix job (`.github/workflows/ci.yml`) with `postgresql` and a PostgreSQL 18.1 service container. SQL Server will be added as a second matrix entry when its adapter exists.

## Adding the next provider (SQL Server milestone)

1. Create `MarketMind.Persistence.SqlServer` implementing the same contracts and capability report, plus `MarketMind.Persistence.SqlServer.Migrations` for provider-specific migrations.
2. Register it through a new branch in the provider registration extension selected by `Persistence:Provider=SqlServer`; unknown providers stay fatal.
3. Bind the shared contract suite to SQL Server and make every contract test pass without weakening assertions.
4. Add a SQL Server entry to the CI provider matrix.
5. Compare both providers on identical synthetic data: observation values, as-of selections, rolling analytics inputs and the anomaly result must match.
6. Measure ingest throughput and query latency separately before and after native optimizations. Do not reuse PostgreSQL numbers for SQL Server.

## Moving data between engines

Changing `Persistence:Provider` does **not** migrate data. A future engine migration must be an explicit, versioned workflow and is not implemented yet. The required steps are:

1. Export canonical records from the source adapter with a schema/record version, preserved IDs (instruments, snapshots, vintages, observation keys, analysis runs), UTC timestamps, exact decimal values, tenant IDs and row checksums.
2. Import into the target adapter with idempotent upserts, referential-integrity checks and count/checksum reconciliation.
3. Reproduce read checks and the anomaly result on the target, and compare with the source.
4. Rehearse cutover and rollback (keep the source read-only, switch provider only after reconciliation, be able to switch back).

No migration script exists in the first milestone.

## Schema versions

- Schema version: `0001_initial` (EF migration `20261216230623_InitialCreate`).
- Capability version: `1`.
- The readiness check currently verifies that no migration is pending and that the initial migration is applied; stricter schema-version pinning is expected when more migrations are added.
