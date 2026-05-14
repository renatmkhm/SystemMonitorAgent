using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using SystemMonitorAgent.Configuration;
using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Collection;

public sealed class SystemInfoCollector : ISystemInfoCollector
{
    private readonly AgentSettings _settings;
    private readonly ISystemMetricsReader _metricsReader;

    public SystemInfoCollector(AgentSettings settings, ISystemMetricsReader metricsReader)
    {
        _settings = settings;
        _metricsReader = metricsReader;
    }

    public async Task<MonitorPayload> CollectAsync(CancellationToken cancellationToken)
    {
        var processes = GetProcesses();
        var processChecks = _settings.ProcessesToCheck
            .Select(name =>
            {
                var count = processes.Count(process => string.Equals(process.Name, name, StringComparison.OrdinalIgnoreCase));
                return new ProcessCheck(name, count > 0, count);
            })
            .ToArray();

        return new MonitorPayload(
            DateTimeOffset.UtcNow,
            Environment.MachineName,
            GetIpAddresses(),
            RuntimeInformation.OSDescription,
            Environment.TickCount64 / 1000,
            await _metricsReader.GetCpuUsagePercentAsync(cancellationToken),
            _metricsReader.GetMemorySnapshot(),
            GetDisks(),
            processes,
            processChecks,
            new AgentMetadata("SystemMonitorAgent", GetAgentVersion()));
    }

    private static IReadOnlyList<string> GetIpAddresses()
    {
        try
        {
            return Dns.GetHostAddresses(Dns.GetHostName())
                .Where(address => address.AddressFamily is AddressFamily.InterNetwork or AddressFamily.InterNetworkV6)
                .Where(address => !IPAddress.IsLoopback(address))
                .Select(address => address.ToString())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(address => address, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    private static IReadOnlyList<DiskSnapshot> GetDisks()
    {
        var disks = new List<DiskSnapshot>();

        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (!drive.IsReady)
                {
                    continue;
                }

                disks.Add(new DiskSnapshot(drive.Name, drive.DriveType.ToString(), drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return disks;
    }

    private static IReadOnlyList<ProcessSnapshot> GetProcesses()
    {
        var result = new List<ProcessSnapshot>();

        foreach (var process in Process.GetProcesses())
        {
            try
            {
                result.Add(new ProcessSnapshot(process.ProcessName, process.Id, process.WorkingSet64));
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
            finally
            {
                process.Dispose();
            }
        }

        return result
            .OrderBy(process => process.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(process => process.Id)
            .ToArray();
    }

    private static string GetAgentVersion()
    {
        return Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0";
    }
}
