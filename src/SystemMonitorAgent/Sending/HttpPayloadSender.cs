using System.Net.Http.Json;
using SystemMonitorAgent.Configuration;
using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Sending;

public sealed class HttpPayloadSender : IPayloadSender
{
    private readonly HttpClient _httpClient;
    private readonly AgentSettings _settings;

    public HttpPayloadSender(HttpClient httpClient, AgentSettings settings)
    {
        _httpClient = httpClient;
        _settings = settings;
    }

    public async Task<SendResult> SendAsync(MonitorPayload payload, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(_settings.HttpTimeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                _settings.ApiUrl,
                payload,
                AgentJson.Options,
                linked.Token);

            if (response.IsSuccessStatusCode)
            {
                return SendResult.Success();
            }

            return SendResult.Failure($"HTTP API returned {(int)response.StatusCode} {response.ReasonPhrase}.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return SendResult.Failure($"HTTP request timed out after {_settings.HttpTimeoutSeconds} seconds.");
        }
        catch (HttpRequestException ex)
        {
            return SendResult.Failure($"HTTP request failed: {ex.Message}");
        }
    }
}
