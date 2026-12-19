using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.UI.Dispatching;
using Microsoft.Win32;

namespace Barcraft.Core;

/// <summary>Which of the more costly measurements are needed (CPU and memory are always read).</summary>
[Flags]
public enum StatKinds { None = 0, Gpu = 1, GpuMemory = 2, Disk = 4, Network = 8 }

/// <summary>One set of measurements. -1 means "not measured" or "not available".</summary>
public sealed class StatsSnapshot
{
    public double CpuPercent { get; init; }
    public double MemoryPercent { get; init; }
    public double MemoryUsedGb { get; init; }
    public double MemoryTotalGb { get; init; }

    public double GpuPercent { get; init; } = -1;
    public double GpuMemoryUsedGb { get; init; } = -1;
    public double GpuMemoryTotalGb { get; init; } = -1;
    public string GpuName { get; init; } = "";
    public double GpuMemoryPercent => GpuMemoryUsedGb >= 0 && GpuMemoryTotalGb > 0 ? Math.Clamp(100 * GpuMemoryUsedGb / GpuMemoryTotalGb, 0, 100) : -1;

    /// <summary>Bytes per second.</summary>
    public double DiskRead { get; init; } = -1;
    public double DiskWrite { get; init; } = -1;
    public double NetReceive { get; init; } = -1;
    public double NetSend { get; init; } = -1;

    public bool HasBattery { get; init; }
    /// <summary>0–100, or -1 if unknown.</summary>
    public int BatteryPercent { get; init; } = -1;
    public bool PluggedIn { get; init; }
    public bool BatterySaver { get; init; }
    /// <summary>Estimated time left on battery, if Windows knows it.</summary>
    public TimeSpan? BatteryTimeLeft { get; init; }
}

/// <summary>
/// System load, measured once per second on a background thread. GPU, disk and network use the
/// same performance counters as Task Manager and are only read while a module shows them.
/// </summary>
public sealed class SystemStats : IDisposable
{
    readonly DispatcherQueue dispatcher;
    readonly CancellationTokenSource stop = new();
    readonly PerfQuery perf = new();
    volatile StatKinds wanted;
    bool started;

    ulong lastIdle, lastTotal;
    IntPtr gpuCounter, gpuMemCounter, diskReadCounter, diskWriteCounter;
    long lastRx = -1, lastTx = -1, lastNetTicks;
    bool gpuInfoRead;
    double gpuTotalBytes = -1;
    string gpuName = "";

    public StatsSnapshot Latest { get; private set; } = new();
    /// <summary>Raised on the UI thread after each measurement.</summary>
    public event Action? Updated;

    public SystemStats(DispatcherQueue dispatcher) => this.dispatcher = dispatcher;

    public StatKinds Wanted
    {
        get => wanted;
        set => wanted = value;
    }

    public void Start()
    {
        if (started) return;
        started = true;
        Task.Run(Loop);
    }

    async Task Loop()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            do
            {
                try
                {
                    Latest = Sample();
                    dispatcher.TryEnqueue(() => Updated?.Invoke());
                }
                catch { /* skip this round */ }
            }
            while (await timer.WaitForNextTickAsync(stop.Token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) { }
        finally { perf.Dispose(); }
    }

