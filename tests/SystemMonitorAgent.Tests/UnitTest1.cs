using System.Net;
using System.Text.Json;
using System.Diagnostics;
using SystemMonitorAgent.Collection;
using SystemMonitorAgent.Configuration;
using SystemMonitorAgent.Health;
using SystemMonitorAgent.Models;
using SystemMonitorAgent.Retry;
using SystemMonitorAgent.Sending;

namespace SystemMonitorAgent.Tests;

public sealed class AgentSettingsLoaderTests
{
    [Fact]
    public void Load_UsesDefaultsAndReportsWarning_WhenFileIsMissing()
    {
        var warnings = new List<string>();

        var settings = AgentSettingsLoader.Load(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "agentsettings.json"),
            warnings.Add);

        Assert.Equal("http://localhost:5000/api/monitor", settings.ApiUrl);
        Assert.Equal(30, settings.CollectionIntervalSeconds);
        Assert.Equal(10, settings.HttpTimeoutSeconds);
        Assert.Equal(100, settings.RetryQueueMaxItems);
        Assert.Equal("logs/system-monitor-agent.log", settings.LogFilePath);
        Assert.True(settings.Healthcheck.Enabled);
        Assert.Equal(5055, settings.Healthcheck.Port);
        Assert.Contains(warnings, warning => warning.Contains("not found", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Load_SanitizesInvalidValuesAndKeepsValidProcessList()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var settingsPath = Path.Combine(directory, "agentsettings.json");
        File.WriteAllText(settingsPath, """
        {
          "ApiUrl": "",
          "CollectionIntervalSeconds": 0,
          "ProcessesToCheck": ["sqlservr", "", "dotnet"],
          "LogFilePath": "",
          "HttpTimeoutSeconds": -5,
          "RetryQueueMaxItems": 0,
          "Healthcheck": {
            "Enabled": true,
            "Port": 70000
          }
        }
        """);

        var settings = AgentSettingsLoader.Load(settingsPath, _ => { });

        Assert.Equal("http://localhost:5000/api/monitor", settings.ApiUrl);
        Assert.Equal(30, settings.CollectionIntervalSeconds);
        Assert.Equal(10, settings.HttpTimeoutSeconds);
        Assert.Equal(100, settings.RetryQueueMaxItems);
        Assert.Equal("logs/system-monitor-agent.log", settings.LogFilePath);
        Assert.Equal(["sqlservr", "dotnet"], settings.ProcessesToCheck);
        Assert.Equal(5055, settings.Healthcheck.Port);
    }
}

public sealed class RetryQueueTests
{
    [Fact]
    public void TryEnqueue_RejectsNewPayload_WhenQueueIsFull()
    {
        var queue = new BoundedRetryQueue(capacity: 2);
        var first = Payload("first");
        var second = Payload("second");
        var third = Payload("third");

        Assert.True(queue.TryEnqueue(first));
        Assert.True(queue.TryEnqueue(second));
        Assert.False(queue.TryEnqueue(third));

        Assert.Equal(2, queue.Count);
        Assert.True(queue.TryDequeue(out var dequeuedFirst));
        Assert.True(queue.TryDequeue(out var dequeuedSecond));
        Assert.Equal("first", dequeuedFirst!.Hostname);
        Assert.Equal("second", dequeuedSecond!.Hostname);
        Assert.False(queue.TryDequeue(out _));
    }

