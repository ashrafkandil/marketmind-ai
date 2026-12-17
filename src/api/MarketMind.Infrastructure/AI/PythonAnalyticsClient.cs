using System.Net.Http.Json;
using System.Text.Json;
using MarketMind.Application.Common;
using MarketMind.Application.Contracts.Analytics;
using MarketMind.Application.Serialization;

namespace MarketMind.Infrastructure.AI;

/// <summary>
/// HttpClientFactory typed client for the private Python analytics service.
/// Sends the shared service token and validates the typed response shape.
/// </summary>
public sealed class PythonAnalyticsClient : ITimeSeriesAnalyticsClient
{
    private readonly HttpClient _httpClient;
    private readonly AiClientOptions _options;

    public PythonAnalyticsClient(HttpClient httpClient, AiClientOptions options)
    {
        _httpClient = httpClient;
        _options = options;
    }

    public async Task<RollingAnalyticsResponse> ComputeRollingAsync(
        RollingAnalyticsRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_options.ServiceToken))
        {
            throw new AnalyticsServiceException("Analytics service token is not configured.");
        }

        using var message = new HttpRequestMessage(HttpMethod.Post, "/internal/v1/analytics/rolling");
        message.Headers.TryAddWithoutValidation("X-Internal-Token", _options.ServiceToken);
        message.Content = JsonContent.Create(request, options: AnalyticsJson.Options);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            throw new AnalyticsServiceException("Analytics service is unreachable.", ex);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new AnalyticsServiceException($"Analytics service returned HTTP {(int)response.StatusCode}.");
            }

            RollingAnalyticsResponse? parsed;
            try
            {
                parsed = await response.Content.ReadFromJsonAsync<RollingAnalyticsResponse>(AnalyticsJson.Options, cancellationToken);
            }
            catch (JsonException ex)
            {
                throw new AnalyticsServiceException("Analytics service returned an invalid payload.", ex);
            }

            if (parsed is null)
            {
                throw new AnalyticsServiceException("Analytics service returned an empty payload.");
            }

            if (!string.Equals(parsed.Method, request.Method, StringComparison.Ordinal))
            {
                throw new AnalyticsServiceException("Analytics service returned a different method.");
            }

            if (string.IsNullOrWhiteSpace(parsed.ModelVersion))
            {
                throw new AnalyticsServiceException("Analytics service returned no model version.");
            }

            return parsed;
        }
    }
}
