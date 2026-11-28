using System.Runtime.InteropServices;

namespace AuraClean.Services;

/// <summary>
/// Live CPU load, memory use and system-drive activity, read from the Windows performance
/// counters (PDH) that Task Manager uses. Call <see cref="Read"/> on a fixed interval: rate
/// counters report the average since the previous call. A metric that cannot be read is NaN.
/// </summary>
public sealed class ResourceMonitor : IDisposable
{
    public readonly record struct Sample(
        double CpuPercent, double MemoryPercent, long MemoryUsedBytes, long MemoryTotalBytes, double DiskActivePercent);

    private const uint PdhFmtDouble = 0x00000200;

    [StructLayout(LayoutKind.Explicit)]
    private struct PdhFmtCounterValue
    {
        [FieldOffset(0)] public uint Status;
        [FieldOffset(8)] public double Value;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr userData, out IntPtr counter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr query);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out PdhFmtCounterValue value);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr query);

    private IntPtr _query;
    private readonly IntPtr _cpu;
    private readonly IntPtr _diskIdle;

    /// <param name="driveLetter">The drive whose activity is sampled, e.g. "C:".</param>
    public ResourceMonitor(string driveLetter)
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != 0)
        {
            _query = IntPtr.Zero;
            return;
        }

        // "% Processor Utility" matches Task Manager; older systems only have "% Processor Time".
        if (PdhAddEnglishCounter(_query, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out _cpu) != 0 &&
            PdhAddEnglishCounter(_query, @"\Processor(_Total)\% Processor Time", IntPtr.Zero, out _cpu) != 0)
            _cpu = IntPtr.Zero;

        if (PdhAddEnglishCounter(_query, $@"\LogicalDisk({driveLetter})\% Idle Time", IntPtr.Zero, out _diskIdle) != 0)
            _diskIdle = IntPtr.Zero;

        PdhCollectQueryData(_query); // rate counters need a first collection to diff against
    }

    public Sample Read()
    {
        double cpu = double.NaN, disk = double.NaN;
        if (_query != IntPtr.Zero && PdhCollectQueryData(_query) == 0)
        {
            cpu = ReadCounter(_cpu);
            disk = 100 - ReadCounter(_diskIdle); // NaN stays NaN
        }

        var memory = MemoryManagerService.GetMemorySnapshot();
        double memoryPercent = memory.TotalPhysicalBytes > 0 ? memory.UsagePercent : double.NaN;
        return new Sample(ClampPercent(cpu), ClampPercent(memoryPercent), memory.UsedBytes, memory.TotalPhysicalBytes, ClampPercent(disk));
    }

    /// <summary>0–100, keeping NaN (unavailable) as NaN.</summary>
    public static double ClampPercent(double value) => double.IsNaN(value) ? double.NaN : Math.Clamp(value, 0, 100);

    private static double ReadCounter(IntPtr counter)
    {
        if (counter == IntPtr.Zero)
            return double.NaN;
        return PdhGetFormattedCounterValue(counter, PdhFmtDouble, out _, out var value) == 0 && value.Status == 0
            ? value.Value
            : double.NaN;
    }

    public void Dispose()
    {
        if (_query == IntPtr.Zero)
            return;
        PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}
