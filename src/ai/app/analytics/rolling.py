"""Causal rolling statistics and robust (modified z-score) anomaly detection.

Semantics (all timestamps are UTC; a session is the UTC calendar date of
``observedAt``):

* Expected sessions are Monday-Friday UTC calendar days between the first and
  last observation. Expected weekdays without an observation are reported in
  ``missingSessions``. Exchange holidays are not modelled in this slice, so a
  holiday would appear as a missing session. Nothing is forward-filled.
* ``logReturn`` for a session uses the previous *available* observation
  (``ln(v_t / v_prev)``). If expected sessions are missing between two
  observations, ``isGapReturn`` is true and the gap is counted in
  ``missingInBaselineWindow``.
* Rolling price mean/std (population std, ddof=0) use the last
  ``rollingWindow`` observations including the current one. This is causal:
  only the current and past observations enter the window.
* The anomaly baseline uses returns strictly *before* the current session:
  the previous ``baselineWindow`` returns. It never uses the current or any
  future return.
* The modified z-score is ``0.6745 * (r - median) / scale``.
  - If the median absolute deviation (MAD) is greater than zero, ``scale = MAD``.
  - If MAD is zero, the fallback is the mean absolute deviation from the median
    (``mean-absolute-deviation-fallback``). This keeps the detector defined for
    mostly-flat baselines.
  - If the fallback is also zero, the baseline has no variation
    (``zero-variation``): no score is produced and no anomaly is flagged.
  - With fewer than ``minBaselineObservations`` prior returns, no score is
    produced (``insufficient-history``).
* An anomaly is flagged when ``abs(modifiedZScore) > threshold``.
"""

from __future__ import annotations

from bisect import bisect_left, bisect_right
from datetime import date, datetime, timedelta, timezone
from math import log
from typing import cast

import numpy as np

from app.schemas import (
    RollingAnomalyModel,
    RollingParametersModel,
    RollingPoint,
    RollingRequest,
    RollingResponse,
)

METHOD_MODEL_VERSIONS: dict[str, str] = {
    "robust-zscore-mad-returns-v1": "rolling-mad-v1.0.0",
}

MAD_TO_SIGMA = 0.6745


def _utc_midnight(day: date) -> datetime:
    return datetime(day.year, day.month, day.day, tzinfo=timezone.utc)


def _weekdays_between(start: date, end: date) -> list[date]:
    """Weekdays strictly after ``start`` and strictly before ``end``."""
    result: list[date] = []
    current = start + timedelta(days=1)
    while current < end:
        if current.weekday() < 5:
            result.append(current)
        current += timedelta(days=1)
    return result


def _missing_weekdays(first: date, last: date, observed: set[date]) -> list[date]:
    missing: list[date] = []
    current = first
    while current <= last:
        if current.weekday() < 5 and current not in observed:
            missing.append(current)
        current += timedelta(days=1)
    return missing


def _flat(value: float | None) -> float | None:
    if value is None:
        return None
    numeric = float(value)
    return numeric if np.isfinite(numeric) else None


