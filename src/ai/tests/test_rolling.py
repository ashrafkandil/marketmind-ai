"""Deterministic tests for causal rolling statistics and MAD anomaly flags."""

from __future__ import annotations

import csv
import json
import math
from datetime import date, datetime, timedelta, timezone
from decimal import Decimal
from pathlib import Path

import pytest

from app.analytics.rolling import compute_rolling_analytics
from app.schemas import AnalyticsObservation, RollingParametersModel, RollingRequest

REPO_ROOT = Path(__file__).resolve().parents[3]
SAMPLE_CSV = REPO_ROOT / "samples" / "synthetic-wti-daily.csv"
SAMPLE_META = REPO_ROOT / "samples" / "synthetic-wti-metadata.json"
METHOD = "robust-zscore-mad-returns-v1"


def _midnight(day: date) -> datetime:
    return datetime(day.year, day.month, day.day, tzinfo=timezone.utc)


def _request(values: list[float], start: date = date(2025, 1, 2)) -> RollingRequest:
    days: list[date] = []
    current = start
    while len(days) < len(values):
        if current.weekday() < 5:
            days.append(current)
        current += timedelta(days=1)
    return RollingRequest(
        instrumentId="test-instrument",
        method=METHOD,
        parameters=RollingParametersModel(
            rollingWindow=5,
            baselineWindow=10,
            threshold=3.5,
            minBaselineObservations=10,
        ),
        observations=[
            AnalyticsObservation(observedAt=_midnight(day), value=Decimal(str(value)))
            for day, value in zip(days, values, strict=True)
        ],
    )


def _flat_values(count: int, base: float = 70.0) -> list[float]:
    return [base + 0.1 * math.sin(i / 3.0) for i in range(count)]


def test_returns_and_rolling_values_are_correct() -> None:
    values = [100.0, 110.0, 99.0, 108.9, 120.0]
    request = RollingRequest(
        instrumentId="x",
        method=METHOD,
        parameters=RollingParametersModel(rollingWindow=3, baselineWindow=5, threshold=3.5, minBaselineObservations=5),
        observations=[
            AnalyticsObservation(observedAt=_midnight(date(2025, 1, 6 + i)), value=Decimal(str(v)))
            for i, v in enumerate(values)
        ],
    )
    result = compute_rolling_analytics(request)
    assert result.observationCount == 5
    assert result.points[0].logReturn is None
    assert result.points[1].logReturn == pytest.approx(math.log(1.1))
    assert result.points[2].logReturn == pytest.approx(math.log(0.9))
    last = result.points[-1]
    assert last.rollingPriceMean == pytest.approx(sum(values[-3:]) / 3)
    expected_std = math.sqrt(sum((v - sum(values[-3:]) / 3) ** 2 for v in values[-3:]) / 3)
    assert last.rollingPriceStd == pytest.approx(expected_std)
    assert last.windowObservations == 3
    # Insufficient baseline history: no score, no flags.
    assert all(p.modifiedZScore is None for p in result.points)
    assert result.anomalies == []


def test_injected_spike_is_flagged_with_explanation() -> None:
    values = _flat_values(45)
    values.append(values[-1] * 1.20)  # single-day +20% spike
    values.append(values[-2])  # next day reverts to previous level
    result = compute_rolling_analytics(_request(values))
    flagged_dates = [a.date for a in result.anomalies]
    spike_day = result.points[-2].observedAt.date().isoformat()
    assert spike_day in flagged_dates
    anomaly = next(a for a in result.anomalies if a.date == spike_day)
    assert anomaly.score > 3.5
    assert anomaly.threshold == 3.5
    assert "modified z-scores" in anomaly.explanation
    assert "only returns before this session" in anomaly.explanation
    # The reversion day is also a large return, so it is flagged as well.
    assert result.points[-1].isAnomaly is True


def test_no_future_leakage_when_future_values_change() -> None:
    values = _flat_values(50)
    values[40] = values[39] * 1.25
    baseline = compute_rolling_analytics(_request(values))
    mutated = list(values)
    for i in range(41, len(mutated)):
        mutated[i] = mutated[i] * 1.5
    changed = compute_rolling_analytics(_request(mutated))
    for i in range(41):
        assert baseline.points[i].model_dump() == changed.points[i].model_dump()
    # The anomaly at index 40 does not depend on later values either.
    assert baseline.anomalies[0].date == changed.anomalies[0].date
    assert baseline.anomalies[0].score == pytest.approx(changed.anomalies[0].score)


def test_zero_mad_and_zero_variation_baseline_produces_no_score() -> None:
    values = [100.0] * 40 + [120.0]
    result = compute_rolling_analytics(_request(values))
    last = result.points[-1]
    assert last.scaleMethod == "zero-variation"
    assert last.baselineMad == 0.0
    assert last.modifiedZScore is None
    assert last.isAnomaly is False
    assert result.anomalies == []


