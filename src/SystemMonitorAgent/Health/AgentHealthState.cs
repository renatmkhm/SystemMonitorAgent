namespace SystemMonitorAgent.Health;

public sealed class AgentHealthState
{
    private readonly object _sync = new();
    private DateTimeOffset? _lastSuccessfulSendUtc;
    private string? _lastError;
    private int _retryQueueLength;

    public void SetRetryQueueLength(int retryQueueLength)
    {
        lock (_sync)
        {
            _retryQueueLength = retryQueueLength;
        }
    }

    public void MarkSendSuccess(DateTimeOffset sentAtUtc)
    {
        lock (_sync)
        {
            _lastSuccessfulSendUtc = sentAtUtc;
            _lastError = null;
        }
    }

    public void MarkSendFailure(string error)
    {
        lock (_sync)
        {
            _lastError = error;
        }
    }

    public AgentHealthSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            var status = _lastError is null && _retryQueueLength == 0 ? "healthy" : "degraded";
            return new AgentHealthSnapshot(status, _retryQueueLength, _lastSuccessfulSendUtc, _lastError);
        }
    }
}

public sealed record AgentHealthSnapshot(
    string Status,
    int RetryQueueLength,
    DateTimeOffset? LastSuccessfulSendUtc,
    string? LastError);
