using Microsoft.UI.Dispatching;

namespace Barcraft.Core;

/// <summary>CPU and memory load, updated once per second while someone listens.</summary>
public sealed class SystemStats : IDisposable
{
    readonly DispatcherQueueTimer timer;
    ulong lastIdle, lastTotal;

    public double CpuPercent { get; private set; }
    public double MemoryPercent { get; private set; }
    public double MemoryUsedGb { get; private set; }
    public double MemoryTotalGb { get; private set; }
    public event Action? Updated;

    public SystemStats(DispatcherQueue dispatcher)
    {
        timer = dispatcher.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(1);
        timer.Tick += (_, _) => Sample();
    }

    public void Start()
    {
        Sample();
        timer.Start();
    }

    void Sample()
    {
        if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong i = idle.Value, total = kernel.Value + user.Value; // kernel time includes idle time
            if (lastTotal != 0 && total > lastTotal)
                CpuPercent = Math.Clamp(100.0 * (1.0 - (double)(i - lastIdle) / (total - lastTotal)), 0, 100);
            lastIdle = i;
            lastTotal = total;
        }
        var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        if (Native.GlobalMemoryStatusEx(ref mem))
        {
            MemoryTotalGb = mem.ullTotalPhys / 1073741824.0;
            MemoryUsedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
            MemoryPercent = mem.dwMemoryLoad;
        }
        Updated?.Invoke();
    }

    public void Dispose() => timer.Stop();
}