    StatsSnapshot Sample()
    {
        StatKinds want = wanted;
        UpdateCounters(want);
        perf.Collect();

        double cpu = Latest.CpuPercent;
        if (Native.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            ulong i = idle.Value, total = kernel.Value + user.Value; // kernel time includes idle time
            if (lastTotal != 0 && total > lastTotal)
                cpu = Math.Clamp(100.0 * (1.0 - (double)(i - lastIdle) / (total - lastTotal)), 0, 100);
            lastIdle = i;
            lastTotal = total;
        }

        double memTotal = 0, memUsed = 0, memPct = 0;
        var mem = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        if (Native.GlobalMemoryStatusEx(ref mem))
        {
            memTotal = mem.ullTotalPhys / 1073741824.0;
            memUsed = (mem.ullTotalPhys - mem.ullAvailPhys) / 1073741824.0;
            memPct = mem.dwMemoryLoad;
        }

        double gpu = -1, gpuMemUsed = -1, gpuMemTotal = -1;
        if (want.HasFlag(StatKinds.Gpu)) gpu = ReadGpu();
        if (want.HasFlag(StatKinds.GpuMemory))
        {
            long used = PerfQuery.Values(gpuMemCounter, large: true).Select(v => (long)v.Value).DefaultIfEmpty(-1).Max();
            if (used >= 0) gpuMemUsed = used / 1073741824.0;
            if (gpuTotalBytes > 0) gpuMemTotal = gpuTotalBytes / 1073741824.0;
        }

        double diskRead = -1, diskWrite = -1;
        if (want.HasFlag(StatKinds.Disk))
        {
            diskRead = PerfQuery.Value(diskReadCounter);
            diskWrite = PerfQuery.Value(diskWriteCounter);
        }

        double rx = -1, tx = -1;
        if (want.HasFlag(StatKinds.Network)) ReadNetwork(out rx, out tx);
        else lastRx = lastTx = -1;

        // battery: flag 128 = no battery, 255 = unknown
        Native.GetSystemPowerStatus(out var power);
        bool hasBattery = power.BatteryFlag != 128 && power.BatteryFlag != 255;

        return new StatsSnapshot
        {
            CpuPercent = cpu,
            MemoryPercent = memPct,
            MemoryUsedGb = memUsed,
            MemoryTotalGb = memTotal,
            GpuPercent = gpu,
            GpuMemoryUsedGb = gpuMemUsed,
            GpuMemoryTotalGb = gpuMemTotal,
            GpuName = gpuName,
            DiskRead = diskRead,
            DiskWrite = diskWrite,
            NetReceive = rx,
            NetSend = tx,
            HasBattery = hasBattery,
            BatteryPercent = hasBattery && power.BatteryLifePercent <= 100 ? power.BatteryLifePercent : -1,
            PluggedIn = power.ACLineStatus == 1,
            BatterySaver = power.SystemStatusFlag == 1,
            BatteryTimeLeft = hasBattery && power.ACLineStatus != 1 && power.BatteryLifeTime > 0 ? TimeSpan.FromSeconds(power.BatteryLifeTime) : null,
        };
    }

    /// <summary>Adds the counters that are needed and removes the ones that no longer are.</summary>
    void UpdateCounters(StatKinds want)
    {
        void Sync(bool needed, ref IntPtr counter, string path)
        {
            if (needed && counter == IntPtr.Zero) counter = perf.Add(path);
            else if (!needed && counter != IntPtr.Zero) { PerfQuery.Remove(counter); counter = IntPtr.Zero; }
        }
        Sync(want.HasFlag(StatKinds.Gpu), ref gpuCounter, @"\GPU Engine(*)\Utilization Percentage");
        Sync(want.HasFlag(StatKinds.GpuMemory), ref gpuMemCounter, @"\GPU Adapter Memory(*)\Dedicated Usage");
        Sync(want.HasFlag(StatKinds.Disk), ref diskReadCounter, @"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        Sync(want.HasFlag(StatKinds.Disk), ref diskWriteCounter, @"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        if ((want & (StatKinds.Gpu | StatKinds.GpuMemory)) != 0) ReadGpuInfo();
    }

    /// <summary>
    /// GPU load like Task Manager: add up the engines of the same type on each graphics adapter
    /// (instance names look like "pid_1234_luid_0x0_0xD1B0_phys_0_eng_0_engtype_3D") and take the busiest.
    /// </summary>
    double ReadGpu()
    {
        if (gpuCounter == IntPtr.Zero) return -1;
        var sums = new Dictionary<string, double>();
        foreach (var (name, value) in PerfQuery.Values(gpuCounter, large: false))
        {
            if (value <= 0 || double.IsNaN(value)) continue;
            string key = Between(name, "luid_", "_phys") + "|" + Between(name, "engtype_", null);
            sums[key] = sums.GetValueOrDefault(key) + value;
        }
        return sums.Count == 0 ? 0 : Math.Min(100, sums.Values.Max());
    }

    static string Between(string s, string from, string? to)
    {
        int i = s.IndexOf(from, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return "";
        i += from.Length;
        int j = to == null ? -1 : s.IndexOf(to, i, StringComparison.OrdinalIgnoreCase);
        return j < 0 ? s[i..] : s[i..j];
    }

    /// <summary>Name and dedicated memory of the graphics card with the most memory (from the driver's registry key).</summary>
    void ReadGpuInfo()
    {
        if (gpuInfoRead) return;
        gpuInfoRead = true;
        try
        {
            using RegistryKey? cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (cls == null) return;
            foreach (string sub in cls.GetSubKeyNames())
            {
                if (sub.Length != 4) continue;
                try
                {
                    using RegistryKey? k = cls.OpenSubKey(sub);
                    if (k == null) continue;
                    long bytes = ToLong(k.GetValue("HardwareInformation.qwMemorySize"));
                    if (bytes <= 0) bytes = ToLong(k.GetValue("HardwareInformation.MemorySize"));
                    if (bytes > gpuTotalBytes)
                    {
                        gpuTotalBytes = bytes;
                        gpuName = k.GetValue("DriverDesc") as string ?? "";
                    }
                }
                catch { }
            }
        }
        catch { }
    }

    static long ToLong(object? o) => o switch
    {
        long l => l,
        int i => (uint)i,
        byte[] b when b.Length >= 8 => BitConverter.ToInt64(b, 0),
        byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b, 0),
        _ => 0,
    };

    void ReadNetwork(out double rxRate, out double txRate)
    {
        rxRate = txRate = -1;
        long rx = 0, tx = 0;
        try
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                try
                {
                    IPInterfaceStatistics st = ni.GetIPStatistics();
                    rx += st.BytesReceived;
                    tx += st.BytesSent;
                }
                catch { }
            }
        }
        catch { return; }

