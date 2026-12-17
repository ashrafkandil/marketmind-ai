import { z } from 'zod';
import {
  analyticsResponseSchema,
  anomaliesResponseSchema,
  instrumentSchema,
  observationsResponseSchema,
} from './schemas';
import type {
  AnalyticsResponse,
  AnomaliesResponse,
  Instrument,
  ObservationsResponse,
} from './schemas';

export const DEFAULT_METHOD = 'robust-zscore-mad-returns-v1';

const apiBase = (import.meta.env.VITE_API_BASE_URL as string | undefined) ?? '';

async function fetchJson<T>(path: string, schema: z.ZodType<T>, signal?: AbortSignal): Promise<T> {
  const response = await fetch(`${apiBase}${path}`, {
    signal,
    headers: { Accept: 'application/json' },
  });

  if (!response.ok) {
    let detail = `HTTP ${response.status}`;
    try {
      const body: unknown = await response.json();
      if (
        typeof body === 'object' &&
        body !== null &&
        'detail' in body &&
        typeof (body as { detail?: unknown }).detail === 'string'
      ) {
        detail = `HTTP ${response.status}: ${(body as { detail: string }).detail}`;
      }
    } catch {
      // Keep the status code when the body is not JSON.
    }
    throw new Error(`Request to ${path} failed (${detail}).`);
  }

  const parsed = schema.safeParse(await response.json());
  if (!parsed.success) {
    throw new Error(`Response from ${path} did not match the expected contract.`);
  }
  return parsed.data;
}

export function fetchInstruments(signal?: AbortSignal): Promise<Instrument[]> {
  return fetchJson('/instruments', z.array(instrumentSchema), signal);
}

export function fetchObservations(instrumentId: string, signal?: AbortSignal): Promise<ObservationsResponse> {
  return fetchJson(
    `/series/${encodeURIComponent(instrumentId)}/observations?frequency=daily`,
    observationsResponseSchema,
    signal,
  );
}

export function fetchAnomalies(
  instrumentId: string,
  method: string,
  signal?: AbortSignal,
): Promise<AnomaliesResponse> {
  return fetchJson(
    `/anomalies?instrument=${encodeURIComponent(instrumentId)}&method=${encodeURIComponent(method)}`,
    anomaliesResponseSchema,
    signal,
  );
}

export function fetchAnalytics(
  instrumentId: string,
  method: string,
  signal?: AbortSignal,
): Promise<AnalyticsResponse> {
  return fetchJson(
    `/series/${encodeURIComponent(instrumentId)}/analytics?method=${encodeURIComponent(method)}`,
    analyticsResponseSchema,
    signal,
  );
}
