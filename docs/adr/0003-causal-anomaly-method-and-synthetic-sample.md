# ADR 0003: Causal rolling statistics, robust anomaly method and synthetic sample

- Status: Accepted
- Date: 2026-12-16
- Milestone: First slice (synthetic WTI ingestion and anomaly chart)

## Context

The first milestone needs deterministic, explainable anomaly detection on a daily series, with explicit handling of missing dates and zero dispersion. It must be reproducible and use only past data. No paid feed or live model is allowed.

## Decision

### Synthetic sample

- `samples/generate_synthetic_wti.py` deterministically generates `samples/synthetic-wti-daily.csv` and `samples/synthetic-wti-metadata.json` (seed `20260617`, base 74.0 USD per barrel, daily log-return volatility 0.0075, all weekdays from 2025-01-02 to 2026-12-15, 509 rows, 2-decimal values).
- One persistent +17% level shift is injected on `2026-06-17` (log return `+0.168988`; largest absolute log return outside that date `0.023793`). The level shift is sized so exactly one daily return is flagged.
- Data is labeled simulated everywhere: instrument flag, data label (`SIMULATED DATA - ...`), snapshot flag, analysis run data label, API freshness fields and dashboard badges. License: CC0-1.0.

### Method `robust-zscore-mad-returns-v1` (model `rolling-mad-v1.0.0`)

- Sessions are UTC calendar dates of `observedAt`. Expected sessions are Monday-Friday UTC calendar days between the first and last observation. Expected weekdays without an observation are listed in `missingSessions`. Holidays are not modeled; nothing is forward-filled.
- `logReturn` uses the previous available observation (`ln(v_t / v_prev)`). If expected weekdays are missing between the two observations, `isGapReturn` is true and the gap count enters `missingInBaselineWindow`.
- Rolling price mean and population standard deviation (ddof = 0) use the last `rollingWindow` (default 20) observations **including** the current session. This is causal.
- The anomaly baseline uses returns strictly **before** the current session: the previous `baselineWindow` (default 60) returns. The current and future returns never enter the baseline.
- Modified z-score: `0.6745 * (r - median) / scale`.
  - If MAD > 0, `scale = MAD` (`mad`).
  - If MAD = 0, `scale` is the mean absolute deviation from the median (`mean-absolute-deviation-fallback`).
  - If both are zero, scale method is `zero-variation`; no score is produced and no anomaly is flagged.
  - With fewer than `minBaselineObservations` (default 30) prior returns, scale method is `insufficient-history`; no score is produced.
- A session is flagged when `abs(modifiedZScore) > threshold` (default 3.5).
- Each analysis run is immutable and records method, model version, parameters JSON, input cutoff, observation count, anomaly count, result JSON, data label and anomaly rows (score, threshold, model version, explanation).

### Persistence and API surface

- The analysis result is stored in PostgreSQL through .NET-owned `IAnalysisRunRepository`; the Python response is validated (method, model version, counts, anomaly date range) before persisting.
- `GET /series/{id}/analytics` returns the stored rolling points, missing sessions and anomalies. `GET /anomalies` returns the stored anomaly rows with score, threshold, method, model version and explanation.
- Default parameters can be overridden in `appsettings.json` (`Ai:RollingWindow`, `Ai:BaselineWindow`, `Ai:Threshold`, `Ai:MinBaselineObservations`).

## Consequences

- On the checked-in sample, the method flags exactly one anomaly: `2026-06-17`, modified z-score `23.96`, threshold `3.5`.
- Precision, recall and detection-delay evaluation on many labeled synthetic series is planned (see `evaluations/README.md`) and not implemented yet.
- A level shift is flagged on its first day; the method does not model volatility regimes or seasonal adjustment.
