# ADR 0002: Canonical observation identity, vintages and as-of selection

- Status: Accepted
- Date: 2026-12-16
- Milestone: First slice (synthetic WTI ingestion and anomaly chart)

## Context

Analysis must be reproducible and must never use information that was not available at the analysis cutoff. Observations can be revised, so the same observation date can exist in several vintages. Values must keep exact decimal precision, timestamps must be UTC, and all rows must be tenant-scoped.

## Decision

### Identity and storage

- UUID primary keys. Deterministic IDs use a SHA-256 name-based UUID layout for instruments, snapshot IDs and vintage IDs so repeated ingestion of identical content is idempotent.
- Observation primary key: `(tenant_id, instrument_id, observed_at, vintage_id)`. One row per instrument, observation time and vintage.
- `observed_at` is the UTC instant of the observation; `available_at` is the UTC instant when that value became available through a snapshot. `available_at` is never derived from `observed_at`.
- Values use `numeric(18,6)` and travel through JSON as exact decimal strings. API, analytics and stored analysis results keep decimal precision.
- Timestamps use `timestamptz` and UTC normalization (`UtcInstant`).
- `instruments.row_version` is a `bigint` optimistic concurrency token.
- Lookup text columns use collation `"C"` for deterministic comparisons.
- `jsonb` stores analysis run parameters and results.
- Every table carries `tenant_id` (default `"public"` through `FixedTenantContext`). Observation and analysis adapters reject cross-tenant references.

### Provenance

- Each ingestion fetches a raw snapshot from an allowlisted adapter. Content is checksummed with SHA-256 and stored content-addressed under `data/raw-snapshots/sha256/<prefix>/<sha256>.bin` (or the configured raw snapshot directory).
- The snapshot row records source name, source URL, retrieval time, checksum, content type, byte size, storage path, license note and simulated flag.
- Identical content reuses the existing snapshot and its `retrieved_at`; a new snapshot creates a new vintage. Re-running the same snapshot is idempotent: observations are counted as unchanged and no duplicates are written.
- Invalid rows are quarantined with row number, raw row text (capped), reason and timestamp; unit, currency, frequency or timezone mismatches fail the whole snapshot. Observation dates later than the snapshot availability time are quarantined.

### As-of selection

- `IObservationStore.GetAsOfAsync(instrumentId, from, to, asOf)` returns, for each `observed_at` with `available_at <= asOf`, the row with the greatest `available_at`, breaking ties by `vintage_id` descending (`DISTINCT ON (observed_at) ... ORDER BY observed_at, available_at DESC, vintage_id DESC`, executed inside the PostgreSQL adapter).
- Rows with `available_at > asOf` are never returned, including for `from`/`to` range queries.
- Freshness metadata in `GET /series/{id}/observations` reports the latest observed time, latest available time, age in hours, stale flag (default 72 hours), simulated flag and data label.

### Analysis requests

- The .NET API sends Python only the as-of observation batch typed as JSON (UTC timestamp and decimal value). Python never connects to a database and never receives SQL or provider details.
- Python buckets sessions by UTC calendar date, rejects duplicate dates or non-positive/non-finite values, and applies the documented causal rules in `src/ai/app/analytics/rolling.py`.

## Consequences

- Revision support is present in the schema and as-of query path; the first slice's synthetic source produces one vintage per snapshot and has no revised-value fixture yet.
- Exchange holidays are not modeled. Missing weekdays are reported explicitly and never forward-filled.
- Optimistic concurrency on instruments is mapped and tested at the repository level; API write paths other than ingestion are not exposed in this slice.