def test_zero_mad_uses_mean_absolute_deviation_fallback() -> None:
    # Mostly flat baseline returns give MAD = 0, but one non-zero return in the
    # 10-session baseline makes the mean absolute deviation positive, so the
    # spike can still be scored.
    values = [100.0] * 40 + [101.0] * 10 + [121.2]  # +20% on the current day
    result = compute_rolling_analytics(_request(values))
    last = result.points[-1]
    assert last.baselineMad == 0.0
    assert last.scaleMethod == "mean-absolute-deviation-fallback"
    assert last.scale is not None and last.scale > 0
    assert last.modifiedZScore is not None and last.modifiedZScore > 3.5
    assert last.isAnomaly is True
    assert len(result.anomalies) == 1


def test_insufficient_history_produces_no_score() -> None:
    values = _flat_values(8)  # at most 7 prior returns, below the minimum of 10
    result = compute_rolling_analytics(_request(values))
    assert {p.scaleMethod for p in result.points} == {"insufficient-history"}
    assert all(p.modifiedZScore is None for p in result.points)
    assert all(not p.isAnomaly for p in result.points)


def test_missing_weekday_is_explicit_and_marks_gap_return() -> None:
    start = date(2025, 1, 6)  # Monday
    days: list[date] = []
    current = start
    while len(days) < 40:
        if current.weekday() < 5:
            days.append(current)
        current += timedelta(days=1)
    missing_day = days[20]
    prices = [80.0 + 0.2 * i for i in range(40)]
    observations = [
        AnalyticsObservation(observedAt=_midnight(day), value=Decimal(str(price)))
        for i, (day, price) in enumerate(zip(days, prices, strict=True))
        if i != 20
    ]
    request = RollingRequest(
        instrumentId="gap-test",
        method=METHOD,
        parameters=RollingParametersModel(rollingWindow=5, baselineWindow=12, threshold=3.5, minBaselineObservations=12),
        observations=observations,
    )
    result = compute_rolling_analytics(request)
    assert result.missingSessions == [missing_day.isoformat()]
    gap_point = next(p for p in result.points if p.observedAt.date() == days[21])
    assert gap_point.isGapReturn is True
    assert gap_point.missingInBaselineWindow >= 1
    assert all(not p.isGapReturn for p in result.points if p.observedAt.date() != days[21])
    # No forward fill: the count is 39 observations, one row per available date.
    assert result.observationCount == 39
    assert len(result.points) == 39


def test_rejects_duplicate_dates_non_positive_values_and_unknown_method() -> None:
    day = _midnight(date(2025, 1, 6))
    duplicate = RollingRequest(
        instrumentId="x",
        method=METHOD,
        parameters=RollingParametersModel(),
        observations=[
            AnalyticsObservation(observedAt=day, value=Decimal("70")),
            AnalyticsObservation(observedAt=day, value=Decimal("71")),
        ],
    )
    with pytest.raises(ValueError, match="Duplicate observation date"):
        compute_rolling_analytics(duplicate)

    negative = RollingRequest(
        instrumentId="x",
        method=METHOD,
        parameters=RollingParametersModel(),
        observations=[AnalyticsObservation(observedAt=day, value=Decimal("-1"))],
    )
    with pytest.raises(ValueError, match="finite positive"):
        compute_rolling_analytics(negative)

    unknown = RollingRequest(
        instrumentId="x",
        method="not-a-method",
        parameters=RollingParametersModel(),
        observations=[AnalyticsObservation(observedAt=day, value=Decimal("70"))],
    )
    with pytest.raises(ValueError, match="Unsupported method"):
        compute_rolling_analytics(unknown)


def test_checked_in_sample_has_exactly_the_injected_anomaly() -> None:
    metadata = json.loads(SAMPLE_META.read_text(encoding="utf-8"))
    observations: list[AnalyticsObservation] = []
    with SAMPLE_CSV.open(encoding="utf-8", newline="") as handle:
        for row in csv.DictReader(handle):
            observations.append(
                AnalyticsObservation(
                    observedAt=_midnight(date.fromisoformat(row["observation_date"])),
                    value=Decimal(row["value"]),
                )
            )
    request = RollingRequest(
        instrumentId="synthetic-wti",
        method=METHOD,
        parameters=RollingParametersModel(),
        observations=observations,
    )
    result = compute_rolling_analytics(request)
    expected_dates = [item["date"] for item in metadata["injectedAnomalies"]]
    assert result.missingSessions == []
    assert [a.date for a in result.anomalies] == expected_dates
    assert result.observationCount == metadata["rowCount"]
    assert result.anomalies[0].score > 10.0
