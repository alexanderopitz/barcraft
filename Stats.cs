// System monitors: CPU, GPU, GPU memory, RAM, disk, network, battery (runs in the background)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Barcraft
{
    class StatsSnapshot
    {
        public float Cpu = -1, Gpu = -1;
        public long RamUsed = -1, RamTotal = -1;
        public long GpuMemUsed = -1, GpuMemTotal = -1;
        public string GpuName = "";
        public double DiskRead = -1, DiskWrite = -1, NetIn = -1, NetOut = -1;
        public bool HasBattery;
        public int Battery = -1;
        public bool Charging;
        public Dictionary<string, double[]> History = new Dictionary<string, double[]>();

        public double[] Hist(string key)
        {
            double[] h;
            return History.TryGetValue(key, out h) ? h : new double[0];
        }
    }

    class SystemStats
    {
        const int HistoryLength = 40;

        public StatsSnapshot Latest = new StatsSnapshot();
        public event Action Updated;

        readonly SynchronizationContext ui;
        Thread thread;
        volatile bool running;
        volatile int interval = 1000;
        volatile bool wantCpu, wantGpu, wantGpuMem, wantDisk, wantNet;

        readonly Dictionary<string, List<double>> history = new Dictionary<string, List<double>>();

        PerformanceCounter cpuCounter, diskRead, diskWrite;
        bool cpuFailed, diskFailed, gpuFailed, gpuMemFailed;
        PerformanceCounterCategory gpuCat, gpuMemCat;
        Dictionary<string, CounterSample> gpuPrev = new Dictionary<string, CounterSample>();
        long gpuTotal = -1;
        string gpuName = "";
        bool gpuInfoRead;
        long lastIn = -1, lastOut = -1;
        DateTime lastNet = DateTime.MinValue;

        public SystemStats()
        {
            ui = SynchronizationContext.Current;
        }

        public void Configure(AppConfig c)
        {
            wantCpu = c.IsModuleActive("cpu");
            wantGpu = c.IsModuleActive("gpu");
            wantGpuMem = c.IsModuleActive("gpumem");
            wantDisk = c.IsModuleActive("disk");
            wantNet = c.IsModuleActive("net");
            interval = c.Interval;
            if (thread == null)
            {
                running = true;
                thread = new Thread(Loop);
                thread.IsBackground = true;
                thread.Priority = ThreadPriority.BelowNormal;
                thread.Start();
            }
        }

        public void Stop() { running = false; }

        void Loop()
        {
            while (running)
            {
                try
                {
                    StatsSnapshot s = Sample();
                    Latest = s;
                    if (ui != null)
                        ui.Post(delegate
                        {
                            Action h = Updated;
                            if (h != null) h();
                        }, null);
                }
                catch { }
                Thread.Sleep(interval);
            }
        }

        StatsSnapshot Sample()
        {
            StatsSnapshot s = new StatsSnapshot();

            // RAM
            Native.MEMORYSTATUSEX m = new Native.MEMORYSTATUSEX();
            if (Native.GlobalMemoryStatusEx(m))
            {
                s.RamTotal = (long)m.ullTotalPhys;
                s.RamUsed = (long)(m.ullTotalPhys - m.ullAvailPhys);
                Push("ram", s.RamTotal > 0 ? 100.0 * s.RamUsed / s.RamTotal : 0);
            }

            // Battery
            try
            {
                PowerStatus ps = SystemInformation.PowerStatus;
                BatteryChargeStatus st = ps.BatteryChargeStatus;
                s.HasBattery = (st & BatteryChargeStatus.NoSystemBattery) == 0 && st != BatteryChargeStatus.Unknown;
                if (s.HasBattery)
                {
                    s.Battery = (int)Math.Round(ps.BatteryLifePercent * 100);
                    s.Charging = ps.PowerLineStatus == PowerLineStatus.Online;
                }
            }
            catch { }

            if (wantCpu) { s.Cpu = ReadCpu(); if (s.Cpu >= 0) Push("cpu", s.Cpu); }
            if (wantGpu) { s.Gpu = ReadGpu(); if (s.Gpu >= 0) Push("gpu", s.Gpu); }
            if (wantGpuMem)
            {
                ReadGpuInfo();
                s.GpuMemUsed = ReadGpuMem();
                s.GpuMemTotal = gpuTotal;
                if (s.GpuMemUsed >= 0 && gpuTotal > 0) Push("gpumem", 100.0 * s.GpuMemUsed / gpuTotal);
            }
            if (wantGpu || wantGpuMem) { ReadGpuInfo(); s.GpuName = gpuName; }
            if (wantDisk)
            {
                ReadDisk(out s.DiskRead, out s.DiskWrite);
                if (s.DiskRead >= 0) { Push("diskr", s.DiskRead); Push("diskw", s.DiskWrite); }
            }
            if (wantNet)
            {
                ReadNet(out s.NetIn, out s.NetOut);
                if (s.NetIn >= 0) { Push("netin", s.NetIn); Push("netout", s.NetOut); }
            }

            foreach (KeyValuePair<string, List<double>> kv in history)
                s.History[kv.Key] = kv.Value.ToArray();
            return s;
        }

        void Push(string key, double v)
        {
            List<double> l;
            if (!history.TryGetValue(key, out l)) { l = new List<double>(); history[key] = l; }
            l.Add(v);
            while (l.Count > HistoryLength) l.RemoveAt(0);
        }

        float ReadCpu()
        {
            if (cpuFailed) return -1;
            try
            {
                if (cpuCounter == null)
                {
                    try { cpuCounter = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total"); cpuCounter.NextValue(); }
                    catch { cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total"); cpuCounter.NextValue(); }
                    return 0;
                }
                return Math.Min(100f, Math.Max(0f, cpuCounter.NextValue()));
            }
            catch { cpuFailed = true; return -1; }
        }

        void ReadDisk(out double read, out double write)
        {
            read = -1; write = -1;
            if (diskFailed) return;
            try
            {
                if (diskRead == null)
                {
                    diskRead = new PerformanceCounter("PhysicalDisk", "Disk Read Bytes/sec", "_Total");
                    diskWrite = new PerformanceCounter("PhysicalDisk", "Disk Write Bytes/sec", "_Total");
                    diskRead.NextValue(); diskWrite.NextValue();
                    read = 0; write = 0;
                    return;
                }
                read = diskRead.NextValue();
                write = diskWrite.NextValue();
            }
            catch { diskFailed = true; }
        }

        void ReadNet(out double inRate, out double outRate)
        {
            inRate = -1; outRate = -1;
            long rx = 0, tx = 0;
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    try
                    {
                        IPv4InterfaceStatistics st = ni.GetIPv4Statistics();
                        rx += st.BytesReceived;
                        tx += st.BytesSent;
                    }
                    catch { }
                }
            }
            catch { return; }

            DateTime now = DateTime.UtcNow;
            if (lastIn >= 0)
            {
                double sec = (now - lastNet).TotalSeconds;
                if (sec > 0)
                {
                    inRate = Math.Max(0, (rx - lastIn) / sec);
                    outRate = Math.Max(0, (tx - lastOut) / sec);
                }
            }
            else { inRate = 0; outRate = 0; }
            lastIn = rx; lastOut = tx; lastNet = now;
        }

        static InstanceDataCollection FindCounter(InstanceDataCollectionCollection all, string exact, params string[] parts)
        {
            if (all.Contains(exact)) return all[exact];
            foreach (InstanceDataCollection c in all.Values)
            {
                string n = c.CounterName.ToLowerInvariant();
                foreach (string p in parts) if (n.Contains(p)) return c;
            }
            return null;
        }

        static string Between(string s, string a, string b)
        {
            int i = s.IndexOf(a, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return "";
            i += a.Length;
            int j = s.IndexOf(b, i, StringComparison.OrdinalIgnoreCase);
            return j < 0 ? s.Substring(i) : s.Substring(i, j - i);
        }

        // GPU usage like Task Manager: sum per graphics adapter and engine type, then take the maximum
        float ReadGpu()
        {
            if (gpuFailed) return -1;
            try
            {
                if (gpuCat == null) gpuCat = new PerformanceCounterCategory("GPU Engine");
                InstanceDataCollectionCollection all = gpuCat.ReadCategory();
                InstanceDataCollection col = FindCounter(all, "Utilization Percentage", "util", "ausl"); // "ausl"/"dediziert": counter names on German Windows
                if (col == null) { gpuFailed = true; return -1; }

                Dictionary<string, double> sums = new Dictionary<string, double>();
                Dictionary<string, CounterSample> now = new Dictionary<string, CounterSample>();
                foreach (InstanceData d in col.Values)
                {
                    string name = d.InstanceName;
                    CounterSample cur = d.Sample;
                    now[name] = cur;
                    CounterSample prev;
                    if (!gpuPrev.TryGetValue(name, out prev)) continue;
                    float v = CounterSample.Calculate(prev, cur);
                    if (v <= 0 || float.IsNaN(v) || float.IsInfinity(v)) continue;
                    string key = Between(name, "luid_", "_phys") + "|" + Between(name, "engtype_", "\u0000");
                    double sum;
                    sums.TryGetValue(key, out sum);
                    sums[key] = sum + v;
                }
                gpuPrev = now;
                double max = 0;
                foreach (double v in sums.Values) if (v > max) max = v;
                return (float)Math.Min(100, max);
            }
            catch { gpuFailed = true; return -1; }
        }

        long ReadGpuMem()
        {
            if (gpuMemFailed) return -1;
            try
            {
                if (gpuMemCat == null) gpuMemCat = new PerformanceCounterCategory("GPU Adapter Memory");
                InstanceDataCollectionCollection all = gpuMemCat.ReadCategory();
                InstanceDataCollection col = FindCounter(all, "Dedicated Usage", "dedicated", "dediziert"); // localized counter name fallback
                if (col == null) { gpuMemFailed = true; return -1; }
                long max = 0;
                foreach (InstanceData d in col.Values) if (d.RawValue > max) max = d.RawValue;
                return max;
            }
            catch { gpuMemFailed = true; return -1; }
        }

        void ReadGpuInfo()
        {
            if (gpuInfoRead) return;
            gpuInfoRead = true;
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(
                    @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4) continue;
                        try
                        {
                            using (RegistryKey k = cls.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                long mem = ToLong(k.GetValue("HardwareInformation.qwMemorySize"));
                                if (mem <= 0) mem = ToLong(k.GetValue("HardwareInformation.MemorySize"));
                                if (mem > gpuTotal)
                                {
                                    gpuTotal = mem;
                                    gpuName = k.GetValue("DriverDesc") as string ?? "";
                                }
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        static long ToLong(object o)
        {
            if (o == null) return 0;
            if (o is long) return (long)o;
            if (o is int) return (long)(uint)(int)o;
            byte[] b = o as byte[];
            if (b != null)
            {
                if (b.Length >= 8) return BitConverter.ToInt64(b, 0);
                if (b.Length >= 4) return BitConverter.ToUInt32(b, 0);
            }
            return 0;
        }
    }
}
