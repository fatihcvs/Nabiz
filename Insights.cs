using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace Nabiz
{
    internal sealed class Incident
    {
        public DateTime Time;
        public Func<string> LocalTitle, LocalDetail, LocalAdvice;
        public string Title { get { return LocalTitle(); } }
        public string Detail { get { return LocalDetail(); } }
        public string Recommendation { get { return LocalAdvice(); } }
        public int ReviewMetric;
        public double[] Peaks;
        public string Report()
        {
            return Time.ToLocalTime().ToString("dd.MM.yyyy HH:mm:ss") + "   " + Title + Environment.NewLine +
                string.Join("    ", Peaks.Select((value, index) => History.Names[index] + " " + Format.Percent(value))) +
                Environment.NewLine + Detail + Environment.NewLine + Recommendation;
        }
    }

    internal sealed class History
    {
        public static string[] Names { get { return new[] { L.T("CPU"), L.T("Memory"), L.T("GPU"), L.T("Disk") }; } }
        public static readonly double[] Limits = { 85, 90, 95, 95 };
        public readonly List<Sample> Samples = new List<Sample>();
        public readonly List<Incident> Incidents = new List<Incident>();
        private readonly int[] consecutive = new int[4];
        private readonly DateTime[] lastRaised = new DateTime[4];
        public Sample Latest { get { return Samples.LastOrDefault(); } }

        public void Add(Sample sample)
        {
            if (Latest != null && (sample.Time < Latest.Time || sample.Time - Latest.Time > TimeSpan.FromSeconds(6)))
            {
                Samples.Clear();
                Array.Clear(consecutive, 0, 4);
            }
            Samples.Add(sample);
            Samples.RemoveAll(point => point.Time < sample.Time.AddMinutes(-15));
            for (int metric = 0; metric < 4; metric++)
            {
                consecutive[metric] = sample.Values[metric] >= Limits[metric] ? consecutive[metric] + 1 : 0;
                if (consecutive[metric] != 3 || sample.Time - lastRaised[metric] < TimeSpan.FromMinutes(1)) continue;
                lastRaised[metric] = sample.Time;
                Record(metric);
            }
        }

        public void Record(int metric)
        {
            if (Latest == null) return;
            var window = Samples.Where(s => s.Time >= Latest.Time.AddSeconds(-30)).ToArray();
            var peaks = Enumerable.Range(0, 4).Select(i => window.Max(p => p.Values[i])).ToArray();
            int review = metric;
            if (metric < 0)
            {
                review = Enumerable.Range(0, 4).Where(i => peaks[i] >= Limits[i])
                    .OrderByDescending(i => window.Count(p => p.Values[i] >= Limits[i]))
                    .ThenByDescending(i => peaks[i] / Limits[i]).DefaultIfEmpty(-1).First();
            }
            var point = window.OrderByDescending(p => p.Values[review < 0 ? 0 : review]).First();
            DateTime start = window[0].Time, end = Latest.Time;
            var entry = new Incident { Time = end, ReviewMetric = review, Peaks = peaks };
            entry.LocalTitle = () => metric < 0 ? L.T("Stutter you marked") : Names[metric] + (" " + L.T("load is high"));
            entry.LocalDetail = () => Describe(start, end, point, metric, review);
            entry.LocalAdvice = () => Advice(review);
            Incidents.Insert(0, entry);
            if (Incidents.Count > 100) Incidents.RemoveAt(Incidents.Count - 1);
        }

        private static string Describe(DateTime start, DateTime end, Sample point, int metric, int review)
        {
            var notes = new StringBuilder();
            notes.Append((L.T("Sample window") + " ") + start.ToLocalTime().ToString("HH:mm:ss") + " – " + end.ToLocalTime().ToString("HH:mm:ss") + ". ");
            if (metric < 0)
            {
                notes.Append(review >= 0 ? Names[review] + (" " + L.T("reached the alert level.") + " ") : (L.T("No measured resource reached the alert level.") + " "));
            }
            else notes.Append(Names[metric] + (" " + L.T("reached at least") + " ") + Format.Percent(Limits[metric]) + (" " + L.T("for three consecutive readings.") + " "));
            if (review == 1)
            {
                var top = point.Apps.Where(a => a.Memory > 0).OrderByDescending(a => a.Memory).FirstOrDefault();
                if (top != null) notes.Append((L.T("Largest private memory use at peak") + " ") + top.Name + " (" + Format.Size(top.Memory) + "). ");
            }
            else if (review == 2) notes.Append((L.T("High GPU usage is common in games and rendering.") + " "));
            else if (review == 3) notes.Append((L.T("Busiest physical disk") + " ") + point.DiskName + (L.T(". Total read") + " ") + Format.Rate(point.Read) + (L.T(", write") + " ") + Format.Rate(point.Write) + ". ");
            if (metric == 0 || metric == -1)
            {
                var top = point.Apps.Where(a => a.Timed && a.Cpu >= 0.1).OrderByDescending(a => a.Cpu).Take(3).ToList();
                if (top.Count > 0)
                    notes.Append((L.T("Top processes at peak CPU") + " ") + string.Join(", ", top.Select(a => a.Name + " " + Format.Percent(a.Cpu, "0.#"))) + ".");
            }
            return notes.ToString().Trim();
        }

        internal static string Advice(int review)
        {
            string[] advice = {
                L.T("If a background app stays near the top, try lowering its priority in Focus mode and repeat the task."),
                L.T("Sort by memory. Close unused tabs and check the chart again."),
                L.T("Try a lower frame rate cap or graphics quality and measure the same scene again."),
                L.T("Pause any downloads or copies and compare disk activity. I/O also includes network traffic.")
            };
            return review < 0 ? L.T("Brief stutters can fall between samples. Mark another one and compare the top processes.") : advice[review];
        }

        public string Export()
        {
            return L.T("Nabız 1.7  •  Session report") + Environment.NewLine +
                L.T("Values show peaks up to 30 seconds before each event. Concurrent activity alone cannot identify the cause.") +
                Environment.NewLine + Environment.NewLine +
                string.Join(Environment.NewLine + Environment.NewLine, Incidents.Select(i => i.Report()));
        }
    }

    internal sealed class StartupItem
    {
        public string Name;
        public bool? Enabled;
        internal StartupControl Control;
        public static List<StartupItem> Read()
        {
            var result = new List<StartupItem>();
            using (var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            using (var status = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"))
            {
                if (run == null) return result;
                foreach (var name in run.GetValueNames().OrderBy(n => n))
                {
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var bytes = status == null ? null : status.GetValue(name) as byte[];
                    bool? enabled = null;
                    if (bytes != null && bytes.Length >= 4)
                    {
                        if (bytes[0] == 2 || bytes[0] == 6) enabled = true;
                        if (bytes[0] == 3 || bytes[0] == 7) enabled = false;
                    }
                    result.Add(new StartupItem { Name = name, Enabled = enabled, Control=StartupControl.Read(run,status,name) });
                }
            }
            return result;
        }
    }

    // Only already running, user-selected programs from the supported set can be adjusted.
    internal sealed class FocusSession : IDisposable
    {
        public static readonly string[] Supported = { "Discord", "steamwebhelper", "Spotify", "brave", "chrome", "msedge", "firefox", "slack", "Telegram", "Teams", "ms-teams" };
        public readonly HashSet<string> Selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<Process> changed = new List<Process>();
        public bool Active { get { return changed.Count > 0; } }
        public int Count { get { return changed.Count; } }

        public int Start()
        {
            if (Active) return 0;
            int skipped = 0;
            int session;
            using (var self = Process.GetCurrentProcess()) session = self.SessionId;
            foreach (string name in Supported.Where(n => Selected.Contains(n)))
            {
                foreach (var process in Process.GetProcessesByName(name))
                {
                    bool keep = false;
                    try
                    {
                        if (process.SessionId != session || process.HasExited || process.PriorityClass != ProcessPriorityClass.Normal) continue;
                        // Holding the Process object keeps a handle to this specific process instance.
                        IntPtr handle = process.Handle;
                        process.PriorityClass = ProcessPriorityClass.BelowNormal;
                        changed.Add(process);
                        keep = true;
                    }
                    catch (InvalidOperationException) { skipped++; }
                    catch (System.ComponentModel.Win32Exception) { skipped++; }
                    finally { if (!keep) process.Dispose(); }
                }
            }
            return skipped;
        }

        public int Restore()
        {
            foreach (var process in changed.ToArray())
            {
                try
                {
                    process.Refresh();
                    if (!process.HasExited && process.PriorityClass == ProcessPriorityClass.BelowNormal)
                        process.PriorityClass = ProcessPriorityClass.Normal;
                }
                catch (System.ComponentModel.Win32Exception) { continue; }
                catch (InvalidOperationException) { }
                changed.Remove(process);
                process.Dispose();
            }
            return changed.Count;
        }
        public void Dispose()
        {
            Restore();
            foreach (var process in changed) process.Dispose();
            changed.Clear();
        }
    }
}
