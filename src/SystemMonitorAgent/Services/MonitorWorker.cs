using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SystemMonitorAgent.Collection;
using SystemMonitorAgent.Configuration;
using SystemMonitorAgent.Health;
using SystemMonitorAgent.Models;
using SystemMonitorAgent.Retry;
using SystemMonitorAgent.Sending;

namespace SystemMonitorAgent.Services;

public sealed class MonitorWorker : BackgroundService
{
    private readonly AgentSettings _settings;
    private readonly IStartupWarnings _startupWarnings;
    private readonly ISystemInfoCollector _collector;
    private readonly IPayloadSender _sender;
    private readonly BoundedRetryQueue _retryQueue;
    private readonly AgentHealthState _healthState;
    private readonly ILogger<MonitorWorker> _logger;

    public MonitorWorker(
        AgentSettings settings,
        IStartupWarnings startupWarnings,
        ISystemInfoCollector collector,
        IPayloadSender sender,
        BoundedRetryQueue retryQueue,
        AgentHealthState healthState,
        ILogger<MonitorWorker> logger)
    {
        _settings = settings;
        _startupWarnings = startupWarnings;
        _collector = collector;
        _sender = sender;
        _retryQueue = retryQueue;
        _healthState = healthState;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("System Monitor Agent started.");
        foreach (var warning in _startupWarnings.Warnings)
        {
            _logger.LogWarning("Configuration warning: {Warning}", warning);
        }

        try
        {
            await RunCycleAsync(stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_settings.CollectionIntervalSeconds));

            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                await RunCycleAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _logger.LogInformation("System Monitor Agent stopped.");
        }
    }

    private async Task RunCycleAsync(CancellationToken stoppingToken)
    {
        try
        {
            await FlushRetryQueueAsync(stoppingToken);
            var payload = await _collector.CollectAsync(stoppingToken);
            var result = await _sender.SendAsync(payload, stoppingToken);

            if (result.Succeeded)
            {
                _healthState.MarkSendSuccess(DateTimeOffset.UtcNow);
                _healthState.SetRetryQueueLength(_retryQueue.Count);
                _logger.LogInformation("Monitoring payload was sent successfully.");
                return;
            }

            HandleFailedSend(payload, result.ErrorMessage ?? "Unknown HTTP error.");
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _healthState.MarkSendFailure(ex.Message);
            _logger.LogError(ex, "Monitoring cycle failed.");
        }
    }

    private async Task FlushRetryQueueAsync(CancellationToken stoppingToken)
    {
        while (_retryQueue.TryDequeue(out var payload))
        {
            var result = await _sender.SendAsync(payload!, stoppingToken);
            if (result.Succeeded)
            {
                _healthState.MarkSendSuccess(DateTimeOffset.UtcNow);
                _logger.LogInformation("Queued monitoring payload was sent successfully.");
                continue;
            }

            HandleFailedSend(payload!, result.ErrorMessage ?? "Unknown HTTP error.");
            break;
        }

        _healthState.SetRetryQueueLength(_retryQueue.Count);
    }

    private void HandleFailedSend(MonitorPayload payload, string errorMessage)
    {
        _healthState.MarkSendFailure(errorMessage);
        _logger.LogError("Monitoring payload send failed: {ErrorMessage}", errorMessage);

        if (!_retryQueue.TryEnqueue(payload))
        {
            _logger.LogError("Retry queue is full. Payload collected at {CollectedAtUtc} was dropped.", payload.CollectedAtUtc);
        }

        _healthState.SetRetryQueueLength(_retryQueue.Count);
    }
}
