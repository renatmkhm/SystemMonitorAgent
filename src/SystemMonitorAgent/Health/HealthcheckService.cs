using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using SystemMonitorAgent.Configuration;
using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Health;

public sealed class HealthcheckService : BackgroundService
{
    private readonly AgentSettings _settings;
    private readonly AgentHealthState _healthState;
    private readonly ILogger<HealthcheckService> _logger;
    private TcpListener? _listener;

    public HealthcheckService(
        AgentSettings settings,
        AgentHealthState healthState,
        ILogger<HealthcheckService> logger)
    {
        _settings = settings;
        _healthState = healthState;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _listener = new TcpListener(IPAddress.Loopback, _settings.Healthcheck.Port);
        _listener.Start();
        _logger.LogInformation("Healthcheck endpoint started at http://localhost:{Port}/health.", _settings.Healthcheck.Port);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(stoppingToken);
                _ = Task.Run(() => HandleClientAsync(client, stoppingToken), CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _listener.Stop();
            _logger.LogInformation("Healthcheck endpoint stopped.");
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var ownedClient = client;
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);

        var requestLine = await reader.ReadLineAsync(cancellationToken);
        var isHealth = requestLine?.StartsWith("GET /health ", StringComparison.OrdinalIgnoreCase) == true;
        var status = isHealth ? "200 OK" : "404 Not Found";
        var body = isHealth
            ? JsonSerializer.Serialize(_healthState.GetSnapshot(), AgentJson.Options)
            : "{\"error\":\"not found\"}";
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var headers = string.Join("\r\n",
            $"HTTP/1.1 {status}",
            "Content-Type: application/json; charset=utf-8",
            $"Content-Length: {bodyBytes.Length}",
            "Connection: close",
            "\r\n");

        var headerBytes = Encoding.ASCII.GetBytes(headers);
        await stream.WriteAsync(headerBytes, cancellationToken);
        await stream.WriteAsync(bodyBytes, cancellationToken);
    }
}
