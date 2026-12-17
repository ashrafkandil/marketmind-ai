import { useEffect, useRef } from 'react';
import Plotly from 'plotly.js-dist-min';
import type { AnalyticsResponse, AnomaliesResponse, ObservationsResponse } from '../api/schemas';

interface PriceChartProps {
  observations: ObservationsResponse;
  analytics: AnalyticsResponse;
  anomalies: AnomaliesResponse;
}

export function PriceChart({ observations, analytics, anomalies }: PriceChartProps): React.JSX.Element {
  const containerRef = useRef<HTMLDivElement | null>(null);

  useEffect(() => {
    const element = containerRef.current;
    if (element === null) {
      return;
    }

    const dates = observations.observations.map((item) => item.observedAt.slice(0, 10));
    const prices = observations.observations.map((item) => Number(item.value));
    const rollingDates = analytics.points.map((point) => point.observedAt.slice(0, 10));
    const rollingMeans = analytics.points.map((point) => point.rollingPriceMean);
    const priceByDate = new Map(dates.map((date, index) => [date, prices[index]]));
    const anomalyDates = anomalies.anomalies.map((anomaly) => anomaly.date);
    const anomalyPrices = anomalyDates.map((date) => priceByDate.get(date) ?? null);
    const anomalyAnnotations = anomalyDates.map((date, index) => ({
      x: date,
      y: anomalyPrices[index],
      text: 'ANOMALY',
      showarrow: true,
      arrowhead: 2,
      arrowcolor: '#b42318',
      ax: 0,
      ay: -28,
      font: { color: '#b42318', size: 12 },
    }));

    const traces = [
      {
        type: 'scatter',
        mode: 'lines',
        name: 'Simulated WTI daily price',
        x: dates,
        y: prices,
        line: { color: '#1f5f8b', width: 2 },
        hovertemplate: '%{x}<br>%{y:.2f}<extra>Price</extra>',
      },
      {
        type: 'scatter',
        mode: 'lines',
        name: '20-session rolling mean',
        x: rollingDates,
        y: rollingMeans,
        line: { color: '#d98e04', width: 1.5, dash: 'dot' },
        hovertemplate: '%{x}<br>%{y:.2f}<extra>Rolling mean</extra>',
      },
      {
        type: 'scatter',
        mode: 'markers',
        name: 'Flagged anomaly',
        x: anomalyDates,
        y: anomalyPrices,
        marker: {
          color: '#b42318',
          size: 13,
          symbol: 'x',
          line: { color: '#ffffff', width: 1 },
        },
        hovertemplate: '%{x}<br>%{y:.2f}<extra>Flagged anomaly</extra>',
      },
    ];

    const layout = {
      autosize: true,
      margin: { l: 64, r: 24, t: 24, b: 56 },
      paper_bgcolor: '#ffffff',
      plot_bgcolor: '#ffffff',
      font: { family: 'system-ui, -apple-system, Segoe UI, sans-serif', size: 12, color: '#1f2933' },
      hovermode: 'x unified',
      showlegend: true,
      legend: { orientation: 'h', x: 0, y: 1.14 },
      annotations: anomalyAnnotations,
      xaxis: { type: 'date', title: { text: 'Observation date (UTC)' }, gridcolor: '#e4e7eb' },
      yaxis: {
        title: { text: `${observations.units.unit} (${observations.units.currency}) — simulated` },
        gridcolor: '#e4e7eb',
        rangemode: 'tozero',
      },
    };

    const config = { responsive: true, displaylogo: false, displayModeBar: false };
    void Plotly.react(element, traces, layout, config);

    return () => {
      Plotly.purge(element);
    };
  }, [observations, analytics, anomalies]);

  return (
    <div
      ref={containerRef}
      className="chart"
      data-testid="price-chart"
      aria-label="Simulated WTI daily price chart with rolling mean and flagged anomaly"
    />
  );
}
