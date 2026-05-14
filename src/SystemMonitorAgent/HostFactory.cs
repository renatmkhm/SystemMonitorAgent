using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SystemMonitorAgent.Collection;
using SystemMonitorAgent.Configuration;
using SystemMonitorAgent.Health;
using SystemMonitorAgent.Logging;
using SystemMonitorAgent.Retry;
using SystemMonitorAgent.Sending;
using SystemMonitorAgent.Services;

namespace SystemMonitorAgent;

public static class HostFactory
{
    private const string ServiceName = "SystemMonitorAgent";

    public static Task RunAsync(string[] args)
    {
        var runAsConsole = args.Any(argument => string.Equals(argument, "--console", StringComparison.OrdinalIgnoreCase));
        var configurationPath = Path.Combine(AppContext.BaseDirectory, "agentsettings.json");
        var configurationWarnings = new List<string>();
        var settings = AgentSettingsLoader.Load(configurationPath, configurationWarnings.Add);

        var builder = Host.CreateDefaultBuilder(args)
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.SetMinimumLevel(LogLevel.Information);
                logging.AddProvider(new FileLoggerProvider(settings.LogFilePath));

                if (runAsConsole)
                {
                    logging.AddSimpleConsole(options =>
                    {
                        options.SingleLine = true;
                        options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
                    });
                }

                if (OperatingSystem.IsWindows())
                {
                    logging.AddEventLog(options =>
                    {
                        options.SourceName = ServiceName;
                        options.LogName = "Application";
                    });
                }
            })
            .ConfigureServices(services =>
            {
                services.AddSingleton(settings);
                services.AddSingleton<AgentHealthState>();
                services.AddSingleton(new BoundedRetryQueue(settings.RetryQueueMaxItems));
                services.AddSingleton<ISystemMetricsReader, WindowsSystemMetricsReader>();
                services.AddSingleton<ISystemInfoCollector, SystemInfoCollector>();
                services.AddHttpClient<IPayloadSender, HttpPayloadSender>(client =>
                {
                    client.Timeout = Timeout.InfiniteTimeSpan;
                });
                services.AddHostedService<MonitorWorker>();

                if (settings.Healthcheck.Enabled)
                {
                    services.AddHostedService<HealthcheckService>();
                }

                services.AddSingleton<IStartupWarnings>(new StartupWarnings(configurationWarnings));
            });

        if (!runAsConsole)
        {
            builder.UseWindowsService(options => options.ServiceName = ServiceName);
        }

        return builder.Build().RunAsync();
    }
}

public interface IStartupWarnings
{
    IReadOnlyList<string> Warnings { get; }
}

public sealed class StartupWarnings : IStartupWarnings
{
    public StartupWarnings(IReadOnlyList<string> warnings)
    {
        Warnings = warnings;
    }

    public IReadOnlyList<string> Warnings { get; }
}
