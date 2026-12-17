# ADR 0001: Provider-independent persistence with PostgreSQL as the first adapter

- Status: Accepted
- Date: 2026-12-16
- Milestone: First slice (synthetic WTI ingestion and anomaly chart)

## Context

MarketMind AI must keep domain and application logic independent of any database engine. PostgreSQL with Npgsql is the first production-capable adapter. SQL Server (EF Core SQL Server + Microsoft.Data.SqlClient) is the next reference implementation; MySQL/MariaDB and Oracle are evaluated later.

The application needs explicit control over observation identity, vintages, exact decimals, UTC instants, concurrency tokens and as-of queries. EF migrations and SQL dialects are not portable between engines.

## Decision

- Application use cases depend only on use-case-specific interfaces in `MarketMind.Application.Contracts.Persistence`: `IInstrumentRepository`, `IObservationStore`, `IResearchDocumentRepository`, `IForecastRunRepository`, `ITimeSeriesAnalytics`, `IVectorIndex`, `IUnitOfWork`, `IDatabaseCapabilities`, plus supporting stores for snapshots, ingestion runs and analysis runs.
- No `IQueryable`, `DbContext`, raw SQL or provider types cross into Domain or Application. Provider packages live only in `MarketMind.Persistence.PostgreSql`; EF Core migrations live in a separate assembly, `MarketMind.Persistence.PostgreSql.Migrations`.
- EF Core handles ordinary relational persistence; raw parameterized Npgsql is used inside the PostgreSQL adapter for specialized operations such as as-of selection and upserts. SQL stays inside adapters.
- Provider selection happens once at startup through `Persistence:Provider` and the registration extension `AddConfiguredPersistence` / `AddPostgreSqlPersistence`. Unknown providers fail at startup.
- `IDatabaseCapabilities` reports provider name, capability version, schema version and capability flags. `/health/ready` validates pending migrations, applied schema and required capabilities; readiness fails closed. `/diagnostics` reports provider, versions, capabilities and configuration booleans without secrets.
- Optional capabilities that are not implemented fail closed. Research documents, forecast runs and vector search are registered as unsupported ports that throw `NotSupportedFeatureException`, and their capability flags are `false`.
- Migrations are generated with `dotnet ef` via the migrations project's design-time factory and applied explicitly (`dotnet ef database update`) or with `Persistence:AutoMigrate=true`.

## Consequences

- Domain and Application projects have no reference to EF Core, Npgsql or any SQL dialect.
- A shared contract-test suite (`tests/api/MarketMind.Persistence.Contracts`) runs against a real PostgreSQL container and must also pass for every future adapter. In-memory fakes exist only for unit tests.
- SQL Server is **not** supported yet and no portability claim is made. Adding an engine requires an adapter, its own migrations, passing the contract suite, and an explicit export/import migration workflow. See `docs/persistence-providers.md`.
- PostgreSQL starts with ordinary tables and composite indexes. TimescaleDB hypertables or other native optimizations are added only after measured workload justifies them.
