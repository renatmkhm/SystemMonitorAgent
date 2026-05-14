namespace SystemMonitorAgent.Sending;

public sealed record SendResult(bool Succeeded, string? ErrorMessage)
{
    public static SendResult Success() => new(true, null);

    public static SendResult Failure(string errorMessage) => new(false, errorMessage);
}
