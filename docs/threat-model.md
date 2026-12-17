# Threat model (first milestone)

Scope: synthetic WTI-like daily series ingestion, private Python analytics, PostgreSQL persistence and React dashboard. No live feeds, LLM, research or forecast endpoints exist yet.

## Assets

- Integrity of stored observations, vintages, snapshots and analysis runs.
- Availability and correct labeling of the dashboard and API.
- Secrets: `MARKETMIND_ADMIN_KEY`, `MARKETMIND_AI_TOKEN`, database password.
- Local filesystem under the workspace (`samples/`, `data/raw-snapshots/`).

## Trust boundaries

1. **Browser (untrusted input)** → React app → HTTP → .NET API on loopback (or nginx proxy in Compose).
2. **.NET API** → HTTP with `X-Internal-Token` → private Python analytics service.
3. **.NET API** → PostgreSQL via Npgsql (loopback dev / internal Compose network).
4. **.NET API** → workspace filesystem: reads configured synthetic CSV, writes content-addressed raw snapshots.
5. **Operator shell** → `.env` and environment variables; root `.env` and `data/` are gitignored.

## Threats and controls

| Threat | Control in this slice |
| --- | --- |
| Arbitrary URL fetch or SSRF during ingestion | Source name is validated against a server-side allowlist (`synthetic-wti`). The adapter only reads a configured file relative to the workspace root. No request-controlled URL is accepted. |
| Oversized or malicious source file | `Ingestion:MaxSnapshotBytes` cap (5,000,000 bytes) checked before and after read. Strict UTF-8 decoding, fixed two-column header, strict date/decimal parsing; invalid rows are quarantined with capped raw text (1,000 chars). Unit/currency/frequency/timezone mismatch fails the snapshot. |
| Observation dated in the future | Normalizer quarantines rows whose observation date is later than snapshot availability time. |
| Unauthorized ingestion trigger or job inspection | `POST /ingestion/runs` and `GET /ingestion/runs/{id}` require `X-Admin-Key`; SHA-256 digest plus fixed-time comparison. Unset key → 503; wrong key → 401. |
| Unauthorized call to Python analytics | Internal endpoint requires `X-Internal-Token` with `hmac.compare_digest`; unset token → 503; wrong token → 401. Docs/OpenAPI disabled. Compose does not publish the Python port. |
| Malformed or inconsistent analytics output | Pydantic validates requests in Python; .NET validates response method, model version, counts and anomaly date range before persisting. Python validates positive finite values, duplicate dates and parameter bounds. |
| SQL injection or dialect leakage | All SQL is parameterized inside the PostgreSQL adapter. No SQL, `DbContext` or `IQueryable` is exposed to Application or Domain. |
| Cross-tenant data access | `tenant_id` on every table; repositories filter by the tenant context (`FixedTenantContext("public")` in this slice); observation and analysis adapters verify referenced entities belong to the same tenant. Contract tests cover tenant isolation. |
| Secret leakage via logs, diagnostics or Git | Connection strings and secrets are never returned by `/diagnostics` or `/health/ready`. Error middleware returns generic problem details for unexpected errors. `.env` is gitignored; `.env.example` has placeholders only. |
| XSS or UI injection from data | React renders text nodes; no raw HTML injection. Errors from the API are shown as text. Chart labels are static strings. |
| Mislabeling synthetic data as real | `IsSimulated` and `DataLabel` propagate from source options to instrument, snapshot, analysis run, API freshness and dashboard badges/footer. Adapter rejects simulated sources whose label lacks `SIMULATED`. |
| Destructive or inconsistent retries | Snapshot checksum deduplication, deterministic IDs, unique observation key, single transaction per ingestion and per analysis persist step. |
| Provider misconfiguration | Unknown provider fails at startup; readiness fails closed on pending migrations, missing initial migration or missing required capabilities (including `VectorSearch` when required). |

## Residual risks and limitations

- Single static admin key; no per-user authentication, roles or audit log of who triggered ingestion.
- No rate limiting on HTTP endpoints or ingestion requests. The ingestion queue is in memory, so an operator can queue many runs.
- Read endpoints and `/diagnostics` are unauthenticated; acceptable only because they serve simulated, non-sensitive data.
- No TLS or reverse-proxy hardening is verified in this slice. The nginx config in `web/nginx.conf` sets basic security headers but was not security-tested.
- Compose `.env` placeholders must be replaced; default credentials are weak by design for local development only.
- Tenant context is fixed to `"public"`; tenant isolation is enforced in repositories and tested at the contract level, but no public multi-tenant API exists.
- Raw snapshot files are written under the workspace directory with process permissions; filesystem permissions and at-rest encryption are not managed by the application.
- Python service hardening (container sandboxing, resource limits) is minimal. It has no outbound network calls in code, but network egress is not blocked by the application.
- When research and LLM features are added, model output and retrieved content must be treated as untrusted, prompts must separate facts from hypotheses, and evidence cutoffs must be enforced. None of that is implemented yet.
