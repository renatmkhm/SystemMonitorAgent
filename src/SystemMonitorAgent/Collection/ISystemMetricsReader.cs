using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Collection;

public interface ISystemMetricsReader
{
    Task<double> GetCpuUsagePercentAsync(CancellationToken cancellationToken);

    MemorySnapshot GetMemorySnapshot();
}
