# Synthetic sample data

All data in this folder is **simulated**. It is not real market data and must never be presented as observed WTI prices.

| File | Description |
| --- | --- |
| `synthetic-wti-daily.csv` | 509 weekday rows from `2025-01-02` to `2026-12-15` with columns `observation_date,value`. Units: USD per barrel, frequency: daily, timezone: UTC. |
| `synthetic-wti-metadata.json` | Provenance: seed, license, generation parameters and the injected ground-truth anomaly. |
| `generate_synthetic_wti.py` | Deterministic generator for both files. |

## Provenance

- Generator: `samples/generate_synthetic_wti.py`
- Seed: `20260617`
- Base price: 74.0 USD per barrel, daily log-return volatility 0.0075
- Weekdays only. United States market holidays are not modeled, so they appear as missing weekdays, not as zero returns.
- Values are rounded to 2 decimals in the CSV and stored as exact `numeric(18,6)` values in PostgreSQL.
- License: CC0-1.0 (public domain dedication). No third-party market data is included.

## Injected anomaly

On `2026-06-17` the generator applies one persistent +17% level shift:

- Observed log return on `2026-06-17`: `+0.168988` (`+16.90%`).
- Largest absolute log return outside that date: `0.023793`.

The shift is sized so the causal anomaly method flags exactly one daily return, `2026-06-17`.

## Regenerate

```bash
python samples/generate_synthetic_wti.py
```

The checked-in CSV and metadata are the deterministic output of this script. The ingestion adapter reads `samples/synthetic-wti-daily.csv` from the workspace root and labels it with `SIMULATED DATA - synthetic daily WTI-like series; not real market data`.
