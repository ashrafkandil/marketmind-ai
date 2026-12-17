import { z } from 'zod';

export const instrumentSchema = z.object({
  id: z.string(),
  sourceName: z.string(),
  sourceSeriesId: z.string(),
  commodity: z.string(),
  unit: z.string(),
  currency: z.string(),
  frequency: z.string(),
  timezone: z.string(),
  isSimulated: z.boolean(),
  dataLabel: z.string(),
});
export type Instrument = z.infer<typeof instrumentSchema>;

export const observationSchema = z.object({
  observedAt: z.string(),
  availableAt: z.string(),
  vintageId: z.string(),
  /** Exact decimal value serialized as a string by the API. */
  value: z.string(),
  sourceSnapshotId: z.string(),
});
export type Observation = z.infer<typeof observationSchema>;

export const freshnessSchema = z.object({
  latestObservedAt: z.string().nullable(),
  latestAvailableAt: z.string().nullable(),
  ageHours: z.number().nullable(),
  isStale: z.boolean(),
  staleAfterHours: z.number(),
  isSimulated: z.boolean(),
  dataLabel: z.string(),
  observationCount: z.number(),
});
export type Freshness = z.infer<typeof freshnessSchema>;

export const observationsResponseSchema = z.object({
  instrument: instrumentSchema,
  from: z.string().nullable(),
  to: z.string().nullable(),
  asOf: z.string(),
  frequency: z.string(),
  units: z.object({
    unit: z.string(),
    currency: z.string(),
    frequency: z.string(),
    timezone: z.string(),
  }),
  freshness: freshnessSchema,
  observations: z.array(observationSchema),
});
export type ObservationsResponse = z.infer<typeof observationsResponseSchema>;

export const anomalySchema = z.object({
  observedAt: z.string(),
  date: z.string(),
  method: z.string(),
  score: z.number(),
  threshold: z.number(),
  modelVersion: z.string(),
  explanation: z.string(),
});
export type Anomaly = z.infer<typeof anomalySchema>;

export const anomaliesResponseSchema = z.object({
  instrumentId: z.string(),
  method: z.string(),
  modelVersion: z.string().nullable(),
  analysisRunId: z.string().nullable(),
  computedAt: z.string().nullable(),
  inputCutoff: z.string().nullable(),
  dataLabel: z.string().nullable(),
  anomalies: z.array(anomalySchema),
});
export type AnomaliesResponse = z.infer<typeof anomaliesResponseSchema>;

export const rollingPointSchema = z.object({
  observedAt: z.string(),
  logReturn: z.number().nullable(),
  rollingPriceMean: z.number().nullable(),
  rollingPriceStd: z.number().nullable(),
  rollingMean: z.number().nullable(),
  rollingStd: z.number().nullable(),
  baselineMedian: z.number().nullable(),
  baselineMad: z.number().nullable(),
  scale: z.number().nullable(),
  scaleMethod: z.string(),
  modifiedZScore: z.number().nullable(),
  isAnomaly: z.boolean(),
  isGapReturn: z.boolean(),
  windowObservations: z.number(),
  missingInBaselineWindow: z.number(),
});
export type RollingPoint = z.infer<typeof rollingPointSchema>;

export const rollingAnomalySchema = z.object({
  observedAt: z.string(),
  date: z.string(),
  score: z.number(),
  threshold: z.number(),
  explanation: z.string(),
});
export type RollingAnomaly = z.infer<typeof rollingAnomalySchema>;

export const analyticsResponseSchema = z.object({
  instrumentId: z.string(),
  method: z.string(),
  modelVersion: z.string(),
  analysisRunId: z.string(),
  computedAt: z.string(),
  inputCutoff: z.string(),
  observationCount: z.number(),
  anomalyCount: z.number(),
  dataLabel: z.string(),
  missingSessions: z.array(z.string()),
  points: z.array(rollingPointSchema),
  anomalies: z.array(rollingAnomalySchema),
});
export type AnalyticsResponse = z.infer<typeof analyticsResponseSchema>;
