using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private static void AssertCare(bool condition, string title)
        {
            if (!condition) throw new Exception(title);
            Console.WriteLine("OK " + title);
        }

        private static IEnumerable<T> Controls<T>(DependencyObject item) where T:DependencyObject
        {
            if (item is T) yield return (T)item;
            foreach (var child in LogicalTreeHelper.GetChildren(item).OfType<DependencyObject>())
                foreach (var result in Controls<T>(child)) yield return result;
        }

        public void VerifyCare()
        {
            DateTime now = DateTime.UtcNow;
            Func<int,double,Sample> point = (t,v) => new Sample { Time = now.AddSeconds(t), Values = new double[]{v,53,14,8} };
            Func<Sample[],CareSnapshot> read = points =>
            {
                var snapshot = new CareSnapshot();
                snapshot.Complete(points,now);
                return snapshot;
            };
            var normal = read(new[]{point(-6,13),point(-4,99),point(-2,90),point(0,21)});
            AssertCare(normal.Concern < 0 && normal.Metrics[0].Ready && normal.Metrics[0].Peak == 99 &&
                normal.Metrics[0].LongestRun == 2, "care ignores brief spikes");
            var high = read(new[]{ point(-6,0),point(-4,85),point(-2,86),point(0,90) });
            AssertCare(high.Concern == 0 && high.Metrics[0].LongestRun == 3, "care sustained CPU load including threshold");
            var missing = read(new[]{point(-5,100),point(-4,-1),point(-2,100),point(0,100)});
            AssertCare(missing.Concern < 0 && !missing.Metrics[0].Ready && missing.Metrics[0].Valid == 3, "missing reading breaks load streak");
            var gap = read(new[]{point(-12,88),point(-10,93),point(0,90)});
            AssertCare(gap.Concern < 0 && !gap.Metrics[0].Ready, "measurement gap breaks care streak");
            AssertCare(read(new[]{point(-19,100),point(-16,100),point(-9,100)}).Metrics[0].Valid == 0, "care rejects stale samples");
            AssertCare(read(new[]{point(-65,100),point(-63,100),point(-61,100),point(0,15)}).Metrics[0].Valid == 1, "care one-minute boundary");
            AssertCare(new CareSnapshot().Missing == 5 && new CareSnapshot().Overview(rareApps).All(x => x.Length > 0), "unavailable sources are explicit");
            bool cancelled = false;
            try { Cleanup.Find(protection,null,new CancellationToken(true)); } catch (OperationCanceledException) { cancelled = true; }
            AssertCare(cancelled, "temporary file enumeration cancellation");
            const long GB = 1L << 30;
            var d = new DiskInfo { Name = "C:", Free = 50*GB, Total = 500*GB };
            normal.Drives = new[]{d, new DiskInfo{Name="D:", Free=256*GB,Total=960*GB}};
            AssertCare(!normal.LowSpace, "ten percent free is not low");
            d.Free = 34*GB;
            AssertCare(normal.LowSpace, "drive below ten percent flagged");
            priorCare = new CareSnapshot { Drives = new[] { new DiskInfo { Name = "C:", Total = 500*GB, Free = 32*GB } } };
            AssertCare(CareSnapshot.FreeChange(d,priorCare).EndsWith("+2 GB") &&
                CareSnapshot.FreeChange(normal.Drives[1],priorCare) == "", "free-space comparison matches drives");
            AssertCare(CareSnapshot.FreeChange(new DiskInfo{Name="C:",Total=250*GB},priorCare) == "", "changed drive capacity suppresses delta");
            normal.TempCount = 142;
            normal.TempBytes = 458 << 20;
            normal.Startup = new[]{
                new StartupItem {Name="Orbit",Enabled=true}, new StartupItem{Name="Studio",Enabled=true},
                new StartupItem {Name="Audio",Enabled=true},new StartupItem{Name="Sync",Enabled=false},
                new StartupItem {Name="Share",Enabled=null}
            };
            normal.Programs = new[]{
                new InstalledApp {Name="Canvas Lab",Version="3.7",Bytes=4*GB},
                new InstalledApp {Name="Studio",Version="6.1",Bytes=2*GB},
                new InstalledApp {Name="Piano",Version="5.0",Bytes=GB},
                new InstalledApp {Name="Reader",Version="1.2",Bytes=-1}
            };
            AssertCare(normal.Overview(rareApps)[3] == L.F("{0} enabled  ·  {1} disabled  ·  {2} unknown",3,1,1) &&
                normal.Overview(rareApps)[4] == L.F("{0} listed  ·  {1} at least 1 GB",4,3), "startup states and inclusive size threshold");
            care = normal;
            Navigate(0);
            ActionButton(actions,L.T("Maintenance")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertCare(page == 8 && !includeNames && careJob == null, "overview opens maintenance privately");
            var reports = new HashSet<string>();
            foreach (int index in new[] { 0,2,3,4,1 })
            {
                ChangeLanguage(index);
                var compact = care.Export(rareApps,priorCare,false);
                var detailed = care.Export(rareApps,priorCare,true);
                reports.Add(compact);
                if (compact.Contains("Orbit") || compact.Contains("Canvas Lab") || compact.Contains("v3.7") ||
                    !detailed.Contains("Orbit") || !detailed.Contains("Canvas Lab") || !detailed.Contains("v3.7"))
                    throw new Exception("Name opt-in failed");
                Picture("care-" + L.Codes[index],1240,842);
                Picture("care-small-" + L.Codes[index],974,664);
                if (heading.DesiredSize.Width + actions.DesiredSize.Width > ((Grid)Window.FindName("Header")).ActualWidth ||
                    menu.DesiredSize.Height > menu.ActualHeight || heading.Text != L.T("Maintenance"))
                    throw new Exception("Care layout " + L.Codes[index]);
                ActionButton(content,L.T("Details")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if (!careDetailed || !Controls<TextBlock>(content).Any(t => t.Text.Contains("Canvas Lab"))) throw new Exception("No details");
                Picture("care-details-" + L.Codes[index],1100,1440);
                ActionButton(content,L.T("Summary")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            AssertCare(reports.Count == 5, "care reports and app name opt-in in five languages");
            var consent = Controls<CheckBox>(content).Single();
            consent.IsChecked = true;
            consent.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AssertCare(includeNames, "report consent checkbox");
            OpenCareItem(0);
            AssertCare(page == 6 && indexing == null, "maintenance opens map without full scan");
            care = high;
            OpenCareItem(1);
            AssertCare(page == 0 && technical && metric == 0 && duration == 0, "maintenance points to affected chart");
            care = normal;
            OpenCareItem(3);
            AssertCare(page == 3 && !installedView, "maintenance routes to startup");
            OpenCareItem(4);
            AssertCare(page == 3 && installedView, "maintenance routes to installed apps");
            content.Children.Clear();
            ShowPrograms(normal.Programs.ToList());
            var first = Controls<CheckBox>(content).First();
            first.IsChecked = true;
            first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var searchBox = Controls<TextBox>(content).Single();
            searchBox.Text = "Piano";
            searchBox.Text = "";
            AssertCare(Controls<CheckBox>(content).First().IsChecked == true && normal.Marked(rareApps).Length == 1 &&
                normal.Overview(rareApps)[4].Contains("4 GB"), "manual review survives app filtering");
            rareApps.Add(normal.Programs.Last().Key);
            AssertCare(normal.Marked(rareApps).Length == 2 && normal.Overview(rareApps)[4].Contains("4 GB"), "unknown sizes excluded from known total");
            rareApps.Clear();
            care.Partial = true;
            AssertCare(care.Missing == 1 && care.Export(rareApps,null,false).Contains(L.T("Partial results. Some items could not be checked.")),
                "partial scans labelled");
            InvalidateCare();
            AssertCare(care == null && !includeNames && priorCare == normal, "care invalidation clears consent");
            priorCare = null;
            technical = installedView = false;
            Navigate(0);
        }
    }
}
