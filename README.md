# MarketMind AI

**Evidence-based commodity market intelligence powered by statistical analysis and AI.**

MarketMind AI is an AI engineering portfolio project designed to turn public commodity market data and research into reproducible insights. It will combine time-series analytics, anomaly detection, forecast evaluation and citation-backed research summaries while keeping numerical facts separate from AI-generated explanations.

> **Status:** Architecture designed; implementation planned. This repository currently contains the project overview only.

## Planned capabilities

- Collect daily public commodity series from approved sources such as EIA and FRED.
- Preserve raw snapshots, provenance, observation timestamps and historical revisions.
- Visualize price history, returns, rolling statistics and potential anomalies.
- Compare forecasting models against naive baselines using chronological evaluation.
- Retrieve relevant dated research and generate cited summaries grounded in computed market facts, including uncertainty and data limitations.

## Proposed architecture

```mermaid
flowchart TD
    UI["React + TypeScript dashboard"] --> API["ASP.NET Core — market API and orchestration"]
    API --> ING["Scheduled C# data collectors"]
    ING --> SRC["Approved public data and research sources"]
    API --> AI["Python / FastAPI — analytics, ML, research AI"]
    ING --> GW[".NET persistence gateway"]
    AI --> GW
    GW --> DB["PostgreSQL — observations and analysis runs"]
    GW --> SEARCH["pgvector — research retrieval"]
    GW --> RAW["Raw source snapshot storage"]
    AI --> MODEL["LLM provider"]
```

The .NET application owns data ingestion, persistence and as-of data access. Python computes statistical results and forecasts from typed inputs. The LLM explains computed facts and retrieved research; it does not invent prices or forecast outcomes.

## Planned technology stack

| Layer | Technologies |
| --- | --- |
| Frontend | React, TypeScript, Vite, Plotly.js, TanStack Query/Table, Zod |
| Application API and ingestion | C#, ASP.NET Core, BackgroundService, HttpClientFactory, EF Core, Npgsql |
| Analytics and AI | Python, FastAPI, Polars, NumPy, scikit-learn, statsmodels, sentence-transformers, Jupyter |
| Storage | PostgreSQL, pgvector, object storage for raw snapshots; optional TimescaleDB after benchmarking |
| Engineering and testing | Docker Compose, pytest, xUnit, integration tests, Playwright |

## Engineering approach

- Provider-independent market data, research and analytics contracts; PostgreSQL first, SQL Server planned next, with other engines evaluated later.
- Track available-at timestamps and data vintages to avoid look-ahead leakage and reproduce historical analysis.
- Compare forecasts using rolling-origin evaluation and MAE/RMSE against naive baselines; evaluate anomaly detection on labeled synthetic data.
- Preserve source licensing, provenance and data freshness. Use public or synthetic datasets only.

## Initial milestone

Ingest a synthetic daily WTI-like series into PostgreSQL through a .NET adapter, compute rolling statistics in Python, and display a chart with an injected anomaly in React.

This project is a research and engineering demonstration, not a trading platform or investment recommendation service. Source code and implementation documentation will be added incrementally.