def compute_rolling_analytics(payload: RollingRequest) -> RollingResponse:
    """Compute rolling statistics and anomaly flags for one instrument."""
    method = payload.method
    if method not in METHOD_MODEL_VERSIONS:
        supported = ", ".join(sorted(METHOD_MODEL_VERSIONS))
        raise ValueError(f"Unsupported method '{method}'. Supported: {supported}.")
    model_version = METHOD_MODEL_VERSIONS[method]

    params_in: RollingParametersModel = payload.parameters
    rolling_window = params_in.rollingWindow
    baseline_window = params_in.baselineWindow
    threshold = float(params_in.threshold)
    min_baseline = params_in.minBaselineObservations
    if min_baseline > baseline_window:
        raise ValueError("minBaselineObservations must not exceed baselineWindow.")
    if not (rolling_window >= 2 and baseline_window >= 5 and threshold > 0):
        raise ValueError("Invalid rolling parameters.")

    parsed: dict[date, float] = {}
    for item in payload.observations:
        day = item.observedAt.astimezone(timezone.utc).date()
        value = float(item.value)
        if not np.isfinite(value) or value <= 0.0:
            raise ValueError(f"Observation value on {day.isoformat()} must be a finite positive number.")
        if day in parsed:
            raise ValueError(f"Duplicate observation date {day.isoformat()} in one request.")
        parsed[day] = value

    days = sorted(parsed)
    values = np.array([parsed[day] for day in days], dtype=float)
    count = len(days)
    observed_set = set(days)
    missing_days = _missing_weekdays(days[0], days[-1], observed_set)
    missing_iso = [day.isoformat() for day in missing_days]
    missing_sorted = sorted(missing_days)

    # log_returns[0] is None; log_returns[i] uses observations i-1 -> i.
    log_returns: list[float | None] = [None] * count
    gap_before: list[int] = [0] * count
    for i in range(1, count):
        log_returns[i] = log(values[i] / values[i - 1])
        gap_before[i] = len(_weekdays_between(days[i - 1], days[i]))

    points: list[RollingPoint] = []
    anomalies: list[RollingAnomalyModel] = []

    for i in range(count):
        price_start = max(0, i - rolling_window + 1)
        price_window = values[price_start : i + 1]
        rolling_price_mean = float(np.mean(price_window))
        rolling_price_std = float(np.std(price_window, ddof=0))

        return_start = max(1, i - rolling_window + 1)
        return_window = [r for r in log_returns[return_start : i + 1] if r is not None]
        rolling_mean = float(np.mean(return_window)) if return_window else None
        rolling_std = float(np.std(return_window, ddof=0)) if return_window else None

        baseline_start_idx = max(1, i - baseline_window)
        baseline = [r for r in log_returns[baseline_start_idx:i] if r is not None]
        baseline_count = len(baseline)

        baseline_window_start_day = days[max(0, i - baseline_window)]
        missing_in_baseline = bisect_left(missing_sorted, days[i]) - bisect_right(
            missing_sorted, baseline_window_start_day
        )

        current_return = log_returns[i]
        baseline_median: float | None = None
        baseline_mad: float | None = None
        scale: float | None = None
        scale_method = "insufficient-history"
        modified_z: float | None = None
        is_anomaly = False

        if current_return is not None:
            if baseline_count > 0:
                baseline_array = np.array(baseline, dtype=float)
                baseline_median = float(np.median(baseline_array))
                deviations = np.abs(baseline_array - baseline_median)
                baseline_mad = float(np.median(deviations))
            if baseline_count >= min_baseline:
                assert baseline_median is not None and baseline_mad is not None
                if baseline_mad > 0.0:
                    scale = baseline_mad
                    scale_method = "mad"
                else:
                    fallback = float(np.mean(np.abs(np.array(baseline, dtype=float) - baseline_median)))
                    if fallback > 0.0:
                        scale = fallback
                        scale_method = "mean-absolute-deviation-fallback"
                    else:
                        scale = None
                        scale_method = "zero-variation"
                if scale is not None:
                    modified_z = MAD_TO_SIGMA * (current_return - baseline_median) / scale
                    is_anomaly = abs(modified_z) > threshold

        points.append(
            RollingPoint(
                observedAt=_utc_midnight(days[i]),
                logReturn=_flat(current_return),
                rollingPriceMean=_flat(rolling_price_mean),
                rollingPriceStd=_flat(rolling_price_std),
                rollingMean=_flat(rolling_mean),
                rollingStd=_flat(rolling_std),
                baselineMedian=_flat(baseline_median),
                baselineMad=_flat(baseline_mad),
                scale=_flat(scale),
                scaleMethod=scale_method,
                modifiedZScore=_flat(modified_z),
                isAnomaly=is_anomaly,
                isGapReturn=gap_before[i] > 0,
                windowObservations=len(price_window),
                missingInBaselineWindow=max(0, missing_in_baseline),
            )
        )

        if is_anomaly and modified_z is not None and scale is not None and baseline_median is not None:
            explanation = (
                f"Daily log return {current_return * 100:+.2f}% on {days[i].isoformat()} is "
                f"{abs(modified_z):.2f} modified z-scores from the trailing {baseline_count}-session "
                f"median return ({baseline_median * 100:+.3f}%). Scale {scale:.6g} ({scale_method}); "
                f"threshold {threshold:.2f}. The baseline uses only returns before this session."
            )
            anomalies.append(
                RollingAnomalyModel(
                    observedAt=_utc_midnight(days[i]),
                    date=days[i].isoformat(),
                    score=float(modified_z),
                    threshold=threshold,
                    explanation=explanation,
                )
            )

    return RollingResponse(
        method=method,
        modelVersion=model_version,
        parameters=params_in,
        observationCount=count,
        missingSessions=missing_iso,
        points=points,
        anomalies=anomalies,
    )


def _cast_float(value: float | None) -> float | None:  # pragma: no cover - typing helper
    return cast(float | None, value)
