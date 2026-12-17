namespace MarketMind.Api.Configuration;

public sealed class PersistenceOptions
{
    public string Provider { get; set; } = "PostgreSql";

    public string? ConnectionString { get; set; }

    public bool AutoMigrate { get; set; }

    public bool RequireVectorSearch { get; set; }

    public double StaleAfterHours { get; set; } = 72;

    /// <summary>
    /// Required capabilities come from the Persistence:RequiredCapabilities configuration section.
    /// The default stays empty because the configuration binder appends to existing list items.
    /// </summary>
    public List<string> RequiredCapabilities { get; set; } = [];
}

public sealed class AiOptions
{
    public string BaseUrl { get; set; } = "http://127.0.0.1:8091";

    public int TimeoutSeconds { get; set; } = 30;

    public int RollingWindow { get; set; } = 20;

    public int BaselineWindow { get; set; } = 60;

    public double Threshold { get; set; } = 3.5;

    public int MinBaselineObservations { get; set; } = 30;

    /// <summary>Populated from MARKETMIND_AI_TOKEN. Never logged or returned.</summary>
    public string ServiceToken { get; set; } = string.Empty;
}

public sealed class SecurityOptions
{
    /// <summary>Populated from MARKETMIND_ADMIN_KEY. Never logged or returned.</summary>
    public string AdminApiKey { get; set; } = string.Empty;
}
