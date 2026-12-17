# Evaluations

This folder holds offline evaluation designs and, in later milestones, reproducible evaluation scripts and reports for MarketMind AI. Live results and offline results must stay distinguishable, and every reported number must come from a script in this repository.

## Current status (first milestone)

Evaluation code is **not implemented yet**. The first milestone only provides:

- A deterministic synthetic sample with one labeled ground-truth anomaly (`samples/synthetic-wti-metadata.json`), which the anomaly method flags exactly once (`2026-06-17`).
- Unit tests and PostgreSQL contract tests for ingestion, as-of queries, vintages and decimals.
- One browser smoke test for the dashboard.

No precision, recall, forecast skill, throughput or latency figures are claimed.

## Planned evaluations

### Anomaly detection

- Generate deterministic synthetic series with labeled spikes and level shifts.
- Report precision, recall and detection delay per method and threshold.
- Treat missing weeks and holidays explicitly.
- Inspect flags on sample data separately from labeled injections.

### Forecast evaluation

- Rolling-origin evaluation with chronological folds and release-aware as-of joins.
- MAE and RMSE per horizon for regularized lag-feature regression.
- Compare with last-value and seasonal naive baselines and report skill even when negative.
- Fit scalers and models inside each training fold only.

### Research quality

- Verify citation dates, evidence cutoffs and numeric claims against stored snapshots.
- Target zero future-dated evidence in as-of tests.
- Distinguish observed facts from hypotheses in generated briefs.

### Data quality

- Track duplicate rate, missing observations, stale series, quarantine counts and ingestion retries.
- Test revisions, unit mismatches and late arrivals.
- Compare providers using identical synthetic data; measure ingest throughput and query latency separately.
