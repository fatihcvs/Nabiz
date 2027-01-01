using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private int metric, duration, sort;
        private string search = "";
        private static readonly int[] Periods = { 1, 5, 15 };
        private static readonly string[] Symbols = { "\uE950", "\uEEA0", "\uE7F4", "\uEDA2" };

        private void Dashboard()
        {
            actions.Children.Add(Ui.Space(Ui.Button(L.T("Why is it slow?"), OpenDiagnosis, "\uE9D9", false, true),0,0,16));
            actions.Children.Add(Switch(new[] { L.T("Simple"), L.T("Advanced") }, technical ? 1 : 0, delegate(int index)
            {
                technical = index == 1;
                Render(true);
            }));
            if (!technical) Summary();
            Metrics();
            if (technical)
            {
                Trend();
                content.Children.Add(Applications(true));
            }
            else
            {
                var bottom = Ui.Columns(-1.23, 16, -1);
                Ui.Place(bottom, Applications(false), 0);
                Ui.Place(bottom, Storage(), 2);
                content.Children.Add(bottom);
                var shortcuts=Ui.Columns(-1,12,-1,12,-1);
                Ui.Place(shortcuts,Shortcut(L.T("Smart cleanup"),"\uEA99",Ui.Mint,delegate{
                    if(scanning){Navigate(1);return;} SetCleanTab(3);Navigate(1);
                }),0);
                Ui.Place(shortcuts,Shortcut(L.T("Maintenance history"),"\uE81C",Ui.Colors[2],delegate{eventTab=1;Navigate(4);}),2);
                Ui.Place(shortcuts,Shortcut(L.T("Alerts"),"\uEA8F",Ui.Amber,delegate{eventTab=2;Navigate(4);}),4);
                content.Children.Add(Ui.Space(shortcuts,0,14));
            }
        }

        private static Button Shortcut(string title,string symbol,string color,Action click)
        {
            var b=Ui.Button(title,click);
            b.Background=Ui.Brush(Ui.CardColor);
            b.BorderBrush=Ui.Brush(Ui.Line);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var row=Ui.Columns(29,-1,18);
            Ui.Place(row,Ui.Icon(symbol,16,color),0);
            Ui.Place(row,Ui.Text(title,14,Ui.White,true),1);
            Ui.Place(row,Ui.Icon("\uE76C",12,Ui.Dim),2);
            b.Padding=new Thickness(14,11,8,11);b.ToolTip=title;b.Content=row;
            return b;
        }

        private void Summary()
        {
            var title = Ui.Text(L.T("Checking the system"), 25, Ui.White, true);
            title.TextWrapping = TextWrapping.Wrap;
            var detail = Ui.Paragraph(L.T("Gathering live readings."));
            var status = Ui.Text(L.T("Waiting for data"), 13, Ui.Mint, true);
            var symbol = Ui.Icon("\uE9D9", 17, Ui.Mint);
            var button = Ui.Button(L.T("Scan for files"), delegate { SetCleanTab(0); Navigate(1); BeginScan(); }, "\uE721", true);
            button.HorizontalAlignment = HorizontalAlignment.Left;
            var open = Ui.Button(L.T("View chart"), delegate { technical = true; Render(true); }, "\uE9D9", true);
            open.HorizontalAlignment = HorizontalAlignment.Left;
            open.Visibility = Visibility.Collapsed;
            var storage = Ui.Button(L.T("View disk map"), delegate { Navigate(6); }, "\uEDA2", true);
            storage.HorizontalAlignment = HorizontalAlignment.Left;
            storage.Visibility = Visibility.Collapsed;
            var info = Ui.Stack(Ui.Inline(symbol, Ui.Space(status, 8)), Ui.Space(title, 0, 8),
                Ui.Space(detail, 0, 5), Ui.Space(button, 0, 18), Ui.Space(open, 0, 18), Ui.Space(storage, 0, 18));
            var grid = Ui.Columns(-1.25, -1);
            var ribbon = new Ribbon { IsHitTestVisible = false, Opacity = .54, Margin = new Thickness(-85, 0, 0, 0) };
            Ui.Place(grid, ribbon, 1);
            var gauge = new Gauge { Height = 172, Width = 172, HorizontalAlignment = HorizontalAlignment.Center };
            Ui.Place(grid, gauge, 1);
            Ui.Place(grid, Ui.Space(info, 26, 21, 0, 23), 0);
            var box = Ui.Box(grid, "#172331", 0, 17, "#29414A");
            box.Background = new LinearGradientBrush(Ui.Brush("#162E39").Color, Ui.Brush("#172742").Color, 8);
            content.Children.Add(Ui.Space(box, 0, 0, 0, 16));
            refresh += delegate
            {
                var sample = history.Latest;
                if (sample == null) return;
                var disk = sample.Drives.Where(d => d.PercentFree < 10).OrderBy(d => d.PercentFree).FirstOrDefault();
                int high = Array.FindIndex(new[] { 0, 1, 2, 3 }, i => sample.Values[i] >= History.Limits[i]);
                if (disk != null && high < 0)
                    gauge.Set(disk.PercentFree, disk.Name + "  ·  " + L.T("free"), Ui.Amber);
                else
                {
                    int resource = high < 0 ? 0 : high;
                    gauge.Set(sample.Values[resource], History.Names[resource], Ui.Colors[resource]);
                }
                bool ready = sample.Values[0] >= 0 && sample.Values[1] >= 0;
                bool warning = high >= 0 || disk != null;
                status.Text = high >= 0 ? L.T("High load") : disk != null ? L.T("Low disk space") : !ready ? L.T("Starting monitor") : L.T("Normal load");
                symbol.Text = warning ? "\uE7BA" : ready ? "\uE930" : "\uE9D9";
                symbol.Foreground = status.Foreground = Ui.Brush(warning ? Ui.Amber : Ui.Mint);
                open.Visibility = high >= 0 ? Visibility.Visible : Visibility.Collapsed;
                button.Visibility = warning ? Visibility.Collapsed : Visibility.Visible;
                storage.Visibility = high < 0 && disk != null ? Visibility.Visible : Visibility.Collapsed;
                if (high >= 0)
                {
                    metric = high;
                    title.Text = History.Names[high] + (" " + L.T("usage is high"));
                    detail.Text = (L.T("Last reading") + " ") + Format.Percent(sample.Values[high]) + L.T(". Check how long the load lasted.");
                }
                else if (disk != null)
                {
                    title.Text = disk.Name + (" " + L.T("is low on space"));
                    detail.Text = Format.Size(disk.Free) + " " + L.T("free.") + " " + L.T("See what takes up space.");
                }
                else
                {
                    title.Text = ready ? L.T("System load is balanced") : L.T("Checking the system");
                    detail.Text = L.T("Check the space used by temporary files.");
                }
            };
        }

        private void Metrics()
        {
            var row = Ui.Columns(-1, 14, -1, 14, -1, 14, -1);
            for (int i = 0; i < 4; i++)
            {
                int current = i;
                var value = Ui.Text("—", 28, Ui.White, true);
                var info = Ui.Text(L.T("Waiting for data"), 12, Ui.Muted);
                var graph = new Chart { History = history, Metric = i, Height = 43 };
                var tile = Ui.Box(Ui.Icon(Symbols[i], 17, Ui.Colors[i]), "#20" + Ui.Colors[i].Substring(1), 7, 10, Ui.Clear);
                var label = Ui.Inline(Ui.Space(tile, 0, 0, 9), Ui.Text(History.Names[i], 14, Ui.White, true));
                var stack = Ui.Stack(label, Ui.Space(value, 0, 5), Ui.Space(info, 0, 1));
                if (!technical) stack.Children.Add(Ui.Space(graph, 0, 8));
                var button = Ui.Button(History.Names[i], delegate { metric = current; technical = true; Render(true); });
                button.Content = stack;
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                button.Padding = new Thickness(17, 15, 17, technical ? 16 : 10);
                button.Background = new LinearGradientBrush(Ui.Brush("#172132").Color, Ui.Brush("#141B29").Color, 70);
                button.BorderBrush = Ui.Brush(technical && current == metric ? Ui.Colors[i] : Ui.Line);
                button.ToolTip = History.Names[i] + (" " + L.T("chart"));
                Ui.Place(row, button, i * 2);
                refresh += delegate
                {
                    var s = history.Latest;
                    if (s == null) return;
                    value.Text = Format.Percent(s.Values[current]);
                    if (current == 0) info.Text = Environment.ProcessorCount + (" " + L.T("logical CPUs"));
                    if (current == 1) info.Text = Format.Size(s.UsedMemory) + " / " + Format.Size(s.TotalMemory);
                    if (current == 2) info.Text = s.Temperature >= 0 ? s.Temperature + " °C" : s.Values[2] < 0 ? L.T("Waiting for readings") : L.T("Busiest GPU engine");
                    if (current == 3) info.Text = s.Read < 0 || s.Write < 0 ? L.T("Waiting for data") : Format.Rate(s.Read + s.Write) + (" " + L.T("total"));
                    if (current == 2) info.ToolTip = s.GpuName;
                    if (current == 0) info.ToolTip = s.CpuName;
                    if (current == 3) info.ToolTip = L.T("Activity is for the busiest disk. Speed includes all disks.");
                    graph.InvalidateVisual();
                };
            }
            content.Children.Add(Ui.Space(row, 0, 0, 0, 16));
        }

        private void Trend()
        {
            var chart = new Chart { Metric = metric, Minutes = Periods[duration], Height = 161, History = history, Detailed = true };
            var range = Switch(new[] { L.T("1 min"), L.T("5 min"), L.T("15 min") }, duration, delegate(int index) { duration = index; Render(false); });
            var title = Ui.Text(History.Names[metric] + (" " + L.T("usage")), 17, Ui.White, true);
            var summary = Ui.Text("", 13, Ui.Muted);
            var hardware = Ui.Text("", 13, Ui.Muted);
            var bandwidth = Ui.Text("", 13, Ui.Muted);
            var block = Ui.Stack(Ui.Pair(Ui.Stack(title, Ui.Space(hardware, 0, 4)), range),
                Ui.Space(chart, 0, 12), Ui.Space(Ui.Pair(summary, bandwidth), 0, 13));
            content.Children.Add(Ui.Space(Ui.Box(block), 0, 0, 0, 16));
            refresh += delegate
            {
                var s = history.Latest;
                if (s == null) return;
                chart.InvalidateVisual();
                var rangeSamples = history.Samples.Where(p => p.Time >= s.Time.AddMinutes(-chart.Minutes) && p.Values[metric] >= 0).ToArray();
                summary.Text = rangeSamples.Length > 0 ? (L.T("Average") + "  ") + Format.Percent(rangeSamples.Average(p => p.Values[metric])) +
                    ("      " + L.T("Peak") + "  ") + Format.Percent(rangeSamples.Max(p => p.Values[metric])) : L.T("Waiting for readings");
                if (metric == 0) hardware.Text = s.CpuName;
                if (metric == 1) hardware.Text = Format.Size(s.TotalMemory - s.UsedMemory) + (" " + L.T("available memory"));
                if (metric == 2) hardware.Text = s.GpuName ?? L.T("Windows GPU engines");
                if (metric == 3) hardware.Text = (L.T("Busiest disk") + "  ") + s.DiskName + ("     " + L.T("Total read") + "  ") + Format.Rate(s.Read) + ("     " + L.T("Write") + "  ") + Format.Rate(s.Write);
                hardware.ToolTip = hardware.Text;
                bandwidth.Text = (L.T("Network    ↓") + " ") + Format.Rate(s.Download) + "     ↑ " + Format.Rate(s.Upload);
            };
        }

        private Border Storage()
        {
            var list = Ui.Stack();
            var more = Ui.Button(L.T("Open map"), delegate { Navigate(6); }, "", false, true);
            var body = Ui.Stack(Ui.Pair(Ui.Text(L.T("Storage"), 17, Ui.White, true), more), Ui.Space(list, 0, 13));
            List<DiskInfo> shown = null;
            refresh += delegate
            {
                var s = history.Latest;
                if (s == null || shown == s.Drives) return;
                shown = s.Drives;
                list.Children.Clear();
                foreach (var drive in s.Drives)
                {
                    string tint = drive.PercentFree < 10 ? Ui.Amber : "#72A8FF";
                    var text = Ui.Inline(Ui.Space(Ui.Icon("\uEDA2", 16, Ui.Muted), 0, 0, 9), Ui.Text(drive.Name, 15, Ui.White, true));
                    string amount = Format.Size(drive.Free) + (" " + L.T("free"));
                    var row = Ui.Pair(text, Ui.Text(amount, 13, tint, true));
                    var detail = Ui.Text(Format.Size(drive.Total - drive.Free) + " / " + Format.Size(drive.Total) + (" " + L.T("used")), 12, Ui.Dim);
                    list.Children.Add(Ui.Space(Ui.Stack(row, Ui.Space(Ui.Bar(100 - drive.PercentFree, tint), 0, 10, 0, 7), detail), 0, 0, 0, 18));
                }
                if (s.Drives.Count == 0) list.Children.Add(Ui.Text(L.T("Drive information unavailable."), 13, Ui.Muted));
            };
            return Ui.Box(body);
        }

        private Border Applications(bool full)
        {
            var list = Ui.Stack();
            var header = Ui.Text(full ? L.T("Running apps") : L.T("Top CPU usage"), 17, Ui.White, true);
            var panel = Ui.Stack();
            if (full)
            {
                var input = new TextBox { Text = search, Width = 176, Padding = new Thickness(9, 6, 9, 6),
                    Background = Ui.Brush("#10151D"), Foreground = Ui.Brush(Ui.White), CaretBrush = Ui.Brush(Ui.Mint),
                    BorderBrush = Ui.Brush(Ui.Line), ToolTip = L.T("Search by process name") };
                input.TextChanged += delegate { search = input.Text; UpdateApps(list, full); };
                panel.Children.Add(Ui.Pair(header, Ui.Inline(Ui.Space(Ui.Text(L.T("Search"), 13, Ui.Muted), 0, 0, 9), input)));
                var columns = Ui.Columns(-1, 106, 130, 140);
                Ui.Place(columns, Ui.Text(L.T("Process group"), 13, Ui.Muted), 0);
                var labels = new[] { L.T("CPU"), L.T("Memory"), L.T("I/O rate") };
                for (int i = 0; i < 3; i++)
                {
                    int key = i;
                    var button = Ui.Button(labels[i] + (sort == i ? "  ↓" : ""), delegate { sort = key; Render(false); }, "", false, true);
                    button.HorizontalAlignment = HorizontalAlignment.Right;
                    if (i == 2) button.ToolTip = L.T("File, network and device transfers");
                    Ui.Place(columns, button, i + 1);
                }
                panel.Children.Add(Ui.Space(columns, 0, 11, 0, 5));
            }
            else
            {
                panel.Children.Add(Ui.Pair(header, Ui.Button(L.T("View all  →"), delegate { technical = true; Render(true); }, "", false, true)));
            }
            panel.Children.Add(Ui.Space(list, 0, full ? 0 : 10));
            if (full) panel.Children.Add(Ui.Space(Ui.Paragraph(L.T("Processes are grouped by name. Memory shows private working sets. I/O includes network traffic."), 12), 0, 13));
            refresh += delegate { UpdateApps(list, full); };
            return Ui.Box(panel);
        }

        private void UpdateApps(StackPanel panel, bool full)
        {
            var s = history.Latest;
            if (s == null) return;
            var source = s.Apps.AsEnumerable();
            if (full && search.Length > 0) source = source.Where(a => a.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0);
            if (full && sort == 1) source = source.OrderByDescending(a => a.Memory);
            if (full && sort == 2) source = source.OrderByDescending(a => a.IO);
            if (!full) source = source.Take(4);
            var rows = source.ToList();
            int rowIndex = 0;
            foreach (var app in rows)
            {
                Grid row;
                if (rowIndex < panel.Children.Count && panel.Children[rowIndex] is Grid) row = (Grid)panel.Children[rowIndex];
                else
                {
                    if (rowIndex < panel.Children.Count) panel.Children.RemoveAt(rowIndex);
                    row = full ? Ui.Columns(38, -1, 106, 130, 140) : Ui.Columns(38, -1, 72, 94);
                    row.Height = full ? 39 : 42;
                    var initial = Ui.Text("", 13, Ui.White, true);
                    initial.HorizontalAlignment = HorizontalAlignment.Center;
                    var tile = Ui.Box(initial, Ui.CardColor, 0, 8, Ui.Clear);
                    tile.Height = tile.Width = 28;
                    tile.HorizontalAlignment = HorizontalAlignment.Left;
                    Ui.Place(row, tile, 0);
                    Ui.Place(row, Ui.Text("", 14, Ui.White, true), 1);
                    for (int column = 2; column < (full ? 5 : 4); column++)
                    {
                        var value = Ui.Text("", 13, column == 2 ? Ui.Mint : Ui.Muted, column == 2);
                        value.HorizontalAlignment = HorizontalAlignment.Right;
                        Ui.Place(row, value, column);
                    }
                    panel.Children.Add(row);
                }
                var icon = (Border)row.Children[0];
                var letter = (TextBlock)icon.Child;
                string tint = Ui.Colors[(app.Name.GetHashCode() & int.MaxValue) % 4];
                icon.Background = Ui.Brush("#21" + tint.Substring(1));
                letter.Foreground = Ui.Brush(tint);
                letter.Text = app.Name.Length == 0 ? "?" : app.Name.Substring(0,1).ToUpperInvariant();
                ((TextBlock)row.Children[1]).Text = app.Name + (app.Count > 1 ? "  (" + app.Count + ")" : "");
                row.ToolTip = app.Name + "  •  " + app.Count + (" " + L.T("processes"));
                ((TextBlock)row.Children[2]).Text = app.Timed ? Format.Percent(app.Cpu, "0.0") : "—";
                ((TextBlock)row.Children[3]).Text = Format.Size(app.Memory);
                if (full) ((TextBlock)row.Children[4]).Text = app.MeasuredIO ? Format.Rate(app.IO) : "—";
                rowIndex++;
            }
            if (panel.Children.Count > rowIndex) panel.Children.RemoveRange(rowIndex, panel.Children.Count - rowIndex);
            if (rowIndex == 0) panel.Children.Add(Ui.Space(Ui.Text(L.T("No matching process."), 14, Ui.Muted), 0, 15));
        }
    }
}
