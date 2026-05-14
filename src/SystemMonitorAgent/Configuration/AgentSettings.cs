namespace SystemMonitorAgent.Configuration;

public sealed class AgentSettings
{
    public string ApiUrl { get; set; } = AgentDefaults.ApiUrl;

    public int CollectionIntervalSeconds { get; set; } = AgentDefaults.CollectionIntervalSeconds;

    public string[] ProcessesToCheck { get; set; } = AgentDefaults.ProcessesToCheck;

    public string LogFilePath { get; set; } = AgentDefaults.LogFilePath;

    public int HttpTimeoutSeconds { get; set; } = AgentDefaults.HttpTimeoutSeconds;

    public int RetryQueueMaxItems { get; set; } = AgentDefaults.RetryQueueMaxItems;

    public HealthcheckSettings Healthcheck { get; set; } = new();
}

public sealed class HealthcheckSettings
{
    public bool Enabled { get; set; } = true;

    public int Port { get; set; } = AgentDefaults.HealthcheckPort;
}

public static class AgentDefaults
{
    public const string ApiUrl = "http://localhost:5000/api/monitor";
    public const int CollectionIntervalSeconds = 30;
    public static readonly string[] ProcessesToCheck = ["explorer", "svchost"];
    public const string LogFilePath = "logs/system-monitor-agent.log";
    public const int HttpTimeoutSeconds = 10;
    public const int RetryQueueMaxItems = 100;
    public const int HealthcheckPort = 5055;
}