    private static MonitorPayload Payload(string hostname)
    {
        return new MonitorPayload(
            DateTimeOffset.Parse("2026-05-14T12:00:00Z"),
            hostname,
            ["127.0.0.1"],
            "Windows",
            120,
            12.5,
            new MemorySnapshot(8000, 4000, 50),
            [],
            [],
            [],
            new AgentMetadata("SystemMonitorAgent", "1.0.0"));
    }
}

public sealed class PayloadSenderTests
{
    [Fact]
    public async Task SendAsync_PostsJsonPayloadToConfiguredApi()
    {
        HttpRequestMessage? capturedRequest = null;
        var handler = new StubHttpMessageHandler(async request =>
        {
            capturedRequest = request;
            var body = await request.Content!.ReadAsStringAsync();
            Assert.Contains("\"hostname\":\"host-a\"", body);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });
        var sender = new HttpPayloadSender(
            new HttpClient(handler),
            new AgentSettings { ApiUrl = "http://example.test/monitor", HttpTimeoutSeconds = 5 });

        var result = await sender.SendAsync(Payload("host-a"), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Null(result.ErrorMessage);
        Assert.Equal(HttpMethod.Post, capturedRequest!.Method);
        Assert.Equal("http://example.test/monitor", capturedRequest.RequestUri!.ToString());
        Assert.Equal("application/json", capturedRequest.Content!.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task SendAsync_ReturnsFailureInsteadOfThrowing_WhenRequestTimesOut()
    {
        var handler = new StubHttpMessageHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var sender = new HttpPayloadSender(
            new HttpClient(handler),
            new AgentSettings { ApiUrl = "http://example.test/monitor", HttpTimeoutSeconds = 1 });

        var result = await sender.SendAsync(Payload("host-a"), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("timed out", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    private static MonitorPayload Payload(string hostname)
    {
        return new MonitorPayload(
            DateTimeOffset.Parse("2026-05-14T12:00:00Z"),
            hostname,
            ["127.0.0.1"],
            "Windows",
            120,
            12.5,
            new MemorySnapshot(8000, 4000, 50),
            [new DiskSnapshot("C:\\", "Fixed", 1000, 250)],
            [new ProcessSnapshot("dotnet", 42, 1000000)],
            [new ProcessCheck("dotnet", true, 1)],
            new AgentMetadata("SystemMonitorAgent", "1.0.0"));
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
            : this((request, _) => handler(request))
        {
        }

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return _handler(request, cancellationToken);
        }
    }
}

public sealed class MonitorPayloadTests
{
    [Fact]
    public void Serialize_UsesRequiredCamelCaseJsonShape()
    {
        var payload = new MonitorPayload(
            DateTimeOffset.Parse("2026-05-14T12:00:00Z"),
            "host-a",
            ["10.0.0.1"],
            "Microsoft Windows 11",
            3600,
            25.25,
            new MemorySnapshot(16000, 8000, 50),
            [new DiskSnapshot("C:\\", "Fixed", 512000, 128000)],
            [new ProcessSnapshot("explorer", 100, 2048)],
            [new ProcessCheck("explorer", true, 1)],
            new AgentMetadata("SystemMonitorAgent", "1.0.0"));

        var json = JsonSerializer.Serialize(payload, AgentJson.Options);

        Assert.Contains("\"collectedAtUtc\"", json);
        Assert.Contains("\"hostname\":\"host-a\"", json);
        Assert.Contains("\"ipAddresses\"", json);
        Assert.Contains("\"windowsVersion\"", json);
        Assert.Contains("\"uptimeSeconds\":3600", json);
        Assert.Contains("\"cpuUsagePercent\":25.25", json);
        Assert.Contains("\"processChecks\"", json);
    }
}

public sealed class SystemInfoCollectorTests
{
    [Fact]
    public async Task CollectAsync_ReportsConfiguredProcessPresence()
    {
        var currentProcessName = Process.GetCurrentProcess().ProcessName;
        var collector = new SystemInfoCollector(
            new AgentSettings { ProcessesToCheck = [currentProcessName, "process-that-should-not-exist-12345"] },
            new FakeMetricsReader());

        var payload = await collector.CollectAsync(CancellationToken.None);

        var currentProcessCheck = Assert.Single(
            payload.ProcessChecks,
            process => process.Name == currentProcessName);
        var missingProcessCheck = Assert.Single(
            payload.ProcessChecks,
            process => process.Name == "process-that-should-not-exist-12345");

        Assert.True(currentProcessCheck.IsRunning);
        Assert.True(currentProcessCheck.InstanceCount >= 1);
        Assert.False(missingProcessCheck.IsRunning);
        Assert.Equal(0, missingProcessCheck.InstanceCount);
        Assert.NotEmpty(payload.Hostname);
        Assert.NotEmpty(payload.Processes);
    }

    private sealed class FakeMetricsReader : ISystemMetricsReader
    {
        public Task<double> GetCpuUsagePercentAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(42.5);
        }

        public MemorySnapshot GetMemorySnapshot()
        {
            return new MemorySnapshot(1000, 250, 25);
        }
    }
}

public sealed class HealthStateTests
{
    [Fact]
    public void Snapshot_ExposesQueueLengthLastSuccessAndLastError()
    {
        var state = new AgentHealthState();
        var successAt = DateTimeOffset.Parse("2026-05-14T12:30:00Z");

        state.SetRetryQueueLength(3);
        state.MarkSendSuccess(successAt);
        state.MarkSendFailure("api unavailable");

        var snapshot = state.GetSnapshot();

        Assert.Equal("degraded", snapshot.Status);
        Assert.Equal(3, snapshot.RetryQueueLength);
        Assert.Equal(successAt, snapshot.LastSuccessfulSendUtc);
        Assert.Equal("api unavailable", snapshot.LastError);
    }
}
