using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private void Picture(string file, int width = 1210, int height = 820)
        {
            var root = (Grid)Window.FindName("Root");
            root.Measure(new Size(width, height));
            root.Arrange(new Rect(0, 0, width, height));
            root.UpdateLayout();
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(file + ".png")) encoder.Save(stream);
            Console.WriteLine(file + "  content " + content.ActualWidth + " x " + content.ActualHeight);
        }

        public void VerifyScreens(Sample[] samples)
        {
            foreach (var s in samples) history.Add(s);
            UpdateStatus();
            Navigate(0);
            Picture("home");
            Picture("small", 940, 630);
            technical = true;
            Render(true);
            Picture("technical");
            metric = 3;
            duration = 2;
            Render(false);
            Picture("long", 940, 660);
            Navigate(1);
            Picture("cleanup");
            scan = Cleanup.Find();
            Console.WriteLine("Read-only scan " + scan.Files.Count + " files " + Format.Size(scan.Files.Sum(f => f.Size)));
            if (scan.Files.Any(f => f.Selected)) throw new Exception("Pre-selected!");
            Render(true);
            Picture("found");
            Navigate(2);
            Picture("focus");
            Navigate(3);
            Picture("start");
            installedView = true;
            Render(true);
            Picture("installed");
            installedView = false;
            Navigate(4);
            Picture("empty");
            history.Record(-1);
            Render(true);
            Picture("events");
            if (!history.Export().Contains("İşaretlediğin takılma")) throw new Exception("Report failed");
            Navigate(5);
            Picture("about");
            clock.Stop();
        }

        public void VerifyLiveWindow(Application application)
        {
            Window.WindowStartupLocation = WindowStartupLocation.Manual;
            Window.Left = -30000;
            Window.Top = -30000;
            Window.ShowInTaskbar = false;
            Window.ShowActivated = false;
            var timeout = Stopwatch.StartNew();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            string diskFixture = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, "Nabiz-Map-" + Guid.NewGuid().ToString("N"))).FullName;
            string archive = Directory.CreateDirectory(Path.Combine(diskFixture, "Örnek")).FullName;
            string example = Path.Combine(archive, "probe.txt");
            File.WriteAllText(example, "Nabiz");
            int step = 0,driverClicks=0,appClicks=0;
            driverCheck=delegate{
                var sample=new DriverOffers{Code=2};
                sample.Items.Add(SampleDriver());
                return sample;
            };
            confirmBackup=()=>true;
            driverInstall=(pkg,stage)=>{driverClicks++;stage("Downloading…");Thread.Sleep(60);return InstallStatus.Cancelled;};
            softwareCheck=DemoApps;
            softwareInstall=(offer,stage)=>{
                if(offer.Id!="Slate.Editor")throw new Exception("Wrong row");
                appClicks++;stage("Installing…");return InstallStatus.Done;
            };
            timer.Tick += delegate
            {
                if (timeout.Elapsed.TotalSeconds > 25) throw new Exception("Timed out at step " + step);
                if (history.Samples.Count < 2) return;
                if (step == 0)
                {
                    var modes = (StackPanel)actions.Children.OfType<Border>().Single().Child;
                    ((Button)modes.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (!technical) throw new Exception("Mode switch failed");
                    step++;
                    return;
                }
                if (step == 1)
                {
                    ActionButton(menu,L.T("Mark stutter")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (page != 4 || history.Incidents.Count == 0) throw new Exception("Mark failed");
                    ActionButton(menu,L.T("Cleanup")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ((Button)actions.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    step++;
                    return;
                }
                if (step == 10)
                {
                    if(recording.Points.Count<3) return;
                    trayMenu.Items[1].PerformClick();
                    if(recording.Marks.Count!=1 || Window.IsVisible) throw new Exception("Tray mark failed");
                    Console.WriteLine("OK live recording and stutter marker while hidden");
                    trayMenu.Items[0].PerformClick();
                    if(!Window.IsVisible || tray.Visible) throw new Exception("Tray restore failed");
                    ActionButton(actions,L.T("Stop recording")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(recording!=null || completed==null || completed.Points.Count<3) throw new Exception("Live stop failed");
                    Console.WriteLine("OK restore from tray and finish live recording");
                    Navigate(0);
                    ActionButton(actions,L.T("Simple")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ActionButton(content,L.T("Alerts")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Window.UpdateLayout();
                    step++;
                    return;
                }
                if (step == 11)
                {
                    var field=Controls<ComboBox>(content).First();
                    field.IsDropDownOpen=true;
                    Window.UpdateLayout();
                    var popup=(System.Windows.Controls.Primitives.Popup)field.Template.FindName("PART_Popup",field);
                    if(!popup.IsOpen || !popup.Child.IsVisible)throw new Exception("Threshold popup");
                    field.SelectedIndex=2;
                    field.IsDropDownOpen=false;
                    if(alerts.Limit[0]!=10)throw new Exception("Threshold selection");
                    field.SelectedIndex=0;
                    Console.WriteLine("OK live dropdown opens and saves a threshold");
                    localDrivers=new System.Collections.Generic.List<DriverRow>();
                    ActionButton(menu,L.T("Drivers")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ActionButton(actions,L.T("Check drivers")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    step++;
                    return;
                }
                if(step==12){
                    if(checkingDrivers)return;
                    var driver=ActionButton(content,L.T("Update"));
                    driver.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    driver.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    step++;return;
                }
                if(step==13){
                    if(applyingPackage)return;
                    if(driverClicks!=1 || packageResult!=InstallStatus.Cancelled || offers.Items.Count!=1)throw new Exception("Driver receipt");
                    Console.WriteLine("OK live one-click driver cancellation and double-click guard with fixture");
                    ActionButton(menu,L.T("Software")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ActionButton(actions,L.T("Check software")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    step++;return;
                }
                if(step==14){
                    if(checkingSoftware)return;
                    ActionButton(content,L.T("Update")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    step++;return;
                }
                if(step==15){
                    if(applyingPackage)return;
                    if(appClicks!=1 || software.Items.Count!=3 || packageResult!=InstallStatus.Done ||
                        Journal.Read().First().Kind!=8 || File.ReadAllText(Preferences.FileName("activity")).Contains("Slate"))
                        throw new Exception("Software receipt");
                    Console.WriteLine("OK live one-click software update retains other rows and logs no name with fixture");
                    timer.Stop();
                    Window.Close();
                    if(tray!=null) throw new Exception("Tray not released");
                    Console.WriteLine("OK tray disposed on exit");
                    return;
                }
                if (step >= 7)
                {
                    if (careJob != null) return;
                    if (care == null || page != 8 || care.TempCount < 0 || care.Drives.Length == 0) throw new Exception("Live check failed");
                    if (step == 7)
                    {
                        Console.WriteLine("OK live care report and read-only scan");
                        ActionButton(actions, L.T("Refresh")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        ActionButton(actions, L.T("Cancel")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        step++;
                        return;
                    }
                    if (step == 8)
                    {
                        if (priorCare != null || notification != L.T("Scan cancelled.")) throw new Exception("Cancellation lost previous report");
                        Console.WriteLine("OK care cancellation preserves last report");
                        ActionButton(actions, L.T("Refresh")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        step++;
                        return;
                    }
                    if (priorCare == null || priorCare == care || priorCare.Time > care.Time || !File.Exists(example))
                        throw new Exception("Missing earlier snapshot");
                    Console.WriteLine("OK care refresh keeps prior comparison");
                    ActionButton(menu,L.T("Diagnostics")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ActionButton(content,L.T("Recording")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    ActionButton(actions,L.T("Start recording")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    HideToTray();
                    if(tray==null || !tray.Visible || Window.IsVisible) throw new Exception("Tray unavailable");
                    step++;
                    return;
                }
                if (step >= 3)
                {
                    if (indexing != null) return;
                    if (page != 6 || space == null || entries.Count != 1 || currentFolder.Bytes != 5) throw new Exception("Live disk index failed");
                    if (step == 3)
                    {
                        Explore(entries[0]);
                        step++;
                        return;
                    }
                    if (step == 4)
                    {
                        if (currentFolder.FullPath != archive) throw new Exception("Folder navigation failed");
                        Browse(currentFolder, 2, null);
                        step++;
                        return;
                    }
                    if (step == 5)
                    {
                        if (entries[0].Label != ".txt") throw new Exception("Type grouping failed");
                        Explore(entries[0]);
                        step++;
                        return;
                    }
                    Explore(entries[0]);
                    if (selectedFile == null || selectedFile.FullPath != example || !File.Exists(example)) throw new Exception("File preview failed");
                    Console.WriteLine("OK live disk scan, folder, type drill-down and non-destructive preview");
                    ActionButton(menu,L.T("Maintenance")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    step++;
                    return;
                }
                if (scanning) return;
                if (scan == null || scan.Files.Any(file => file.Selected)) throw new Exception("Live scan failed");
                if (scan.Files.Count > 0)
                {
                    int kind = scan.Files[0].Kind;
                    groups[kind].IsChecked = true;
                    groups[kind].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (!remove.IsEnabled) throw new Exception("Selection failed");
                    groups[kind].IsChecked = false;
                    groups[kind].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (remove.IsEnabled) throw new Exception("Deselection failed");
                }
                Console.WriteLine("OK live window, timer, navigation, marking, scan and selection");
                ActionButton(menu,L.T("Disk map")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                LoadSpace(diskFixture);
                step++;
            };
            timer.Start();
            application.MainWindow = Window;
            application.ShutdownMode = ShutdownMode.OnMainWindowClose;
            try { application.Run(Window); }
            finally
            {
                File.Delete(example);
                Directory.Delete(archive);
                Directory.Delete(diskFixture);
            }
        }
    }

    internal static class Verification
    {
        private static void Check(bool value, string message)
        {
            if (!value) throw new Exception(message);
            Console.WriteLine("OK " + message);
        }

        private static void TestCleanup()
        {
            // Redirect both roots in this test process to a fresh fixture under the test output folder.
            string fixture = Path.Combine(Environment.CurrentDirectory, "fixture-" + Guid.NewGuid().ToString("N"));
            var roots = (string[])typeof(Cleanup).GetField("Roots", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            roots[0] = Directory.CreateDirectory(Path.Combine(fixture, "Temp")).FullName;
            roots[1] = Directory.CreateDirectory(Path.Combine(fixture, "CrashDumps")).FullName;
            Action<string, int> add = delegate(string name, int days)
            {
                string file = Path.Combine(roots[name.EndsWith(".dmp") ? 1 : 0], name);
                File.WriteAllText(file, "temporary test");
                File.SetCreationTimeUtc(file, DateTime.UtcNow.AddDays(-days));
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-days));
            };
            add("old.tmp", 10);
            add("busy.tmp", 12);
            add("edited.log", 20);
            add("young.log", 10);
            add("keep.txt", 20);
            add("young.tmp", 1);
            add("old.dmp", 40);
            var result = Cleanup.Find();
            Check(result.Files.Count == 4 && !result.Files.Any(f => f.Selected), "thresholds, allowlist and opt-in");
            var rules = new ProtectedFolders();
            var report = CareSnapshot.Collect(rules, CancellationToken.None);
            Check(report.TempCount == 4 && report.TempBytes == result.Files.Sum(f => f.Size), "care and cleanup agree on candidates");
            Check(rules.Update(roots[0],true) && CareSnapshot.Collect(rules, CancellationToken.None).TempCount == 1 &&
                Directory.GetFiles(roots[0]).Length == 6, "care excludes protected folders without modifying files");
            Check(rules.Update(roots[0],false), "fixture exclusion cleared");
            var old = result.Files.Single(f => f.Path.EndsWith("old.tmp"));
            Check(!Cleanup.DeleteSelected(old) && File.Exists(old.Path), "unselected file retained");
            old.Selected = true;
            Check(Cleanup.DeleteSelected(old) && !File.Exists(old.Path) && !Cleanup.DeleteSelected(old), "eligible fixture removed once");
            var edited = result.Files.Single(f => f.Path.EndsWith("edited.log"));
            edited.Selected = true;
            File.AppendAllText(edited.Path, "new");
            Check(!Cleanup.DeleteSelected(edited) && File.Exists(edited.Path), "modified file retained");
            var busy = result.Files.Single(f => f.Path.EndsWith("busy.tmp"));
            busy.Selected = true;
            using (var file = File.OpenRead(busy.Path))
                Check(!Cleanup.DeleteSelected(busy) && File.Exists(busy.Path), "in-use file retained");
            var outside = new CleanItem { Path = Path.Combine(fixture, "outside.tmp"), Selected = true, Kind = 0 };
            Check(!Cleanup.DeleteSelected(outside), "outside path rejected");
            foreach (var path in roots)
            {
                foreach (var name in Directory.GetFiles(path)) File.Delete(name);
                Directory.Delete(path);
            }
            Directory.Delete(fixture);
        }

        private static void TestHistory()
        {
            var log = new History();
            DateTime begin = DateTime.UtcNow.AddMinutes(-20);
            for (int i = 0; i < 500; i++)
            {
                var sample = new Sample { Time = begin.AddSeconds(i * 2) };
                sample.Values[0] = i < 3 ? 91 : 5;
                log.Add(sample);
                if (i == 1) Check(log.Incidents.Count == 0, "isolated peak filtered");
            }
            Check(log.Incidents.Count == 1 && log.Incidents[0].Peaks[0] == 91, "sustained load recorded once");
            Check(log.Incidents[0].Recommendation.Contains("Odak"), "CPU recommendation");
            Check(log.Samples.Count == 451, "15 minute history bound");
            for (int i = 0; i < 120; i++) log.Record(-1);
            Check(log.Incidents.Count == 100 && log.Incidents[0].Peaks[0] == 5, "100 events and 30 second peak");
            log.Add(new Sample { Time = DateTime.UtcNow });
            Check(log.Samples.Count == 1, "gap clears stale measurements");
            log.Latest.Values[1] = 96;
            log.Record(-1);
            Check(log.Incidents[0].ReviewMetric == 1 && log.Incidents[0].Recommendation.Contains("Bellek"), "manual memory diagnosis");
        }

        private static void TestFocus()
        {
            using (var me = Process.GetCurrentProcess())
            using (var session = new FocusSession())
            {
                // Replace only in this test assembly. The unique test program targets its own process.
                for (int i = 0; i < FocusSession.Supported.Length; i++) FocusSession.Supported[i] = "TestFixtureUnused";
                FocusSession.Supported[0] = me.ProcessName;
                if (Process.GetProcessesByName(me.ProcessName).Length != 1)
                {
                    throw new InvalidOperationException("Priority test requires an isolated process");
                }
                var initial = me.PriorityClass;
                me.PriorityClass = ProcessPriorityClass.Normal;
                session.Selected.Add(me.ProcessName);
                session.Start();
                me.Refresh();
                Check(session.Count == 1 && me.PriorityClass == ProcessPriorityClass.BelowNormal, "own test priority lowered");
                session.Restore();
                me.Refresh();
                Check(!session.Active && me.PriorityClass == ProcessPriorityClass.Normal, "own test priority restored");
                me.PriorityClass = initial;
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Length==2 && args[0]=="--verify-backup"){
                    Preferences.DirectoryName=Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,"backup-test-"+Guid.NewGuid().ToString("N"))).FullName;
                    MainWindow.VerifyLiveBackup(args[1]);
                    return 0;
                }
                if (args.Length==1 && args[0]=="--verify-software"){
                    var catalog=SoftwareCatalog.Scan();
                    Console.WriteLine("WinGet · "+catalog.Items.Count+" offers · "+catalog.Skipped+" skipped");
                    return 0;
                }
                if (args.Length==1 && args[0]=="--verify-drivers"){
                    var start=Stopwatch.StartNew();
                    var offers=DriverOffers.Search();
                    Console.WriteLine("Windows Update search status "+offers.Code+" · "+offers.Items.Count+" driver offers · "+offers.Items.Count(x=>x.Supported)+" supported · "+start.Elapsed.TotalSeconds+" s");
                    Console.WriteLine("Matched devices "+offers.Items.Count(x=>x.Device!=null)+" eligible for backup "+offers.Items.Count(x=>x.Eligible));
                    var candidate=offers.Items.FirstOrDefault(x=>x.Eligible);
                    if(offers.Complete && candidate!=null){
                        bool matched=false;
                        var second=DriverOffers.Visit(candidate.Ticket,(session,item,pkg)=>{
                            dynamic collection=Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl",true));
                            try{
                                collection.Add(item);
                                matched=(int)collection.Count==1 && candidate.Id==pkg.Id && candidate.Revision==pkg.Revision;
                            }finally{DriverOffers.Release((object)collection);}
                        });
                        if(!second.Complete || !matched)throw new Exception("No matching offer on second Windows Update check");
                        Console.WriteLine("Read-only recheck · one matching item in WUA collection");
                    }
                    return offers.Complete?0:1;
                }
                if (args.Length == 2 && args[0] == "--verify-setup") { MainWindow.VerifySetup(args[1]); return 0; }
                if (args.Length == 2 && args[0] == "--verify-public") { MainWindow.VerifyPublished(args[1]); return 0; }
                if (args.Length == 2 && args[0] == "--verify-feed") { MainWindow.VerifyFeed(args[1]); return 0; }
                Preferences.DirectoryName = Path.Combine(Environment.CurrentDirectory, "test-config");
                var app = new Application();
                if(args.Length==1 && args[0]=="--verify-tools"){
                    new MainWindow().VerifyRelease15();
                    return 0;
                }
                if (!File.Exists(Preferences.FileName("language"))) Check(L.Index == 0, "English default");
                if (!Preferences.Save("language", new[] { "xx" })) throw new Exception("Test language");
                L.Load();
                Check(L.Index == 0 && !L.Select(-1) && !L.Select(L.Codes.Length), "invalid language falls back to English");
                if (!L.Select(1)) throw new Exception("Language selection failed");
                var ui = new MainWindow();
                var samples = new Sample[6];
                using (var sampler = new Sampler())
                {
                    for (int i = 0; i < samples.Length; i++)
                    {
                        var watch = Stopwatch.StartNew();
                        var s = samples[i] = sampler.Read();
                        Console.WriteLine("Sample " + i + " CPU/RAM/GPU/Disk " + string.Join(" ", s.Values.Select(v => Format.Number(v))) +
                            " T " + s.Temperature + " drives " + s.Drives.Count + " apps " + s.Apps.Count + " " + watch.ElapsedMilliseconds + "ms");
                        if (i < samples.Length - 1) Thread.Sleep(1900);
                    }
                }
                Check(samples.Last().Values.Take(2).All(v => v >= 0 && v <= 100), "basic sensors");
                Check(samples.Last().Apps.Any(a => a.Timed), "grouped process usage");
                Check(samples.Last().Apps.Any(a => a.Memory > 0), "private working set");
                foreach (var group in samples.Last().Apps.Where(a => a.Count >= 4).Take(5))
                    Console.WriteLine(group.Name + " " + group.Count + " " + Format.Size(group.Memory));
                ui.VerifyScreens(samples);
                ui.VerifyLanguages();
                new MainWindow().VerifyDashboardActions();
                new MainWindow().VerifyPerformance();
                ui.VerifyCare();
                ui.VerifyUpdates();
                MaintenanceTests.Run(ui);
                DiskTests.Run(ui);
                TestHistory();
                new MainWindow().VerifyRelease15();
                new MainWindow().VerifyLiveWindow(app);
                TestCleanup();
                TestFocus();
                GC.KeepAlive(app);
                return 0;
            }
            catch (Exception e) { Console.WriteLine(e.ToString()); return 1; }
        }
    }
}
