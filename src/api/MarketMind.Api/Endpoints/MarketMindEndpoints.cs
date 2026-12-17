using MarketMind.Api.Configuration;
using MarketMind.Api.Http;
using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Application.Contracts.Persistence;
using MarketMind.Application.UseCases.Queries;
using MarketMind.Domain.Ingestion;
using MarketMind.Infrastructure.Ingestion;
using Microsoft.AspNetCore.Http;

namespace MarketMind.Api.Endpoints;

public sealed record IngestionRunRequest(string? Source, IReadOnlyList<string>? SeriesIds);

public static class MarketMindEndpoints
{
    public static void MapMarketMindEndpoints(this WebApplication app)
    {
        app.MapGet("/health/live", () => Results.Ok(new { status = "ok" }));

        app.MapGet("/health/ready", async (
            IDatabaseCapabilities capabilities,
            PersistenceRequirements requirements,
            CancellationToken cancellationToken) =>
        {
            var report = await capabilities.ValidateReadinessAsync(requirements, cancellationToken);
            return report.IsReady
                ? Results.Ok(report)
                : Results.Json(report, statusCode: StatusCodes.Status503ServiceUnavailable);
        });

        app.MapGet("/diagnostics", (
            IDatabaseCapabilities capabilities,
            PersistenceRequirements requirements,
            PersistenceOptions persistence,
            AiOptions ai,
            AdminKeyValidator admin,
            ISourceAdapterRegistry adapters,
            IngestionOptions ingestion) =>
        {
            var current = capabilities.Current;
            var simulatedOnly = adapters.SourceNames.Count > 0 &&
                adapters.SourceNames.All(name => ingestion.Sources.TryGetValue(name, out var source) && source.IsSimulated);

            var diagnostics = new DiagnosticsDto(
                current.ProviderName,
                current.CapabilityVersion,
                current.SchemaVersion,
                current.AsDictionary(),
                requirements.RequiredCapabilities,
                persistence.StaleAfterHours,
                admin.IsConfigured,
                !string.IsNullOrWhiteSpace(ai.ServiceToken),
                ai.BaseUrl,
                adapters.SourceNames,
                simulatedOnly);

            return Results.Ok(diagnostics);
        });

        app.MapGet("/instruments", async (SeriesQueryService service, CancellationToken cancellationToken) =>
            Results.Ok(await service.ListInstrumentsAsync(cancellationToken)));

        app.MapGet("/series/{id:guid}/observations", async (
            Guid id,
            DateTimeOffset? from,
            DateTimeOffset? to,
            DateTimeOffset? asOf,
            string? frequency,
            SeriesQueryService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetObservationsAsync(id, from, to, asOf, frequency, cancellationToken)));

        app.MapGet("/series/{id:guid}/analytics", async (
            Guid id,
            string? method,
            SeriesQueryService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAnalyticsAsync(id, method, cancellationToken)));

        app.MapGet("/anomalies", async (
            Guid instrument,
            DateTimeOffset? from,
            DateTimeOffset? to,
            string? method,
            SeriesQueryService service,
            CancellationToken cancellationToken) =>
            Results.Ok(await service.GetAnomaliesAsync(instrument, from, to, method, cancellationToken)));

        app.MapPost("/ingestion/runs", async (
            HttpContext httpContext,
            IngestionRunRequest request,
            AdminKeyValidator admin,
            ISourceAdapterRegistry adapters,
            IIngestionJobQueue queue,
            IIngestionRunRepository runs,
            ITenantContext tenant,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            var denied = AuthorizeAdmin(httpContext, admin);
            if (denied is not null)
            {
                return denied;
            }

            var source = (request.Source ?? string.Empty).Trim();
            IReadOnlyList<string> rawSeriesIds = request.SeriesIds ?? Array.Empty<string>();
            var seriesIds = rawSeriesIds
                .Select(id => (id ?? string.Empty).Trim())
                .Where(id => id.Length > 0)
                .ToList();

            adapters.ValidateRequest(source, seriesIds);

            var runId = Guid.NewGuid();
            var run = IngestionRun.CreateQueued(runId, tenant.TenantId, source, seriesIds, timeProvider.GetUtcNow());
            await runs.AddAsync(run, cancellationToken);
            await queue.EnqueueAsync(new IngestionJob(runId, source, seriesIds), cancellationToken);

            var payload = new IngestionAcceptedResponse(runId, "queued", $"/ingestion/runs/{runId}");
            return Results.Accepted($"/ingestion/runs/{runId}", payload);
        });

        app.MapGet("/ingestion/runs/{id:guid}", async (
            Guid id,
            HttpContext httpContext,
            AdminKeyValidator admin,
            SeriesQueryService service,
            CancellationToken cancellationToken) =>
        {
            var denied = AuthorizeAdmin(httpContext, admin);
            return denied ?? Results.Ok(await service.GetIngestionRunAsync(id, cancellationToken));
        });
    }

    private static IResult? AuthorizeAdmin(HttpContext httpContext, AdminKeyValidator admin)
    {
        if (!admin.IsConfigured)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Admin API is not configured",
                detail: "Set MARKETMIND_ADMIN_KEY to enable admin endpoints.");
        }

        var provided = httpContext.Request.Headers["X-Admin-Key"].FirstOrDefault();
        if (!admin.IsValid(provided))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Unauthorized",
                detail: "A valid X-Admin-Key header is required.");
        }

        return null;
    }
}
