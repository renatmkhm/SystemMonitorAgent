using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Sending;

public interface IPayloadSender
{
    Task<SendResult> SendAsync(MonitorPayload payload, CancellationToken cancellationToken);
}
