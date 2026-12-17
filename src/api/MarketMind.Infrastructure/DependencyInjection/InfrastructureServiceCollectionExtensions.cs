using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Contracts.Ingestion;
using MarketMind.Application.Contracts.Storage;
using MarketMind.Infrastructure.AI;
using MarketMind.Infrastructure.Ingestion;
using MarketMind.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MarketMind.Infrastructure.DependencyInjection;

public static class InfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Registers storage, allowlisted ingestion adapters/normalizers and the
    /// typed HttpClient for the private Python analytics API.
    /// </summary>
    public static IServiceCollection AddMarketMindInfrastructure(
        this IServiceCollection services,
        IngestionOptions ingestionOptions,
        string workspaceRoot,
        AiClientOptions aiOptions)
    {
        services.AddSingleton(ingestionOptions);
        services.AddSingleton(aiOptions);
        services.TryAddSingleton(TimeProvider.System);

        var rawDirectory = Path.IsPathRooted(ingestionOptions.RawSnapshotDirectory)
            ? ingestionOptions.RawSnapshotDirectory
            : Path.Combine(workspaceRoot, ingestionOptions.RawSnapshotDirectory);
        services.AddSingleton<IRawSnapshotStorage>(_ => new FileSystemRawSnapshotStorage(rawDirectory));

        var timeProvider = TimeProvider.System;
        var adapters = new List<ISourceAdapter>();
        var normalizers = new List<ISourceNormalizer>();
        if (ingestionOptions.Sources.TryGetValue(SyntheticWtiSourceAdapter.SyntheticSourceName, out var synthetic) &&
            !string.IsNullOrWhiteSpace(synthetic.FilePath))
        {
            adapters.Add(new SyntheticWtiSourceAdapter(synthetic, ingestionOptions.MaxSnapshotBytes, workspaceRoot, timeProvider));
            normalizers.Add(new SyntheticCsvNormalizer());
        }

        services.AddSingleton<ISourceAdapterRegistry>(new SourceAdapterRegistry(adapters));
        services.AddSingleton<ISourceNormalizerRegistry>(new SourceNormalizerRegistry(normalizers));

        services.AddHttpClient<ITimeSeriesAnalyticsClient, PythonAnalyticsClient>(client =>
        {
            if (!Uri.TryCreate(aiOptions.BaseUrl, UriKind.Absolute, out var baseUri))
            {
                throw new InvalidOperationException("Ai:BaseUrl must be an absolute HTTP(S) URI.");
            }

            client.BaseAddress = baseUri;
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(aiOptions.TimeoutSeconds, 1, 300));
        });

        return services;
    }
}
