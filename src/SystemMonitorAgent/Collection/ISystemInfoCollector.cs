using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Collection;

public interface ISystemInfoCollector
{
    Task<MonitorPayload> CollectAsync(CancellationToken cancellationToken);
}
