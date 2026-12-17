"""Typed wire contracts for the private .NET -> Python analytics API."""

from __future__ import annotations

from datetime import datetime
from decimal import Decimal
from typing import Literal

from pydantic import AwareDatetime, BaseModel, ConfigDict, Field


class RollingParametersModel(BaseModel):
    model_config = ConfigDict(extra="forbid")

    rollingWindow: int = Field(default=20, ge=2, le=250)
    baselineWindow: int = Field(default=60, ge=5, le=1000)
    threshold: float = Field(default=3.5, gt=0.0, le=20.0)
    minBaselineObservations: int = Field(default=30, ge=5, le=1000)


class AnalyticsObservation(BaseModel):
    model_config = ConfigDict(extra="forbid")

    observedAt: AwareDatetime
    value: Decimal


class RollingRequest(BaseModel):
    model_config = ConfigDict(extra="forbid")

    instrumentId: str = Field(min_length=1, max_length=128)
    method: str = Field(min_length=1, max_length=128)
    parameters: RollingParametersModel = Field(default_factory=RollingParametersModel)
    frequency: Literal["daily"] = "daily"
    observations: list[AnalyticsObservation] = Field(min_length=1)


class RollingPoint(BaseModel):
    observedAt: datetime
    logReturn: float | None
    rollingPriceMean: float | None
    rollingPriceStd: float | None
    rollingMean: float | None
    rollingStd: float | None
    baselineMedian: float | None
    baselineMad: float | None
    scale: float | None
    scaleMethod: str
    modifiedZScore: float | None
    isAnomaly: bool
    isGapReturn: bool
    windowObservations: int
    missingInBaselineWindow: int


class RollingAnomalyModel(BaseModel):
    observedAt: datetime
    date: str
    score: float
    threshold: float
    explanation: str


class RollingResponse(BaseModel):
    method: str
    modelVersion: str
    parameters: RollingParametersModel
    observationCount: int
    missingSessions: list[str]
    points: list[RollingPoint]
    anomalies: list[RollingAnomalyModel]
