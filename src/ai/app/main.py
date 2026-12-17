"""Private FastAPI analytics service for MarketMind AI.

The service is called only by the .NET API over a private endpoint. It never
connects to a database and never calls an LLM. Callers must present the shared
secret in the ``X-Internal-Token`` header. If the secret is not configured on
the server, internal endpoints fail closed with HTTP 503.
"""

from __future__ import annotations

import hmac
import os
from dataclasses import dataclass

from fastapi import Depends, FastAPI, Header, HTTPException, Request, status

from app.analytics.rolling import compute_rolling_analytics
from app.schemas import RollingRequest, RollingResponse

SERVICE_NAME = "marketmind-ai"
SERVICE_VERSION = "0.1.0"


@dataclass(frozen=True)
class Settings:
    """Runtime settings for the analytics service."""

    internal_token: str | None = None

    @classmethod
    def from_env(cls) -> Settings:
        token = os.environ.get("MARKETMIND_AI_TOKEN", "").strip()
        return cls(internal_token=token or None)


def require_internal_token(
    request: Request,
    x_internal_token: str | None = Header(default=None, alias="X-Internal-Token"),
) -> None:
    """Dependency that enforces the shared service token (fail closed)."""
    settings: Settings = request.app.state.settings
    if not settings.internal_token:
        raise HTTPException(
            status_code=status.HTTP_503_SERVICE_UNAVAILABLE,
            detail="Analytics service token is not configured.",
        )
    provided = (x_internal_token or "").encode("utf-8")
    expected = settings.internal_token.encode("utf-8")
    if not provided or not hmac.compare_digest(provided, expected):
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Invalid or missing internal token.",
        )


def create_app(settings: Settings | None = None) -> FastAPI:
    """Create the FastAPI application with explicit settings."""
    app = FastAPI(
        title="MarketMind AI Analytics (private)",
        version=SERVICE_VERSION,
        docs_url=None,
        redoc_url=None,
        openapi_url=None,
    )
    app.state.settings = settings or Settings.from_env()

    @app.get("/health/live")
    async def live() -> dict[str, str]:
        return {"status": "ok", "service": SERVICE_NAME, "version": SERVICE_VERSION}

    @app.get("/health/ready")
    async def ready() -> dict[str, str]:
        return {"status": "ready", "service": SERVICE_NAME, "version": SERVICE_VERSION}

    @app.post(
        "/internal/v1/analytics/rolling",
        response_model=RollingResponse,
        dependencies=[Depends(require_internal_token)],
    )
    async def rolling(payload: RollingRequest) -> RollingResponse:
        try:
            return compute_rolling_analytics(payload)
        except ValueError as exc:
            raise HTTPException(
                status_code=422,
                detail=str(exc),
            ) from exc

    return app


app = create_app()
