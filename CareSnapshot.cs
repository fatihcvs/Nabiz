using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace Nabiz
{
    // Immutable after capture. This report never contains a delete target or a command line.
    internal sealed class CareSnapshot
    {
        internal sealed class Load
        {
            public int Valid, LongestRun, LongestValid;
            public double Peak = -1, Sum;
            public bool High { get { return LongestRun >= 3; } }
            public bool Ready { get { return LongestValid >= 3; } }

            internal void Measure(IEnumerable<Sample> samples, int index)
            {
                int run = 0, consecutive = 0;
                DateTime? previous = null;
                foreach (var point in samples)
                {
                    if (previous.HasValue && (point.Time <= previous.Value || point.Time - previous.Value > TimeSpan.FromSeconds(6)))
                        consecutive = run = 0;
                    previous = point.Time;
                    double value = point.Values[index];
                    if (!(value >= 0 && value <= 100)) { consecutive = run = 0; continue; }
                    Valid++;
                    Sum += value;
                    Peak = Math.Max(Peak, value);
                    run = value >= History.Limits[index] ? run + 1 : 0;
                    LongestRun = Math.Max(LongestRun, run);
                    LongestValid = Math.Max(LongestValid, ++consecutive);
                }
            }
        }

        public DateTime Time;
        public DiskInfo[] Drives = new DiskInfo[0];
        public StartupItem[] Startup;
        public InstalledApp[] Programs;
        public int TempCount = -1;
        public double TempBytes;
        public bool Partial;
        public readonly Load[] Metrics = { new Load(), new Load(), new Load(), new Load() };
        public int Concern { get { return Enumerable.Range(0,4).Where(i => Metrics[i].High)
            .OrderByDescending(i => Metrics[i].LongestRun).ThenByDescending(i => Metrics[i].Peak / History.Limits[i]).DefaultIfEmpty(-1).First(); } }
        public bool LowSpace { get { return Drives.Any(d => d.PercentFree < 10); } }
        public int Missing { get { return (Drives.Length == 0 ? 1 : 0) + (TempCount < 0 || Partial ? 1 : 0) +
            (Startup == null ? 1 : 0) + (Programs == null ? 1 : 0) + (Metrics.Any(m => !m.Ready) ? 1 : 0); } }

        public static CareSnapshot Collect(ProtectedFolders rules, CancellationToken token)
        {
            var result = new CareSnapshot();
            token.ThrowIfCancellationRequested();
            try { result.Drives = DiskInfo.List().Where(d => d.Total > 0).OrderBy(d => d.PercentFree).ToArray(); }
            catch (Exception) { }
            token.ThrowIfCancellationRequested();
            try { result.Startup = StartupItem.Read().ToArray(); }
            catch (Exception) { }
            token.ThrowIfCancellationRequested();
            try { result.Programs = InstalledApp.List().ToArray(); }
            catch (Exception) { }
            token.ThrowIfCancellationRequested();
            if (rules.Available)
            {
                try
                {
                    var found = Cleanup.Find(rules, null, token);
                    result.TempBytes = found.Files.Sum(f => (double)f.Size);
                    result.TempCount = found.Files.Count;
                    result.Partial = found.Limited || found.Skipped > 0;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { }
            }
            token.ThrowIfCancellationRequested();
            return result;
        }

        public void Complete(IEnumerable<Sample> history, DateTime now)
        {
            Time = now;
            var window = history.Where(s => s.Time >= now.AddMinutes(-1) && s.Time <= now).ToArray();
            if (window.Length == 0 || now - window.Last().Time > TimeSpan.FromSeconds(8)) return;
            for (int i = 0; i < 4; i++) Metrics[i].Measure(window, i);
        }

        public string Stamp { get { return Time.ToLocalTime().ToString("g", L.Culture); } }
        public string Headline
        {
            get
            {
                if (Concern >= 0) return L.F("Check {0} usage first", History.Names[Concern]);
                if (LowSpace) return L.F("Review space on {0}", Drives[0].Name);
                if (Missing > 0) return L.T("Some readings are missing");
                return L.T("No sustained overload or low space");
            }
        }

        public static string FreeChange(DiskInfo current, CareSnapshot previous)
        {
            var before = previous == null ? null : previous.Drives.FirstOrDefault(d => d.Name == current.Name && d.Total == current.Total);
            if (before == null) return "";
            double delta = (double)current.Free - before.Free;
            return L.F("Free space since last check  {0}", (delta < 0 ? "−" : delta > 0 ? "+" : "") + Format.Size(Math.Abs(delta)));
        }

        public InstalledApp[] Marked(ISet<string> flags)
        {
            return Programs == null ? new InstalledApp[0] : Programs.Where(p => flags.Contains(p.Key)).ToArray();
        }

        public string[] Overview(ISet<string> flags)
        {
            string disk = Drives.Length == 0 ? L.T("Drive information unavailable.") :
                L.F("{0}  ·  {1} free of {2}  ({3})", Drives[0].Name, Format.Size(Drives[0].Free), Format.Size(Drives[0].Total), Format.Percent(Drives[0].PercentFree,"0.#"));
            string load = Concern >= 0 ? L.F("{0}  ·  {1} consecutive high readings", History.Names[Concern], Metrics[Concern].LongestRun) :
                Metrics.Any(x => !x.Ready) ? L.T("Not enough readings for all resources") : L.T("No sustained high load in recent readings");
            string temp = TempCount < 0 ? L.T("Unavailable") : L.F("{0} files  ·  {1} to review", TempCount, Format.Size(TempBytes));
            string startup = Startup == null ? L.T("Unavailable") : L.F("{0} enabled  ·  {1} disabled  ·  {2} unknown",
                Startup.Count(s => s.Enabled == true), Startup.Count(s => s.Enabled == false), Startup.Count(s => !s.Enabled.HasValue));
            string apps = L.T("Unavailable");
            if (Programs != null)
            {
                var marked = Marked(flags);
                apps = marked.Length > 0 ? L.F("Marked  {0}  ·  Known size  {1}", marked.Length,
                    marked.Any(p => p.Bytes > 0) ? Format.Size(marked.Where(p => p.Bytes > 0).Sum(p => (double)p.Bytes)) : L.T("Unknown")) :
                    L.F("{0} listed  ·  {1} at least 1 GB", Programs.Length, Programs.Count(p => p.Bytes >= 1L << 30));
            }
            return new[] { disk, load, temp, startup, apps };
        }

        public string[] Guidance()
        {
            return new[] {
                Drives.Length == 0 ? L.T("Try again after a few seconds.") : LowSpace ? L.T("Less than 10% free. Open the map to find large folders.") : L.T("All listed drives have at least 10% free."),
                Concern >= 0 ? L.T("Compare the chart with what you were doing at the time.") : Metrics.Any(m => !m.Ready) ? L.T("Wait for three valid readings, then refresh.") : L.T("Three consecutive high readings trigger a warning."),
                TempCount < 0 ? L.T("Check folder protection and access.") : Partial ? L.T("Partial results. Some items could not be checked.") :
                    TempCount == 0 ? L.T("No files match these rules.") : L.T("Review logs and crash dumps before deleting anything."),
                L.T("Only Run entries for this account are listed. See Windows for other startup sources."),
                L.T("Sizes are estimates. Mark apps you rarely use in the list.")
            };
        }

        public static string[] Titles()
        {
            return new[] { L.T("Storage"), L.T("Load · last minute"), L.T("Temporary files"), L.T("Startup"), L.T("Installed apps") };
        }

        private static string SingleLine(string text)
        {
            return new string((text ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        }

        public IEnumerable<string> Details(int id, ISet<string> flags, CareSnapshot previous, bool names)
        {
            if (id == 0)
                foreach (var d in Drives)
                {
                    if (d != Drives[0]) yield return L.F("{0}  ·  {1} free of {2}  ({3})", d.Name, Format.Size(d.Free), Format.Size(d.Total), Format.Percent(d.PercentFree,"0.#"));
                    string diff = FreeChange(d, previous);
                    if (diff.Length > 0) yield return diff;
                }
            if (id == 1)
                for (int i = 0; i < Metrics.Length; i++)
                {
                    var m = Metrics[i];
                    yield return History.Names[i] + "    " + L.T("Average") + " " + Format.Percent(m.Valid == 0 ? -1 : m.Sum / m.Valid) +
                        "    " + L.T("Peak") + " " + Format.Percent(m.Peak) + "    " + L.F("Limit {0} · longest run {1}", Format.Percent(History.Limits[i]), m.LongestRun);
                }
            if (id == 2 && TempCount >= 0)
                yield return string.Join("     ", Cleanup.Suffix.Select((s,i) => "*" + s + "  " + L.F("{0}+ days", Cleanup.Days[i])));
            if (id == 3 && Startup != null && names)
                foreach (var s in Startup.Where(s => s.Enabled != false))
                    yield return SingleLine(s.Name) + "   ·   " + (s.Enabled == true ? L.T("Enabled") : L.T("Unknown"));
            if (id == 4 && Programs != null && names)
            {
                var list = Marked(flags);
                if (list.Length == 0) list = Programs.Where(p => p.Bytes > 0).Take(3).ToArray();
                foreach (var app in list)
                    yield return SingleLine(app.Name) + (string.IsNullOrWhiteSpace(app.Version) ? "" : "   ·   v" + SingleLine(app.Version)) +
                        "   ·   " + (app.Bytes > 0 ? Format.Size(app.Bytes) : L.T("Unknown"));
            }
        }

        public string Export(ISet<string> flags, CareSnapshot previous, bool names)
        {
            var output = new StringBuilder("Nabız 1.3   ·   " + L.T("Maintenance") + "   ·   " + Stamp);
            output.AppendLine().AppendLine(Headline);
            output.AppendLine(L.T("Read-only check. No changes made."));
            string[] labels = Titles(), values = Overview(flags), advice = Guidance();
            for (int i = 0; i < labels.Length; i++)
            {
                output.AppendLine().AppendLine(labels[i]).AppendLine(values[i]).AppendLine(advice[i]);
                foreach (string detail in Details(i, flags, previous, names)) output.AppendLine("  " + detail);
            }
            return output.ToString();
        }
    }
}
