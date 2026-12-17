using System.Text.Json;

namespace MarketMind.Application.Serialization;

/// <summary>Shared JSON options for the .NET <-> Python typed contract and stored results.</summary>
public static class AnalyticsJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new DecimalStringJsonConverter());
        return options;
    }
}
