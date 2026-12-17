"""Deterministic generator for the checked-in synthetic daily WTI-like series.

The output is SIMULATED data. It is not real market data and must never be used
for trading decisions. The series contains exactly one injected anomaly: a
persistent upward level shift of about 17% on ANOMALY_DATE.

Usage (from repository root):
    python samples/generate_synthetic_wti.py
"""

from __future__ import annotations

import csv
import json
from datetime import date, timedelta
from pathlib import Path

import numpy as np

SEED = 20260617
START = date(2025, 1, 2)
END = date(2026, 12, 15)
ANOMALY_DATE = date(2026, 6, 17)
LEVEL_SHIFT = 0.17
BASE_PRICE = 74.0
LICENSE_NOTE = (
    "Synthetic data generated for MarketMind AI. No real market observations. "
    "Released under CC0-1.0 (public domain dedication)."
)


def business_days(start: date, end: date) -> list[date]:
    days: list[date] = []
    current = start
    while current <= end:
        if current.weekday() < 5:
            days.append(current)
        current += timedelta(days=1)
    return days


def main() -> None:
    rng = np.random.default_rng(SEED)
    days = business_days(START, END)
    count = len(days)
    step = np.arange(count, dtype=float)

    seasonal = 0.035 * np.sin(2.0 * np.pi * step / 260.0)
    noise = rng.normal(0.0, 0.0075, count)
    log_price = np.log(BASE_PRICE) + seasonal + np.cumsum(noise)
    prices = np.round(np.exp(log_price), 2)

    anomaly_index = days.index(ANOMALY_DATE)
    prices[anomaly_index:] = np.round(prices[anomaly_index:] * (1.0 + LEVEL_SHIFT), 2)

    returns = np.diff(np.log(prices))
    abs_returns_sorted = np.sort(np.abs(returns))[::-1]

    csv_path = Path(__file__).with_name("synthetic-wti-daily.csv")
    with csv_path.open("w", newline="", encoding="utf-8") as handle:
        writer = csv.writer(handle, lineterminator="\n")
        writer.writerow(["observation_date", "value"])
        for day, price in zip(days, prices, strict=True):
            writer.writerow([day.isoformat(), f"{price:.2f}"])

    injected_log_return = float(np.log(prices[anomaly_index] / prices[anomaly_index - 1]))
    second_largest = float(abs_returns_sorted[1])

    metadata = {
        "dataLabel": "SIMULATED DATA - synthetic daily WTI-like series; not real market data",
        "isSimulated": True,
        "licenseNote": LICENSE_NOTE,
        "generator": "samples/generate_synthetic_wti.py",
        "seed": SEED,
        "generatedFrom": {
            "startDate": START.isoformat(),
            "endDate": END.isoformat(),
            "businessDaysOnly": True,
            "basePriceUsdPerBarrel": BASE_PRICE,
            "dailyVolatility": 0.0075,
        },
        "rowCount": count,
        "injectedAnomalies": [
            {
                "date": ANOMALY_DATE.isoformat(),
                "type": "level_shift",
                "direction": "up",
                "shiftFraction": LEVEL_SHIFT,
                "observedLogReturn": round(injected_log_return, 6),
                "note": "One persistent step up so exactly one daily return is anomalous.",
            }
        ],
        "largestAbsLogReturnOutsideAnomalyDate": round(second_largest, 6),
    }
    metadata_path = Path(__file__).with_name("synthetic-wti-metadata.json")
    metadata_path.write_text(json.dumps(metadata, indent=2) + "\n", encoding="utf-8")

    print(f"Wrote {csv_path} ({count} rows, {START}..{END})")
    print(f"Injected level shift on {ANOMALY_DATE}: log return {injected_log_return:+.4f}")
    print(f"Second largest absolute daily log return: {second_largest:.4f}")
    print(f"Price range: {prices.min():.2f}..{prices.max():.2f}")


if __name__ == "__main__":
    main()
