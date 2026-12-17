"""API surface tests for the private analytics service."""

from __future__ import annotations

from datetime import date, datetime, timezone

from fastapi.testclient import TestClient

from app.main import Settings, create_app

TOKEN = "test-internal-token"


def _client(token: str | None = TOKEN) -> TestClient:
    return TestClient(create_app(Settings(internal_token=token)))


def _payload() -> dict:
    observations = []
    current = date(2025, 1, 6)
    price = 70.0
    index = 0
    while len(observations) < 45:
        if current.weekday() < 5:
            if index > 0:
                price = round(price * 1.001, 4)
            if index == 40:
                price = round(price * 1.2, 4)
            observations.append(
                {
                    "observedAt": datetime(current.year, current.month, current.day, tzinfo=timezone.utc).isoformat(),
                    "value": f"{price:.4f}",
                }
            )
            index += 1
        current = date.fromordinal(current.toordinal() + 1)
    return {
        "instrumentId": "6f1c6f9e-3f0e-5c55-9a49-0e1d2c3b4a59",
        "method": "robust-zscore-mad-returns-v1",
        "parameters": {
            "rollingWindow": 20,
            "baselineWindow": 30,
            "threshold": 3.5,
            "minBaselineObservations": 20,
        },
        "frequency": "daily",
        "observations": observations,
    }


def test_health_endpoints() -> None:
    client = _client()
    assert client.get("/health/live").status_code == 200
    ready = client.get("/health/ready")
    assert ready.status_code == 200
    assert ready.json()["status"] == "ready"


def test_internal_endpoint_rejects_missing_and_wrong_token() -> None:
    client = _client()
    payload = _payload()
    assert client.post("/internal/v1/analytics/rolling", json=payload).status_code == 401
    wrong = client.post(
        "/internal/v1/analytics/rolling",
        json=payload,
        headers={"X-Internal-Token": "wrong"},
    )
    assert wrong.status_code == 401


def test_internal_endpoint_fails_closed_when_token_unconfigured() -> None:
    client = _client(token=None)
    response = client.post(
        "/internal/v1/analytics/rolling",
        json=_payload(),
        headers={"X-Internal-Token": "anything"},
    )
    assert response.status_code == 503


def test_rolling_endpoint_returns_camel_case_contract() -> None:
    client = _client()
    response = client.post(
        "/internal/v1/analytics/rolling",
        json=_payload(),
        headers={"X-Internal-Token": TOKEN},
    )
    assert response.status_code == 200
    body = response.json()
    assert body["method"] == "robust-zscore-mad-returns-v1"
    assert body["modelVersion"] == "rolling-mad-v1.0.0"
    assert body["observationCount"] == 45
    assert len(body["points"]) == 45
    assert len(body["anomalies"]) == 1  # the payload contains one persistent level shift
    assert body["missingSessions"] == []
    first_point = body["points"][0]
    for key in (
        "observedAt",
        "logReturn",
        "rollingPriceMean",
        "rollingPriceStd",
        "rollingMean",
        "rollingStd",
        "baselineMedian",
        "baselineMad",
        "scale",
        "scaleMethod",
        "modifiedZScore",
        "isAnomaly",
        "isGapReturn",
        "windowObservations",
        "missingInBaselineWindow",
    ):
        assert key in first_point
    anomaly = body["anomalies"][0]
    assert {"observedAt", "date", "score", "threshold", "explanation"} <= anomaly.keys()


def test_rolling_endpoint_validates_domain_errors_as_422() -> None:
    client = _client()
    payload = _payload()
    payload["observations"][0]["value"] = "-5"
    response = client.post(
        "/internal/v1/analytics/rolling",
        json=payload,
        headers={"X-Internal-Token": TOKEN},
    )
    assert response.status_code == 422

    payload = _payload()
    payload["observations"][0]["observedAt"] = "2025-01-06T00:00:00"  # no timezone
    response = client.post(
        "/internal/v1/analytics/rolling",
        json=payload,
        headers={"X-Internal-Token": TOKEN},
    )
    assert response.status_code == 422
