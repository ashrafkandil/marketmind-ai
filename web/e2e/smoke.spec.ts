import { expect, test } from '@playwright/test';

test('dashboard renders the simulated WTI chart and the injected anomaly', async ({ page }) => {
  await page.goto('/');

  await expect(page.getByTestId('data-label')).toContainText('SIMULATED DATA');
  await expect(page.getByTestId('freshness-badge')).toBeVisible();
  await expect(page.getByTestId('price-chart')).toBeVisible();

  // Plotly renders three traces: price, rolling mean and anomaly markers.
  // Plotly adds the js-plotly-plot class to the chart container element itself.
  const plot = page.locator('[data-testid="price-chart"]');
  await expect(plot).toHaveClass(/js-plotly-plot/);
  await expect(plot.locator('.scatterlayer .trace')).toHaveCount(3);
  await expect(plot.locator('.annotation-text')).toContainText('ANOMALY');

  // The injected anomaly date from samples/synthetic-wti-metadata.json.
  await expect(page.getByTestId('anomaly-alert')).toContainText('2026-06-17');
  await expect(page.getByTestId('anomalies-table')).toContainText('2026-06-17');
  await expect(page.locator('[data-testid="anomalies-table"] tbody tr')).toHaveCount(1);

  // The disclaimers stay visible.
  await expect(page.locator('footer')).toContainText('simulated synthetic data');
  await expect(page.locator('footer')).toContainText('financial advice');
});
