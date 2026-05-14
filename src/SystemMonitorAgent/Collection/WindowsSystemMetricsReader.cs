using System.Runtime.InteropServices;
using SystemMonitorAgent.Models;

namespace SystemMonitorAgent.Collection;

public sealed class WindowsSystemMetricsReader : ISystemMetricsReader
{
    public async Task<double> GetCpuUsagePercentAsync(CancellationToken cancellationToken)
    {
        if (!TryReadSystemTimes(out var first))
        {
            return 0;
        }

        await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken);

        if (!TryReadSystemTimes(out var second))
        {
            return 0;
        }

        var idle = second.Idle - first.Idle;
        var kernel = second.Kernel - first.Kernel;
        var user = second.User - first.User;
        var total = kernel + user;

        if (total <= 0)
        {
            return 0;
        }

        var busy = total - idle;
        return Math.Round(Math.Clamp(busy * 100d / total, 0, 100), 2);
    }

    public MemorySnapshot GetMemorySnapshot()
    {
        var status = new MemoryStatusEx();
        status.Length = (uint)Marshal.SizeOf<MemoryStatusEx>();

        if (!GlobalMemoryStatusEx(ref status))
        {
            return new MemorySnapshot(0, 0, 0);
        }

        var used = status.TotalPhysical - status.AvailablePhysical;
        var percent = status.TotalPhysical == 0 ? 0 : Math.Round(used * 100d / status.TotalPhysical, 2);
        return new MemorySnapshot(status.TotalPhysical, used, percent);
    }

    private static bool TryReadSystemTimes(out SystemTimes times)
    {
        times = default;

        if (!GetSystemTimes(out var idle, out var kernel, out var user))
        {
            return false;
        }

        times = new SystemTimes(ToUInt64(idle), ToUInt64(kernel), ToUInt64(user));
        return true;
    }

    private static ulong ToUInt64(FileTime fileTime)
    {
        return ((ulong)fileTime.HighDateTime << 32) | fileTime.LowDateTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FileTime idleTime, out FileTime kernelTime, out FileTime userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    private readonly record struct SystemTimes(ulong Idle, ulong Kernel, ulong User);

    [StructLayout(LayoutKind.Sequential)]
    private struct FileTime
    {
        public uint LowDateTime;
        public uint HighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}
