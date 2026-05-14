namespace SystemMonitorAgent.Models;

public sealed record MonitorPayload(
    DateTimeOffset CollectedAtUtc,
    string Hostname,
    IReadOnlyList<string> IpAddresses,
    string WindowsVersion,
    long UptimeSeconds,
    double CpuUsagePercent,
    MemorySnapshot Memory,
    IReadOnlyList<DiskSnapshot> Disks,
    IReadOnlyList<ProcessSnapshot> Processes,
    IReadOnlyList<ProcessCheck> ProcessChecks,
    AgentMetadata Agent);

public sealed record MemorySnapshot(
    ulong TotalBytes,
    ulong UsedBytes,
    double UsedPercent);

public sealed record DiskSnapshot(
    string Name,
    string DriveType,
    long TotalBytes,
    long FreeBytes);

public sealed record ProcessSnapshot(
    string Name,
    int Id,
    long WorkingSetBytes);

public sealed record ProcessCheck(
    string Name,
    bool IsRunning,
    int InstanceCount);

public sealed record AgentMetadata(
    string Name,
    string Version);
