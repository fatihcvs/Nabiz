using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private CareSnapshot care, priorCare;
        private CancellationTokenSource careJob;
        private bool careDetailed, includeNames;

        private void InvalidateCare()
        {
            if (careJob != null) careJob.Cancel();
            priorCare = care;
            care = null;
            includeNames = false;
        }

        private async void StartCare()
        {
            if (careJob != null || working || closing) return;
            var job = careJob = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token);
            notification = null;
            includeNames = false;
            Render(true);
            try
            {
                var snapshot = await Task.Run(() => CareSnapshot.Collect(protection, job.Token), job.Token);
                job.Token.ThrowIfCancellationRequested();
                snapshot.Complete(history.Samples, DateTime.UtcNow);
                if (care != null) priorCare = care;
                care = snapshot;
            }
            catch (OperationCanceledException) { if (page == 8) notification = L.T("Scan cancelled."); }
            catch (Exception) { if (page == 8) notification = L.T("Scan failed. Check access and try again."); }
            finally
            {
                careJob = null;
                job.Dispose();
                if (!closing && page == 8) Render(true);
            }
        }

        private void CarePage()
        {
            if (careJob != null)
            {
                actions.Children.Add(Ui.Button(L.T("Cancel"), delegate { if (careJob != null) careJob.Cancel(); }));
                content.Children.Add(Ui.Box(Ui.Stack(Ui.Text(L.T("Checking the system"), 20, Ui.White, true),
                    Ui.Space(Ui.Paragraph(L.T("Scanning does not change files.")),0,7),
                    Ui.Space(new ProgressBar { IsIndeterminate = true, Height = 5, Foreground = Ui.Brush(Ui.Mint) },0,20))));
                return;
            }
            if (care == null)
            {
                actions.Children.Add(Ui.Button(L.T("Start scan"), StartCare, "\uE721", true));
                return;
            }
            var data = care;
            actions.Children.Add(Ui.Button(L.T("Save report"), delegate
            {
                string report = data.Export(rareApps, priorCare, includeNames);
                SaveText(report,"Nabiz-1.5-",L.T("Save report"),L.T("Report saved."));
            }, "\uE74E"));
            actions.Children.Add(Ui.Space(Ui.Button(L.T("Refresh"), StartCare, "\uE72C", true), 10));
            bool warning = data.Concern >= 0 || data.LowSpace;
            string tone = warning ? Ui.Amber : data.Missing > 0 ? Ui.Colors[2] : Ui.Mint;
            var mark = Ui.Box(Ui.Icon(warning ? "\uE7BA" : data.Missing > 0 ? "\uE946" : "\uE73E", 25, tone),
                "#18" + tone.Substring(1), 0, 26, "#55" + tone.Substring(1));
            mark.Width = mark.Height = 52;
            mark.Child.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            var headline = Ui.Text(data.Headline, 21, Ui.White, true);
            headline.TextWrapping = TextWrapping.Wrap;
            var intro = Ui.Stack(headline, Ui.Space(Ui.Paragraph(data.Stamp + "   ·   " + L.T("Read-only check. No changes made."), 13),0,5));
            var detailSwitch = Switch(new[] { L.T("Summary"), L.T("Details") }, careDetailed ? 1 : 0, delegate(int choice)
            {
                careDetailed = choice == 1;
                Render(true);
            });
            detailSwitch.VerticalAlignment = VerticalAlignment.Center;
            var head = Ui.Columns(68,-1,0);
            Ui.Place(head,mark,0);
            Ui.Place(head,Ui.Space(intro,0,0,9),1);
            Ui.Place(head,detailSwitch,2);
            var banner = Ui.Box(head, "#18343C", 20, 16, "#2E4857");
            banner.Background = new LinearGradientBrush(Ui.Brush("#153139").Color, Ui.Brush("#1A2A44").Color, 15);
            content.Children.Add(Ui.Space(banner,0,0,0,14));

            var titles = CareSnapshot.Titles();
            var values = data.Overview(rareApps);
            var guidance = data.Guidance();
            string[] glyphs = { "\uEDA2", "\uE9D9", "\uEA99", "\uE7E8", "\uE71D" };
            string[] colors = { data.LowSpace ? Ui.Amber : Ui.Colors[2], data.Concern >= 0 ? Ui.Amber : Ui.Mint,
                Ui.Colors[1], "#6CC5F1", "#F1A9CA" };
            string[] links = { L.T("Open map"), L.T("View chart"), L.T("Cleanup"), L.T("Startup"), L.T("Review apps") };
            var rows = Ui.Stack();
            for (int i = 0; i < titles.Length; i++)
            {
                int id = i;
                var color = colors[id];
                var icon = Ui.Box(Ui.Icon(glyphs[id], 19, color), "#1C" + color.Substring(1), 10, 11, Ui.Clear);
                icon.HorizontalAlignment = HorizontalAlignment.Left;
                icon.VerticalAlignment = VerticalAlignment.Top;
                var label = Ui.Text(titles[id], 16, Ui.White, true);
                var stat = Ui.Text(values[id],14,color,true);
                stat.TextWrapping = TextWrapping.Wrap;
                var info = Ui.Stack(Ui.Space(label,0,0,0,3), stat);
                if (careDetailed)
                {
                    info.Children.Add(Ui.Space(Ui.Paragraph(guidance[id],13),0,6));
                    foreach (string line in data.Details(id, rareApps, priorCare, true))
                        info.Children.Add(Ui.Space(Ui.Paragraph(line,13,Ui.White),0,4));
                }
                else if (id == 0 && data.Drives.Length > 0)
                {
                    var d = data.Drives[0];
                    var level = Ui.Bar(100 - d.PercentFree,color);
                    level.Height = 5;
                    info.Children.Add(Ui.Space(level,0,10));
                }
                if (id == 2 && data.Partial && !careDetailed)
                    info.Children.Add(Ui.Paragraph(guidance[id],13,Ui.Amber));
                var row = Ui.Columns(54,-1,0);
                Ui.Place(row,icon,0);
                Ui.Place(row,Ui.Space(info,0,0,18),1);
                var button = Ui.Button(links[id], delegate { OpenCareItem(id); }, "\uE8A7");
                button.MinWidth = 142;
                button.VerticalAlignment = VerticalAlignment.Top;
                Ui.Place(row,button,2);
                if (i > 0) rows.Children.Add(Ui.Rule());
                rows.Children.Add(Ui.Space(row,0,6,0,6));
            }
            content.Children.Add(Ui.Box(rows,"#151D2B",20,16,"#283445"));
            var consent = new CheckBox { IsChecked = includeNames, Content = Ui.Text(L.T("Include app names and installed versions in the report"),13,Ui.Muted) };
            consent.Click += delegate { includeNames = consent.IsChecked == true; };
            content.Children.Add(Ui.Space(consent,3,16,0,6));
            content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Refresh to compare free space with the previous check in this session."),13,Ui.Dim),3,0));
        }

        private void OpenCareItem(int id)
        {
            if (care == null || working) return;
            switch (id)
            {
                case 0: Navigate(6); break;
                case 1:
                    metric = Math.Max(0, care.Concern);
                    technical = true;
                    duration = 0;
                    sort = metric == 1 ? 1 : metric == 3 ? 2 : 0;
                    search = "";
                    Navigate(0);
                    break;
                case 2:
                    if (scanning || working) { Navigate(1); return; }
                    if (scan != null && scan.Files.Any(f => f.Selected))
                    {
                        Navigate(1);
                        return;
                    }
                    SetCleanTab(0);
                    Navigate(1);
                    if (protection.Available) BeginScan();
                    break;
                case 3: case 4:
                    drivers=remnants=false; installedView = id == 4;
                    installedSearch = "";
                    Navigate(3);
                    break;
            }
        }
    }
}
