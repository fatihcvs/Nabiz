using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Nabiz
{
    internal static class Format
    {
        public static CultureInfo Tr { get { return L.Culture; } }
        public static string Number(double value, string pattern = "0.#") { return value.ToString(pattern, Tr); }
        public static string Percent(double value, string pattern = "0")
        {
            if (value < 0) return "—";
            return L.Index == 1 ? "%" + Number(value, pattern) : Number(value, pattern) + (L.Index == 0 ? "%" : " %");
        }
        public static string Size(double bytes)
        {
            if (bytes < 0) return "—";
            var units = new[] { "B", "KB", "MB", "GB", "TB", "PB" };
            int i = 0;
            while (bytes >= 1024 && i + 1 < units.Length) { bytes /= 1024; i++; }
            return Number(bytes, i < 2 ? "0" : "0.#") + " " + units[i];
        }
        public static string Rate(double bytes) { return bytes < 0 ? "—" : Size(bytes) + (L.Index == 1 ? "/sn" : "/s"); }
        public static double Clamp(double value) { return Math.Min(100, Math.Max(0, value)); }
    }

    internal class DiskInfo
    {
        public string Name;
        public long Free, Total;
        public double PercentFree { get { return 100.0 * Free / Total; } }
        public static List<DiskInfo> List()
        {
            var result = new List<DiskInfo>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady || drive.TotalSize < 1) continue;
                    result.Add(new DiskInfo { Name = drive.Name.TrimEnd('\\'), Free = drive.AvailableFreeSpace, Total = drive.TotalSize });
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return result;
        }
    }

    internal sealed class AppUsage
    {
        public string Name;
        public int Count;
        public double Cpu;
        public long Memory = -1;
        public double IO;
        public bool Timed, MeasuredIO;
    }

    internal sealed class Sample
    {
        public DateTime Time = DateTime.UtcNow;
        public double[] Values = { -1, -1, -1, -1 };
        public long TotalMemory, UsedMemory;
        public double Read = -1, Write = -1, Download = -1, Upload = -1;
        public int Temperature = -1;
        public string GpuName, CpuName, DiskName;
        public List<DiskInfo> Drives = new List<DiskInfo>();
        public List<AppUsage> Apps = new List<AppUsage>();
    }

    // English counter names are resolved by PDH, including on Turkish installations.
    internal sealed class Counters : IDisposable
    {
        private IntPtr query, idle, read, write, engines, processId, privateSet;
        private const uint DoubleFormat = 0x200;
        [StructLayout(LayoutKind.Sequential)]
        private struct Item { public IntPtr Name; public uint Status; public double Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQuery(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bytes, out uint count, IntPtr buffer);

        public Counters(bool includeGpu)
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out query) != 0) return;
            PdhAddEnglishCounter(query, @"\PhysicalDisk(*)\% Idle Time", IntPtr.Zero, out idle);
            PdhAddEnglishCounter(query, @"\PhysicalDisk(*)\Disk Read Bytes/sec", IntPtr.Zero, out read);
            PdhAddEnglishCounter(query, @"\PhysicalDisk(*)\Disk Write Bytes/sec", IntPtr.Zero, out write);
            PdhAddEnglishCounter(query, @"\Process(*)\ID Process", IntPtr.Zero, out processId);
            PdhAddEnglishCounter(query, @"\Process(*)\Working Set - Private", IntPtr.Zero, out privateSet);
            if (includeGpu)
                PdhAddEnglishCounter(query, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out engines);
        }

        private static Dictionary<string, double> Values(IntPtr counter)
        {
            var result = new Dictionary<string, double>();
            if (counter == IntPtr.Zero) return result;
            uint bytes = 0, count;
            PdhGetFormattedCounterArray(counter, DoubleFormat, ref bytes, out count, IntPtr.Zero);
            if (bytes == 0 || bytes > 16 * 1024 * 1024) return result;
            IntPtr buffer = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (PdhGetFormattedCounterArray(counter, DoubleFormat, ref bytes, out count, buffer) != 0) return result;
                int stride = Marshal.SizeOf(typeof(Item));
                var occurrences = new Dictionary<string, int>();
                for (int i = 0; i < count && (i + 1) * stride <= bytes; i++)
                {
                    var item = (Item)Marshal.PtrToStructure(IntPtr.Add(buffer, i * stride), typeof(Item));
                    if (item.Name == IntPtr.Zero) continue;
                    string name = Marshal.PtrToStringUni(item.Name);
                    if (name == "_Total") continue;
                    // PDH can return identical instance names for several processes.
                    // Preserve their ordinal even when one value in the array is invalid.
                    int ordinal;
                    occurrences.TryGetValue(name, out ordinal);
                    occurrences[name] = ordinal + 1;
                    if (item.Status > 1 || double.IsNaN(item.Value) || double.IsInfinity(item.Value)) continue;
                    result[ordinal == 0 ? name : name + "\0" + ordinal] = item.Value;
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
            return result;
        }

        public Dictionary<int, long> Read(Sample sample)
        {
            var memory = new Dictionary<int, long>();
            if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0) return memory;
            var identifiers = Values(processId);
            foreach (var pair in Values(privateSet))
            {
                double pid;
                if (identifiers.TryGetValue(pair.Key, out pid) && pid > 4)
                    memory[(int)pid] = (long)pair.Value;
            }
            var disks = Values(idle);
            if (disks.Count > 0)
            {
                var busy = disks.OrderBy(pair => pair.Value).First();
                sample.Values[3] = Format.Clamp(100 - busy.Value);
                sample.DiskName = busy.Key;
            }
            var reads = Values(read);
            var writes = Values(write);
            if (reads.Count != 0) sample.Read = reads.Values.Sum();
            if (writes.Count != 0) sample.Write = writes.Values.Sum();
            if (engines == IntPtr.Zero) return memory;
            var totals = new Dictionary<string, double>();
            foreach (var item in Values(engines))
            {
                int offset = item.Key.IndexOf("luid_", StringComparison.Ordinal);
                if (offset < 0) continue;
                string key = item.Key.Substring(offset);
                double total;
                totals.TryGetValue(key, out total);
                totals[key] = total + item.Value;
            }
            if (totals.Count > 0) sample.Values[2] = Format.Clamp(totals.Values.Max());
            return memory;
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            query = IntPtr.Zero;
        }
    }

    internal sealed class Nvidia : IDisposable
    {
        private IntPtr device;
        private bool initialized;
        public bool Available { get { return device != IntPtr.Zero; } }
        public string Name;
        [StructLayout(LayoutKind.Sequential)]
        private struct Utilization { public uint Gpu, Memory; }
        [DllImport("nvml.dll")] private static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] private static extern int nvmlShutdown();
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr handle);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetName(IntPtr handle, System.Text.StringBuilder name, uint length);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetUtilizationRates(IntPtr handle, out Utilization utilization);
        [DllImport("nvml.dll")] private static extern int nvmlDeviceGetTemperature(IntPtr handle, uint sensor, out uint value);

        public Nvidia()
        {
            try
            {
                if (!File.Exists(Path.Combine(Environment.SystemDirectory, "nvml.dll"))) return;
                initialized = nvmlInit_v2() == 0;
                if (!initialized || nvmlDeviceGetHandleByIndex_v2(0, out device) != 0) { device = IntPtr.Zero; return; }
                Utilization check;
                if (nvmlDeviceGetUtilizationRates(device, out check) != 0) { device = IntPtr.Zero; return; }
                var name = new System.Text.StringBuilder(128);
                if (nvmlDeviceGetName(device, name, 128) == 0) Name = name.ToString();
            }
            catch (Exception) { device = IntPtr.Zero; }
        }
        public void Read(Sample sample)
        {
            if (!Available) return;
            try
            {
                Utilization usage;
                uint temperature;
                if (nvmlDeviceGetUtilizationRates(device, out usage) == 0) sample.Values[2] = Format.Clamp(usage.Gpu);
                if (nvmlDeviceGetTemperature(device, 0, out temperature) == 0) sample.Temperature = (int)temperature;
                sample.GpuName = Name;
            }
            catch (EntryPointNotFoundException) { }
        }
        public void Dispose()
        {
            if (initialized) { try { nvmlShutdown(); } catch (EntryPointNotFoundException) { } }
            initialized = false;
        }
    }

    internal sealed class Sampler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Memory
        {
            public uint Length, Load;
            public ulong Total, Available, TotalPage, FreePage, TotalVirtual, AvailableVirtual, Extended;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct IO { public ulong Reads, Writes, Other, ReadBytes, WriteBytes, OtherBytes; }
        [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref Memory status);
        [DllImport("kernel32.dll")] private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll")] private static extern bool GetProcessIoCounters(IntPtr process, out IO counters);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        private struct Point { public long Created, Cpu; public ulong Bytes; public bool HasIO; }
        private Dictionary<int, Point> previous = new Dictionary<int, Point>();
        private readonly Nvidia nvidia = new Nvidia();
        private readonly Counters counters;
        private readonly string cpuName;
        private long lastTotal, lastIdle, lastStamp;
        private Dictionary<string, Tuple<long, long>> network = new Dictionary<string, Tuple<long, long>>();
        private List<DiskInfo> drives;
        private DateTime driveTime;

        public Sampler()
        {
            counters = new Counters(!nvidia.Available);
            try { cpuName = Convert.ToString(Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "")).Trim(); }
            catch (Exception) { cpuName = ""; }
        }

        private List<AppUsage> Processes(double seconds, Dictionary<int, long> privateMemory)
        {
            var current = new Dictionary<int, Point>();
            var apps = new Dictionary<string, AppUsage>(StringComparer.OrdinalIgnoreCase);
            foreach (Process process in Process.GetProcesses())
            using (process)
            {
                IntPtr handle = IntPtr.Zero;
                try
                {
                    if (process.Id <= 4) continue;
                    string name = process.ProcessName;
                    long memory;
                    handle = OpenProcess(0x1000, false, process.Id);
                    if (handle == IntPtr.Zero) continue;
                    long created, exited, kernel, user;
                    if (!GetProcessTimes(handle, out created, out exited, out kernel, out user)) continue;
                    IO io;
                    bool measured = GetProcessIoCounters(handle, out io);
                    var now = new Point { Created = created, Cpu = kernel + user, Bytes = io.ReadBytes + io.WriteBytes, HasIO = measured };
                    current[process.Id] = now;
                    AppUsage group;
                    if (!apps.TryGetValue(name, out group)) apps[name] = group = new AppUsage { Name = name };
                    group.Count++;
                    if (privateMemory.TryGetValue(process.Id, out memory)) group.Memory = Math.Max(0, group.Memory) + memory;
                    Point old;
                    if (seconds <= 0 || !previous.TryGetValue(process.Id, out old) || created != old.Created) continue;
                    group.Timed = true;
                    group.Cpu += Math.Max(0, now.Cpu - old.Cpu) / (seconds * TimeSpan.TicksPerSecond * Environment.ProcessorCount) * 100;
                    if (measured && old.HasIO && now.Bytes >= old.Bytes)
                    {
                        group.MeasuredIO = true;
                        group.IO += (now.Bytes - old.Bytes) / seconds;
                    }
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                finally { if (handle != IntPtr.Zero) CloseHandle(handle); }
            }
            previous = current;
            return apps.Values.OrderByDescending(app => app.Cpu).ThenByDescending(app => app.Memory).ToList();
        }

        private void Network(Sample sample, double seconds)
        {
            var next = new Dictionary<string, Tuple<long, long>>();
            try
            {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    var stats = adapter.GetIPStatistics();
                    var point = Tuple.Create(stats.BytesReceived, stats.BytesSent);
                    next[adapter.Id] = point;
                    Tuple<long, long> old;
                    if (seconds <= 0 || !network.TryGetValue(adapter.Id, out old)) continue;
                    sample.Download = Math.Max(0, sample.Download) + Math.Max(0, point.Item1 - old.Item1) / seconds;
                    sample.Upload = Math.Max(0, sample.Upload) + Math.Max(0, point.Item2 - old.Item2) / seconds;
                }
            }
            catch (NetworkInformationException) { }
            network = next;
        }

        public Sample Read()
        {
            var sample = new Sample { CpuName = cpuName };
            long idle, kernel, user;
            long stamp = Stopwatch.GetTimestamp();
            double seconds = lastStamp == 0 ? 0 : (stamp - lastStamp) / (double)Stopwatch.Frequency;
            lastStamp = stamp;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                long total = kernel + user;
                if (lastTotal > 0 && total > lastTotal)
                    sample.Values[0] = Format.Clamp(100.0 * (1 - (idle - lastIdle) / (double)(total - lastTotal)));
                lastIdle = idle;
                lastTotal = total;
            }
            var memory = new Memory { Length = (uint)Marshal.SizeOf(typeof(Memory)) };
            if (GlobalMemoryStatusEx(ref memory) && memory.Total > 0)
            {
                sample.TotalMemory = (long)memory.Total;
                sample.UsedMemory = (long)(memory.Total - memory.Available);
                sample.Values[1] = 100.0 * sample.UsedMemory / sample.TotalMemory;
            }
            var privateMemory = counters.Read(sample);
            nvidia.Read(sample);
            sample.Apps = Processes(seconds, privateMemory);
            Network(sample, seconds);
            if (drives == null || sample.Time - driveTime >= TimeSpan.FromSeconds(12))
            {
                drives = DiskInfo.List();
                driveTime = sample.Time;
            }
            sample.Drives = drives;
            return sample;
        }

        public void Dispose() { counters.Dispose(); nvidia.Dispose(); }
    }
}
