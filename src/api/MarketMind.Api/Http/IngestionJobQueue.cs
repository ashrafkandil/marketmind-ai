using System.Threading.Channels;
using MarketMind.Application.Contracts.Ingestion;

namespace MarketMind.Api.Http;

/// <summary>In-process queue between the admin endpoint and the ingestion BackgroundService.</summary>
public sealed class IngestionJobQueue : IIngestionJobQueue
{
    private readonly Channel<IngestionJob> _channel = Channel.CreateUnbounded<IngestionJob>(
        new UnboundedChannelOptions { SingleReader = true, SingleWriter = false });

    public ValueTask EnqueueAsync(IngestionJob job, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(job, cancellationToken);

    public IAsyncEnumerable<IngestionJob> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
