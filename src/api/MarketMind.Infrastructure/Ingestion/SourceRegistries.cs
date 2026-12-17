using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Ingestion;

namespace MarketMind.Infrastructure.Ingestion;

/// <summary>Allowlist registry of source adapters. Unknown sources are rejected with 400.</summary>
public sealed class SourceAdapterRegistry : ISourceAdapterRegistry
{
    private readonly Dictionary<string, ISourceAdapter> _adapters;

    public SourceAdapterRegistry(IEnumerable<ISourceAdapter> adapters)
    {
        _adapters = adapters.ToDictionary(a => a.SourceName, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<string> SourceNames => _adapters.Keys.OrderBy(name => name, StringComparer.Ordinal).ToList();

    public ISourceAdapter Get(string sourceName)
    {
        if (string.IsNullOrWhiteSpace(sourceName) ||
            !_adapters.TryGetValue(sourceName.Trim(), out var adapter))
        {
            throw new ValidationException($"Source '{sourceName}' is not in the ingestion allowlist.");
        }

        return adapter;
    }

    public void ValidateRequest(string sourceName, IReadOnlyList<string> seriesIds)
    {
        var adapter = Get(sourceName);
        if (seriesIds.Count == 0)
        {
            throw new ValidationException("At least one series id is required.");
        }

        if (seriesIds.Count != 1)
        {
            throw new ValidationException("The first milestone supports one series id per ingestion request.");
        }

        foreach (var seriesId in seriesIds)
        {
            if (!adapter.SupportedSeriesIds.Contains(seriesId, StringComparer.Ordinal))
            {
                throw new ValidationException($"Series id '{seriesId}' is not supported by source '{adapter.SourceName}'.");
            }
        }
    }
}

public sealed class SourceNormalizerRegistry : ISourceNormalizerRegistry
{
    private readonly Dictionary<string, ISourceNormalizer> _normalizers;

    public SourceNormalizerRegistry(IEnumerable<ISourceNormalizer> normalizers)
    {
        _normalizers = normalizers.ToDictionary(n => n.SourceName, StringComparer.OrdinalIgnoreCase);
    }

    public ISourceNormalizer Get(string sourceName)
    {
        if (string.IsNullOrWhiteSpace(sourceName) ||
            !_normalizers.TryGetValue(sourceName.Trim(), out var normalizer))
        {
            throw new ValidationException($"No normalizer is registered for source '{sourceName}'.");
        }

        return normalizer;
    }
}
