namespace MarketMind.Infrastructure.AI;

public sealed record AiClientOptions(string BaseUrl, string ServiceToken, int TimeoutSeconds);