        long now = Environment.TickCount64;
        if (lastRx >= 0)
        {
            double sec = (now - lastNetTicks) / 1000.0;
            if (sec > 0)
            {
                rxRate = Math.Max(0, (rx - lastRx) / sec);
                txRate = Math.Max(0, (tx - lastTx) / sec);
            }
        }
        else rxRate = txRate = 0;
        lastRx = rx;
        lastTx = tx;
        lastNetTicks = now;
    }

    public void Dispose() => stop.Cancel();
}

/// <summary>A small wrapper around the Performance Data Helper (PDH) API, with English counter names.</summary>
sealed class PerfQuery : IDisposable
{
    IntPtr query;

    public PerfQuery()
    {
        if (Native.PdhOpenQuery(null, IntPtr.Zero, out query) != 0) query = IntPtr.Zero;
    }

    /// <returns>The counter, or zero if it does not exist on this PC.</returns>
    public IntPtr Add(string path) =>
        query != IntPtr.Zero && Native.PdhAddEnglishCounter(query, path, IntPtr.Zero, out IntPtr c) == 0 ? c : IntPtr.Zero;

    public static void Remove(IntPtr counter) => Native.PdhRemoveCounter(counter);

    public void Collect()
    {
        if (query != IntPtr.Zero) Native.PdhCollectQueryData(query);
    }

    /// <returns>The value, or -1 (also for rates right after the counter was added).</returns>
    public static double Value(IntPtr counter)
    {
        if (counter == IntPtr.Zero) return -1;
        if (Native.PdhGetFormattedCounterValue(counter, Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100, out _, out var v) != 0) return -1;
        return v.CStatus <= Native.PDH_CSTATUS_NEW_DATA ? Math.Max(0, v.doubleValue) : -1;
    }

    /// <summary>All instances of a counter with a wildcard, e.g. "\GPU Engine(*)\…".</summary>
    public static List<(string Name, double Value)> Values(IntPtr counter, bool large)
    {
        var result = new List<(string, double)>();
        if (counter == IntPtr.Zero) return result;
        uint format = large ? Native.PDH_FMT_LARGE : Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOCAP100;
        uint size = 0;
        if (Native.PdhGetFormattedCounterArray(counter, format, ref size, out _, IntPtr.Zero) != Native.PDH_MORE_DATA || size == 0) return result;
        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (Native.PdhGetFormattedCounterArray(counter, format, ref size, out uint count, buffer) != 0) return result;
            // PDH_FMT_COUNTERVALUE_ITEM_W: name pointer, then PDH_FMT_COUNTERVALUE (status, padding, 8-byte value)
            int itemSize = IntPtr.Size + 16;
            for (int i = 0; i < count; i++)
            {
                IntPtr item = buffer + i * itemSize;
                uint status = (uint)Marshal.ReadInt32(item, IntPtr.Size);
                if (status > Native.PDH_CSTATUS_NEW_DATA) continue;
                long raw = Marshal.ReadInt64(item, IntPtr.Size + 8);
                double value = large ? raw : BitConverter.Int64BitsToDouble(raw);
                result.Add((Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "", value));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }
        return result;
    }

    public void Dispose()
    {
        if (query != IntPtr.Zero) Native.PdhCloseQuery(query);
        query = IntPtr.Zero;
    }
}
