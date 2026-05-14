using System.Text.Json;

namespace SystemMonitorAgent.Configuration;

public static class AgentSettingsLoader
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static AgentSettings Load(string path, Action<string>? reportWarning = null)
    {
        AgentSettings settings;

        if (!File.Exists(path))
        {
            reportWarning?.Invoke($"Configuration file '{path}' was not found. Defaults are used.");
            return Sanitize(new AgentSettings(), reportWarning);
        }

        try
        {
            using var stream = File.OpenRead(path);
            settings = JsonSerializer.Deserialize<AgentSettings>(stream, Options) ?? new AgentSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            reportWarning?.Invoke($"Configuration file '{path}' could not be read: {ex.Message}. Defaults are used.");
            settings = new AgentSettings();
        }

        return Sanitize(settings, reportWarning);
    }

    private static AgentSettings Sanitize(AgentSettings settings, Action<string>? reportWarning)
    {
        if (!Uri.TryCreate(settings.ApiUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            reportWarning?.Invoke("ApiUrl is invalid. Default API URL is used.");
            settings.ApiUrl = AgentDefaults.ApiUrl;
        }

        settings.CollectionIntervalSeconds = UseRangeOrDefault(
            settings.CollectionIntervalSeconds,
            1,
            86_400,
            AgentDefaults.CollectionIntervalSeconds,
            nameof(settings.CollectionIntervalSeconds),
            reportWarning);

        settings.HttpTimeoutSeconds = UseRangeOrDefault(
            settings.HttpTimeoutSeconds,
            1,
            300,
            AgentDefaults.HttpTimeoutSeconds,
            nameof(settings.HttpTimeoutSeconds),
            reportWarning);

        settings.RetryQueueMaxItems = UseRangeOrDefault(
            settings.RetryQueueMaxItems,
            1,
            10_000,
            AgentDefaults.RetryQueueMaxItems,
            nameof(settings.RetryQueueMaxItems),
            reportWarning);

        if (string.IsNullOrWhiteSpace(settings.LogFilePath))
        {
            reportWarning?.Invoke("LogFilePath is empty. Default log file path is used.");
            settings.LogFilePath = AgentDefaults.LogFilePath;
        }

        settings.ProcessesToCheck = settings.ProcessesToCheck
            .Where(process => !string.IsNullOrWhiteSpace(process))
            .Select(process => process.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (settings.ProcessesToCheck.Length == 0)
        {
            settings.ProcessesToCheck = AgentDefaults.ProcessesToCheck;
        }

        settings.Healthcheck ??= new HealthcheckSettings();
        settings.Healthcheck.Port = UseRangeOrDefault(
            settings.Healthcheck.Port,
            1,
            65_535,
            AgentDefaults.HealthcheckPort,
            nameof(settings.Healthcheck.Port),
            reportWarning);

        return settings;
    }

    private static int UseRangeOrDefault(
        int value,
        int minimum,
        int maximum,
        int defaultValue,
        string name,
        Action<string>? reportWarning)
    {
        if (value >= minimum && value <= maximum)
        {
            return value;
        }

        reportWarning?.Invoke($"{name} must be between {minimum} and {maximum}. Default value {defaultValue} is used.");
        return defaultValue;
    }
}
