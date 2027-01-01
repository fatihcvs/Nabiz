using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private static Button ActionButton(DependencyObject root, string name)
        {
            var button = root as Button;
            if (button != null && button.Visibility == Visibility.Visible &&
                System.Windows.Automation.AutomationProperties.GetName(button) == name) return button;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                var found = ActionButton(child, name);
                if (found != null) return found;
            }
            return null;
        }

        // Public-facing captures use fictional workloads, never the user's process list.
        public void VerifyDashboardActions()
        {
            const long gb = 1L << 30;
            var now = DateTime.UtcNow;
            var random = new Random(912);
            for (int i = 0; i <= 30; i++)
            {
                var sample = new Sample {
                    Time = now.AddSeconds(2 * (i - 30)),
                    Values = new[] { 24.0 + random.Next(23), 48.0 + random.Next(5), 15.0 + random.Next(26), 4.0 + random.Next(15) },
                    TotalMemory = 32 * gb, Temperature = 48, Read = 14 << 20, Write = 4 << 20
                };
                sample.UsedMemory = (long)(sample.TotalMemory * sample.Values[1] / 100);
                sample.Drives.Add(new DiskInfo { Name = "C:", Total = 512 * gb, Free = 160 * gb });
                sample.Drives.Add(new DiskInfo { Name = "D:", Total = 960 * gb, Free = 550 * gb });
                sample.Apps.Add(new AppUsage { Name = "Studio", Count = 2, Cpu = 12.8, Timed = true, Memory = 2 * gb });
                sample.Apps.Add(new AppUsage { Name = "Browser", Count = 5, Cpu = 5.4, Timed = true, Memory = 884 << 20 });
                sample.Apps.Add(new AppUsage { Name = "Explorer", Count = 1, Cpu = 2.3, Timed = true, Memory = 257 << 20 });
                sample.Apps.Add(new AppUsage { Name = "Music", Count = 1, Cpu = 1.7, Timed = true, Memory = 124 << 20 });
                history.Add(sample);
            }
            UpdateStatus();
            Navigate(0);
            if (ActionButton(content, L.T("Scan for files")) == null) throw new Exception("Missing cleanup shortcut");
            Picture("demo-tr",1240,842);
            ChangeLanguage(0);
            Picture("demo-en",1240,842);
            ToggleTheme();
            Picture("day-en",1240,842);
            ToggleTheme();
            ChangeLanguage(1);
            history.Latest.Drives[0].Free = 40 * gb;
            refresh();
            ActionButton(content, L.T("View disk map")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (page != 6 || indexing != null) throw new Exception("Storage shortcut");
            Console.WriteLine("OK low space opens map without starting scan");
            Navigate(0);
            history.Latest.Values[2] = 98;
            refresh();
            ActionButton(content, L.T("View chart")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!technical || metric != 2) throw new Exception("Wrong chart");
            Console.WriteLine("OK high load opens corresponding chart");
            Picture("demo-chart",1240,842);
            clock.Stop();
        }

        public void VerifyLanguages()
        {
            var titles = new[] { "Overview", "Genel bakış", "Übersicht", "Resumen", "Vue d’ensemble" };
            var reports = new HashSet<string>();
            foreach (int index in new[] { 0, 2, 3, 4, 1 })
            {
                technical = false;
                Navigate(0);
                var selector = (Button)sideBottom.Children[1];
                var picker = (System.Windows.Controls.Primitives.Popup)selector.Tag;
                var choices = (StackPanel)((Border)picker.Child).Child;
                if (choices.Children.Count != L.Codes.Length || !selector.IsEnabled) throw new Exception("Language picker");
                ((Button)choices.Children[index]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                L.Load();
                if (L.Index != index || heading.Text != titles[index] || !Window.Title.EndsWith(L.Names[index])) throw new Exception("Language UI");
                reports.Add(history.Export());
                Picture("main-" + L.Codes[index], 1240, 842);
                Navigate(7);
                Picture("copies-" + L.Codes[index], 974, 664);
                SetCleanTab(1);
                Navigate(1);
                Picture("browser-" + L.Codes[index], 974, 664);
                SetCleanTab(2);
                Render(true);
                if (index == 1) Picture("protected");
                SetCleanTab(0);
                foreach (int view in new[] { 0,1,2,3,4,5,6,7 })
                {
                    Navigate(view);
                    if (view == 3) { installedView = true; Render(true); }
                    var root = (Grid)Window.FindName("Root");
                    root.Measure(new Size(974,664));
                    root.Arrange(new Rect(0,0,974,664));
                    root.UpdateLayout();
                    if (heading.ActualWidth < heading.DesiredSize.Width || heading.DesiredSize.Width + actions.DesiredSize.Width > ((Grid)Window.FindName("Header")).ActualWidth)
                        throw new Exception("Header overflow " + index + ", page " + view);
                    if (menu.ActualHeight < menu.DesiredSize.Height) throw new Exception("Menu overflow");
                }
                installedView = false;
                Console.WriteLine("OK UI language and compact layout " + L.Codes[index]);
            }
            if (reports.Count != 5) throw new Exception("Report languages");
            Console.WriteLine("OK session reports in all languages");
            Navigate(0);
        }

        public void VerifyCopies(string root, DuplicateFinder result, CopyGroup group)
        {
            duplicateRoot = root;
            duplicateResult = result;
            Navigate(7);
            Picture("matches");
            viewedGroup = group;
            Render(true);
            Picture("before-keep");
            group.Keep = group.Copies[0];
            Render(true);
            Picture("after-keep", 974, 664);
            group.Keep = null;
            duplicateRoot = null;
            viewedGroup = null;
            duplicateResult = null;
            Navigate(0);
        }
    }

    internal static class MaintenanceTests
    {
        private static void Check(bool state, string name)
        {
            if (!state) throw new Exception(name);
            Console.WriteLine("OK " + name);
        }

        public static void Run(MainWindow ui)
        {
            string root = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, "copytest-" + Guid.NewGuid().ToString("N"))).FullName;
            var created = new List<string>();
            Action<string, string> add = delegate(string name, string text)
            {
                string path = Path.Combine(root, name);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, text);
                created.Add(path);
            };
            try
            {
                string nonce = "NabizCopy-" + Guid.NewGuid().ToString("N");
                string same = new string('A', 270000);
                add(@"Çizimler\örnek.dat", same);
                add(@"Kopyalar\" + nonce + ".bin", same);
                add("farklı.dat", same.Substring(1) + "B");
                add("empty.dat", "");
                add("empty2.dat", "");
                add("unpaired.txt", "unique");
                add(@"KopyalarEk\dosya.txt", "hello");
                var rules = new ProtectedFolders();
                var result = DuplicateFinder.Find(root, 1, rules, CancellationToken.None, null);
                Check(result.Groups.Count == 1 && result.Groups[0].Copies.Count == 2 && result.Groups[0].Extra == same.Length, "identical bytes and different names");
                Check(result.Examined == 3, "different final byte, singletons and empty files excluded");
                Check(DuplicateFinder.Find(root, 1048576, rules, CancellationToken.None, null).Groups.Count == 0, "minimum duplicate size");
                var group = result.Groups[0];
                ui.VerifyCopies(root, result, group);
                var target = group.Copies.Single(x => x.PathName == created[1]);
                var source = group.Copies.Single(x => x != target);
                Check(group.VerifyPair(target, CancellationToken.None) == null, "requires explicit keeper");
                group.Keep = source;
                Check(group.VerifyPair(source, CancellationToken.None) == null, "keeper cannot be recycled");
                string excluded = Path.GetDirectoryName(target.PathName);
                Check(rules.Update(excluded, true) && new ProtectedFolders().Covers(target.PathName) && !rules.Covers(created[6]), "exclusion persistence and path boundary");
                Check(!target.Current() && DuplicateFinder.Find(root, 1, rules, CancellationToken.None, null).Groups.Count == 0, "exclusions invalidate prior selection");
                Check(rules.Update(excluded, false) && !new ProtectedFolders().Covers(target.PathName), "remove folder protection");
                using (var held = group.VerifyPair(target, CancellationToken.None))
                {
                    Check(held != null && !source.Current(), "keeper locked through recycle");
                    Check(target.Recycle(IntPtr.Zero) && File.Exists(source.PathName), "recycle verified duplicate only");
                }
                DiskTests.RestoreProbe(target.PathName, nonce);
                Check(File.ReadAllText(target.PathName) == same && File.ReadAllText(source.PathName) == same, "duplicate restored intact");
                var originalTime = File.GetLastWriteTimeUtc(source.PathName);
                File.WriteAllText(source.PathName, "B" + same.Substring(1));
                File.SetLastWriteTimeUtc(source.PathName, originalTime);
                bool blocked;
                try { using (var held = group.VerifyPair(target, CancellationToken.None)) blocked = held == null; }
                catch (IOException) { blocked = true; }
                Check(blocked, "modified keeper blocked before recycle");
                bool cancelled = false;
                try { DuplicateFinder.Find(root, 1, rules, new CancellationToken(true), null); }
                catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled, "duplicate scan cancellation");

                string profile = @"BraveSoftware\Brave-Browser\User Data\Default\";
                string cache = profile + @"Code Cache\js\";
                add(cache + "ab12345678901234_0", "cache");
                string entry = created.Last();
                add(cache + "not-cache.txt", "keep");
                add(profile + "History", "keep");
                add(profile + "Cookies", "keep");
                add(profile + @"Cache\Cache_Data\f_000123", "keep");
                add(profile + @"Code Cache\wasm\aaaaaaaaaaaaaaaa_1", "old");
                string wasm = created.Last();
                foreach (var path in created.Skip(7))
                {
                    File.SetCreationTimeUtc(path, DateTime.UtcNow.AddDays(-10));
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-10));
                }
                add(cache + "ab12345678901235_0", "fresh");
                bool running = true;
                Func<string,bool> check = name => running;
                var browser = new BrowserCache(7, root, check);
                Check(browser.Open[2] && Cleanup.Find(rules, browser).Files.Count == 0, "open browser skipped");
                running = false;
                browser = new BrowserCache(7, root, check);
                var scan = Cleanup.Find(rules,browser);
                Check(scan.Files.Count == 2 && !scan.Files.Any(f => f.Selected) && scan.Files.All(f => f.Path == entry || f.Path == wasm), "code cache allowlist only");
                Check(Cleanup.Find(rules,new BrowserCache(14, root,check)).Files.Count == 0, "cache age filters");
                var file = scan.Files.Single(f => f.Path == entry);
                file.Selected = true;
                running = true;
                Check(!Cleanup.DeleteSelected(file) && File.Exists(entry), "browser reopened after scan");
                running = false;
                string js = Path.GetDirectoryName(entry);
                rules.Update(js, true);
                Check(!Cleanup.DeleteSelected(file) && Cleanup.Find(rules,browser).Files.Count == 1, "cache protection on preview and delete");
                rules.Update(js, false);
                Check(Cleanup.DeleteSelected(file) && !File.Exists(entry) && created.Skip(8).All(File.Exists), "only selected cache fixture removed");
                int next = created.Count;
                add(@"Google\Chrome\User Data\Profile 2\Code Cache\js\1234567890abcdef_0", "old Chrome");
                add(@"Microsoft\Edge\User Data\Profile 1\Code Cache\wasm\1234567890abcdef_1", "old Edge");
                add(@"Google\Chrome\User Data\Guest Profile\Code Cache\js\1234567890abcdef_0", "guest");
                foreach (string item in created.Skip(next))
                {
                    File.SetCreationTimeUtc(item, DateTime.UtcNow.AddDays(-35));
                    File.SetLastWriteTimeUtc(item, DateTime.UtcNow.AddDays(-35));
                }
                var old = Cleanup.Find(rules, new BrowserCache(30, root, check)).Files;
                Check(old.Count == 2 && old.Any(f => f.Kind == 0 && f.Path == created[next]) &&
                    old.Any(f => f.Kind == 1 && f.Path == created[next+1]), "Chrome and Edge numbered profiles at 30 days");
                var closedOnly = Cleanup.Find(rules, new BrowserCache(30, root, name => name == "msedge")).Files;
                Check(closedOnly.Count == 1 && closedOnly[0].Kind == 0, "skip only the running browser");
                if (!Preferences.Save("protected", new[] { "invalid path" })) throw new Exception("Configuration fixture");
                var broken = new ProtectedFolders();
                Check(!broken.Available && broken.Covers(entry) && Cleanup.Find(broken, browser).Files.Count == 0,
                    "unreadable exclusions block cleanup");
                if (!Preferences.Save("protected", new string[0])) throw new Exception("Cannot reset fixture");
            }
            finally
            {
                foreach (var file in created) if (File.Exists(file)) File.Delete(file);
                foreach (var dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length)) Directory.Delete(dir);
                Directory.Delete(root);
            }
        }
    }
}
