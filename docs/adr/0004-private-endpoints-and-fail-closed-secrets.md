# ADR 0004: Private service endpoints, admin-only ingestion and fail-closed secrets

- Status: Accepted
- Date: 2026-12-16
- Milestone: First slice (synthetic WTI ingestion and anomaly chart)

## Context

The system separates three trust zones: browser UI, .NET API, and the Python analytics service. The Python service must not be publicly callable or reachable without a shared secret. Ingestion triggers are administrative operations. Local secrets must never be committed to Git.

## Decision

- **Admin endpoints**: `POST /ingestion/runs` and `GET /ingestion/runs/{id}` require the `X-Admin-Key` header, compared against `MARKETMIND_ADMIN_KEY` using SHA-256 digests and fixed-time comparison. If the key is not configured, both endpoints return `503`; an invalid or missing header returns `401`.
- **Private Python service**: `POST /internal/v1/analytics/rolling` requires `X-Internal-Token`, compared with `hmac.compare_digest`. If `MARKETMIND_AI_TOKEN` is not configured on the Python service, internal endpoints return `503`; an invalid or missing token returns `401`. FastAPI docs, Redoc and OpenAPI endpoints are disabled. Only `/health/live` and `/health/ready` are unauthenticated.
- **Service-to-service**: the .NET API calls Python through a typed `HttpClient` configured by `MARKETMIND_AI_BASEURL` / `Ai:BaseUrl`, sends the token from `MARKETMIND_AI_TOKEN` and validates the response before persisting it. Python never connects to PostgreSQL.
- **Read endpoints** (`/instruments`, `/series/{id}/observations`, `/series/{id}/analytics`, `/anomalies`, `/health/*`, `/diagnostics`) are unauthenticated in this slice because they serve only simulated data. `/diagnostics` exposes provider names, versions, capability flags and boolean configuration state, never secrets or connection strings.
- **Ingestion safety**: source names are validated against the server-side adapter registry allowlist (`synthetic-wti` only). The adapter reads one configured workspace file and enforces `Ingestion:MaxSnapshotBytes` (5,000,000 by default). It never fetches arbitrary URLs.
- **Transport exposure**: host development binds PostgreSQL, .NET API, Python and web to `127.0.0.1` on distinct ports. Docker Compose publishes only the web entry point on loopback; the API, Python service and database stay on the internal Compose network.
- **CORS**: the API allows only configured web origins (`Cors:AllowedOrigins`). Browser clients reach the API through the Vite dev proxy or the nginx proxy, so cross-origin access is not required for the dashboard.
- **Secrets**: secrets come from environment variables or a local `.env` file. `.env` and runtime data are gitignored; `.env.example` contains placeholders only.

## Consequences

- Misconfiguration fails closed (503 for unset secrets, startup failure for an unknown or unconfigured persistence provider, 503 readiness for pending migrations or missing capabilities).
- There is no user authentication, authorization model beyond the single admin key, rate limiting or TLS termination in this slice. These are documented in `docs/threat-model.md` as residual risks for later milestones.
- Ingestion jobs are queued in memory (`IngestionJobQueue`) and processed sequentially by a `BackgroundService`. Queued or interrupted runs are not recovered after a restart; the persisted run row remains in its last status.
