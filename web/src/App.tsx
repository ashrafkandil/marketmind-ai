import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import {
  DEFAULT_METHOD,
  fetchAnalytics,
  fetchAnomalies,
  fetchInstruments,
  fetchObservations,
} from './api/client';
import { AnomaliesTable } from './components/AnomaliesTable';
import { PriceChart } from './components/PriceChart';

function formatNumber(value: number | null | undefined, digits = 2): string {
  if (value === null || value === undefined || Number.isNaN(value)) {
    return '—';
  }
  return value.toFixed(digits);
}

export function App(): React.JSX.Element {
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const instrumentsQuery = useQuery({
    queryKey: ['instruments'],
    queryFn: ({ signal }) => fetchInstruments(signal),
  });

  const instruments = instrumentsQuery.data ?? [];
  const activeInstrument =
    instruments.find((instrument) => instrument.id === selectedId) ?? instruments[0] ?? null;
  const activeId = activeInstrument?.id ?? null;

  const observationsQuery = useQuery({
    queryKey: ['observations', activeId],
    enabled: activeId !== null,
    retry: false,
    queryFn: ({ signal }) => {
      if (activeId === null) {
        return Promise.reject(new Error('No instrument selected.'));
      }
      return fetchObservations(activeId, signal);
    },
  });

  const analyticsQuery = useQuery({
    queryKey: ['analytics', activeId, DEFAULT_METHOD],
    enabled: activeId !== null,
    retry: false,
    queryFn: ({ signal }) => {
      if (activeId === null) {
        return Promise.reject(new Error('No instrument selected.'));
      }
      return fetchAnalytics(activeId, DEFAULT_METHOD, signal);
    },
  });

  const anomaliesQuery = useQuery({
    queryKey: ['anomalies', activeId, DEFAULT_METHOD],
    enabled: activeId !== null,
    retry: false,
    queryFn: ({ signal }) => {
      if (activeId === null) {
        return Promise.reject(new Error('No instrument selected.'));
      }
      return fetchAnomalies(activeId, DEFAULT_METHOD, signal);
    },
  });

  const observations = observationsQuery.data;
  const analytics = analyticsQuery.data;
  const anomalies = anomaliesQuery.data;
  const freshness = observations?.freshness;
  const latestPoint = observations?.observations.at(-1);
  const latestRollingPoint = analytics?.points.at(-1);
  const latestClose = latestPoint ? Number(latestPoint.value) : null;

  return (
    <div className="page">
      <header className="header">
        <div>
          <h1>MarketMind AI</h1>
          <p className="subtitle">
            Evidence-based commodity market intelligence — first milestone: synthetic daily WTI-like series
          </p>
        </div>
        {freshness ? (
          <div className="badges">
            <span className="badge badge-simulated" data-testid="data-label">
              {freshness.dataLabel}
            </span>
            <span className={`badge ${freshness.isStale ? 'badge-stale' : 'badge-fresh'}`} data-testid="freshness-badge">
              {freshness.isStale ? 'STALE / HISTORICAL' : 'FRESH'}
            </span>
          </div>
        ) : null}
      </header>

      {instrumentsQuery.isLoading ? <p className="muted">Loading instruments…</p> : null}

      {instrumentsQuery.isError ? (
        <div className="error-box" role="alert">
          <strong>The API could not be reached.</strong>
          <p>{instrumentsQuery.error instanceof Error ? instrumentsQuery.error.message : 'Unknown error.'}</p>
          <p className="muted">
            Start PostgreSQL, the .NET API and the Python analytics service, then run the ingestion job
            (see README).
          </p>
        </div>
      ) : null}

      {instrumentsQuery.isSuccess && instruments.length === 0 ? (
        <div className="error-box" role="alert">
          <strong>No instruments have been ingested yet.</strong>
          <p>
            Run the admin ingestion job: <code>POST /ingestion/runs</code> with{' '}
            <code>{'{"source":"synthetic-wti","seriesIds":["SYN-WTI-DAILY"]}'}</code> and header{' '}
            <code>X-Admin-Key</code>.
          </p>
        </div>
      ) : null}

      {activeInstrument !== null ? (
        <>
          <section className="toolbar">
            <label htmlFor="instrument-select">Series</label>
            <select
              id="instrument-select"
              value={activeInstrument.id}
              onChange={(event) => setSelectedId(event.target.value)}
            >
              {instruments.map((instrument) => (
                <option key={instrument.id} value={instrument.id}>
                  {instrument.commodity} — {instrument.sourceSeriesId} ({instrument.frequency}, {instrument.unit})
                </option>
              ))}
            </select>
            <span className="muted">
              {activeInstrument.currency} · {activeInstrument.timezone} · source {activeInstrument.sourceName}
            </span>
          </section>

          {observationsQuery.isError ? (
            <div className="error-box" role="alert">
              <strong>Observations could not be loaded.</strong>
              <p>{observationsQuery.error instanceof Error ? observationsQuery.error.message : 'Unknown error.'}</p>
            </div>
          ) : null}

          {observations && freshness ? (
            <>
              <section className="stats" aria-label="Summary statistics">
                <div className="stat-card">
                  <span className="stat-label">Latest close (simulated)</span>
                  <span className="stat-value">{formatNumber(latestClose)}</span>
                  <span className="stat-note">
                    {latestPoint ? `${latestPoint.observedAt.slice(0, 10)} · ${observations.units.unit}` : 'No data'}
                  </span>
                </div>
                <div className="stat-card">
                  <span className="stat-label">20-session rolling mean</span>
                  <span className="stat-value">{formatNumber(latestRollingPoint?.rollingPriceMean)}</span>
                  <span className="stat-note">Causal window includes current session</span>
                </div>
                <div className="stat-card">
                  <span className="stat-label">Trailing baseline MAD (returns)</span>
                  <span className="stat-value">
                    {latestRollingPoint ? formatNumber(latestRollingPoint.baselineMad, 6) : '—'}
                  </span>
                  <span className="stat-note">
                    Scale method: {latestRollingPoint?.scaleMethod ?? '—'}
                  </span>
                </div>
                <div className="stat-card">
                  <span className="stat-label">Flagged anomalies</span>
                  <span className="stat-value">{anomalies?.anomalies.length ?? analytics?.anomalyCount ?? 0}</span>
                  <span className="stat-note">
                    {anomalies?.modelVersion ?? analytics?.modelVersion ?? '—'}
                  </span>
                </div>
              </section>

              {anomalies && anomalies.anomalies.length > 0 ? (
                <div className="anomaly-alert" data-testid="anomaly-alert" role="status">
                  <strong>Anomaly flagged:</strong>{' '}
                  {anomalies.anomalies
                    .map(
                      (anomaly) =>
                        `${anomaly.date} (modified z-score ${anomaly.score.toFixed(2)} vs threshold ${anomaly.threshold.toFixed(2)})`,
                    )
                    .join('; ')}
                  <p className="muted">
                    Injected ground-truth anomaly in the synthetic sample: 2026-06-17 (persistent +17% level shift).
                  </p>
                </div>
              ) : null}

              <section className="panel">
                <h2>Daily price, rolling mean and anomaly flags</h2>
                {observationsQuery.isLoading || analyticsQuery.isLoading || anomaliesQuery.isLoading ? (
                  <p className="muted">Loading chart…</p>
                ) : null}
                {analyticsQuery.isError || anomaliesQuery.isError ? (
                  <p className="inline-warning">
                    Analysis results are not available yet:{' '}
                    {analyticsQuery.error instanceof Error
                      ? analyticsQuery.error.message
                      : anomaliesQuery.error instanceof Error
                        ? anomaliesQuery.error.message
                        : 'unknown error'}
                    . The ingestion job runs analysis automatically after persisted data is committed.
                  </p>
                ) : null}
                {observations && analytics && anomalies ? (
                  <PriceChart observations={observations} analytics={analytics} anomalies={anomalies} />
                ) : null}
                <p className="chart-note">
                  {observations.observations.length} observations · latest observation{' '}
                  {freshness.latestObservedAt?.slice(0, 10) ?? '—'} · latest available{' '}
                  {freshness.latestAvailableAt ?? '—'} · stale after {freshness.staleAfterHours} h · age{' '}
                  {formatNumber(freshness.ageHours, 1)} h
                </p>
              </section>

              <section className="panel">
                <h2>Flagged anomalies</h2>
                {anomalies && anomalies.anomalies.length > 0 ? (
                  <AnomaliesTable anomalies={anomalies.anomalies} />
                ) : (
                  <p className="muted">No anomalies were flagged.</p>
                )}
                <p className="method-note">
                  Method: robust modified z-score on daily log returns. Baseline: trailing 60-session median and
                  MAD computed only from returns strictly before each session; anomaly when |modified z-score| &gt;
                  3.5. Zero MAD falls back to mean absolute deviation; zero-variation baselines produce no score.
                  Missing weekdays are reported, never forward-filled.
                </p>
              </section>
            </>
          ) : observationsQuery.isLoading ? (
            <p className="muted">Loading observations…</p>
          ) : null}
        </>
      ) : null}

      <footer className="footer">
        <p>
          MarketMind AI is a research and engineering demonstration. All prices shown are{' '}
          <strong>simulated synthetic data</strong> (CC0-1.0), not real market observations. Nothing here is
          financial advice or a trading recommendation.
        </p>
      </footer>
    </div>
  );
}
