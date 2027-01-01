using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private void FocusPage()
        {
            bool active = focus.Active;
            var label = active ? L.T("Stop focus") : L.T("Start focus");
            var apply = Ui.Button(label, ChangeFocus, "\uE7E8", true);
            actions.Children.Add(apply);
            var details = Ui.Stack(Ui.Text(active ? L.T("Focus is on") : L.T("Manage background load"), 20, Ui.White, true),
                Ui.Space(Ui.Paragraph(active ? focus.Count + (" " + L.T("processes at lower priority. Normal priority returns when you stop Focus or exit Nabız normally.")) :
                L.T("Choose apps to run in the background. Nabız temporarily lowers their normal CPU priority by one level.")), 0, 7));
            var supported = Ui.Stack();
            var again = Ui.Button(L.T("Refresh"), delegate { Render(false); }, "\uE72C", false, true);
            details.Children.Add(Ui.Rule());
            details.Children.Add(Ui.Pair(Ui.Text(L.T("Supported running apps"), 15, Ui.White, true), again));
            details.Children.Add(supported);
            details.Children.Add(Ui.Rule());
            details.Children.Add(Ui.Paragraph(L.T("Only running processes with normal priority are affected. They may respond more slowly, including voice and streaming apps."), 13));
            content.Children.Add(Ui.Box(details));
            var pageLink = Ui.Button(L.T("Gaming settings"), delegate { Launch("ms-settings:gaming-gamemode"); }, "\uE8A7");
            content.Children.Add(Ui.Space(Ui.Box(Ui.Pair(Ui.Stack(Ui.Text(L.T("Windows Game Mode"), 16, Ui.White, true),
                Ui.Space(Ui.Paragraph(L.T("Review Windows gaming settings."), 13), 0, 5)), pageLink)), 0, 16));
            Action populate = delegate
            {
                supported.Children.Clear();
                var items = history.Latest == null ? new List<AppUsage>() : history.Latest.Apps.Where(
                    a => FocusSession.Supported.Contains(a.Name, StringComparer.OrdinalIgnoreCase)).OrderBy(a => a.Name).ToList();
                if (!active) focus.Selected.RemoveWhere(name => !items.Any(app => string.Equals(name, app.Name, StringComparison.OrdinalIgnoreCase)));
                apply.IsEnabled = active || focus.Selected.Count > 0;
                foreach (var app in items)
                {
                    string name = app.Name == "steamwebhelper" ? "Steam WebHelper" : app.Name;
                    var check = new CheckBox { IsChecked = focus.Selected.Contains(app.Name), IsEnabled = !active,
                        Content = Ui.Text(name + "   (" + app.Count + (" " + L.T("processes)")), 15, Ui.White, true) };
                    check.Click += delegate
                    {
                        if (check.IsChecked == true) focus.Selected.Add(app.Name);
                        else focus.Selected.Remove(app.Name);
                        apply.IsEnabled = focus.Selected.Count > 0;
                    };
                    supported.Children.Add(Ui.Space(Ui.Pair(check, Ui.Text(Format.Size(app.Memory), 14, Ui.Muted)), 0, 13, 0, 9));
                }
                if (items.Count == 0) supported.Children.Add(Ui.Space(Ui.Paragraph(history.Latest == null ? L.T("Waiting for the first reading.") :
                    L.T("No supported app is running. Open a browser, Discord, Steam or Spotify and refresh.")), 0, 12));
            };
            populate();
            if (history.Latest == null) refresh = delegate { if (history.Latest != null) { populate(); refresh = null; } };
        }

        private void ChangeFocus()
        {
            if (focus.Active)
            {
                int left = focus.Restore();
                notification = left == 0 ? L.T("Focus stopped. Running process priorities were checked.") :
                    left + (" " + L.T("priorities could not be restored. Try stopping Focus again."));
            }
            else
            {
                if (!Confirm(L.T("Start focus"), L.T("Temporarily lower CPU priority for these apps?\\n\\n") +
                    string.Join(", ", focus.Selected) + L.T("\\n\\nStopping Focus restores the original priority."))) return;
                int skipped = focus.Start();
                notification = focus.Active ? focus.Count + (" " + L.T("processes temporarily set to lower priority.")) : L.T("No eligible process with normal priority found.");
                if (skipped > 0) notification += (" " + L.T("Inaccessible") + " ") + skipped + (" " + L.T("processes skipped."));
            }
            Render(true);
        }

        private void StartupPage()
        {
            actions.Children.Add(Ui.Button(L.T("Manage in Windows"), delegate { Launch("ms-settings:startupapps"); }, "\uE8A7", true));
            var list = Ui.Stack(Ui.Text(L.T("Apps at sign-in"), 19, Ui.White, true),
                Ui.Space(Ui.Paragraph(L.T("Restore items disabled here at any time. Manage other entries in Windows Settings.")), 0, 7));
            try
            {
                var entries = StartupItem.Read();
                foreach (var item in entries)
                {
                    list.Children.Add(Ui.Rule());
                    var badge = Ui.Badge(!item.Enabled.HasValue ? L.T("Check in Windows") : item.Enabled.Value ? L.T("Enabled") : L.T("Disabled"),
                        item.Enabled == true ? Ui.Mint : Ui.Muted);
                    var app = Ui.Text(item.Name, 15, Ui.White, true);
                    app.ToolTip = item.Name;
                    var buttons=Ui.Inline(badge);
                    if(item.Control!=null)
                        buttons.Children.Add(Ui.Space(Ui.Button(item.Control.Restore?L.T("Restore startup"):L.T("Disable at sign-in"),delegate{ChangeStartup(item);}),10));
                    list.Children.Add(Ui.Pair(app,buttons));
                }
                if (entries.Count == 0) list.Children.Add(Ui.Space(Ui.Paragraph(L.T("No Run entries for this account.")), 0, 20));
            }
            catch (Exception) { list.Children.Add(Ui.Space(Ui.Paragraph(L.T("Unable to read entries. Check Windows Settings.")), 0, 18)); }
            content.Children.Add(Ui.Box(list));
            content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Only Run entries for this account are listed. See Windows for other startup sources."), 13), 0, 16));
        }

        private void EventsPage()
        {
            var save = Ui.Button(L.T("Save report"), SaveReport, "\uE74E", true);
            save.IsEnabled = history.Incidents.Count > 0;
            actions.Children.Add(save);
            content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Your markers and three consecutive high readings appear here. Each card shows peaks over the preceding 30 seconds. Up to 100 events are kept per session.")), 0, 0, 0, 17));
            if (history.Incidents.Count == 0)
            {
                var empty = Ui.Stack(Ui.Icon("\uE81C", 30, Ui.Mint), Ui.Space(Ui.Text(L.T("No events yet"), 19, Ui.White, true), 0, 15),
                    Ui.Space(Ui.Paragraph(L.T("Select Mark stutter after a slowdown to review recent measurements and top processes.")), 0, 8));
                content.Children.Add(Ui.Box(empty, Ui.CardColor, 25));
            }
            foreach (var item in history.Incidents)
            {
                var top = Ui.Pair(Ui.Text(item.Title, 17, Ui.White, true), Ui.Text(item.Time.ToLocalTime().ToString("dd.MM.yyyy   HH:mm:ss"), 13, Ui.Muted));
                var values = Ui.Columns(-1, -1, -1, -1);
                for (int i = 0; i < 4; i++)
                    Ui.Place(values, Ui.Text(History.Names[i] + "  " + Format.Percent(item.Peaks[i]), 14, Ui.Colors[i], true), i);
                var card = Ui.Stack(top, Ui.Space(values, 0, 14), Ui.Space(Ui.Paragraph(item.Detail), 0, 12),
                    Ui.Rule(), Ui.Paragraph(item.Recommendation, 14, Ui.White));
                if (item.ReviewMetric >= 0)
                {
                    var inspect = Ui.Button(L.T("Live chart  →"), delegate
                    {
                        metric = item.ReviewMetric;
                        sort = metric == 1 ? 1 : metric == 3 ? 2 : 0;
                        search = "";
                        duration = 1;
                        technical = true;
                        Navigate(0);
                    }, "", false, true);
                    inspect.HorizontalAlignment = HorizontalAlignment.Left;
                    card.Children.Add(Ui.Space(inspect, 0, 10));
                }
                content.Children.Add(Ui.Space(Ui.Box(card), 0, 0, 0, 13));
            }
            content.Children.Add(Ui.Paragraph(L.T("Concurrent activity alone does not establish the cause. Check apps that repeatedly appear."), 13));
        }

        private void SaveReport()
        {
            SaveText(history.Export(), "Nabiz-", L.T("Save session report"), L.T("Report saved with process names and event times."));
        }

        private void SaveText(string text, string prefix, string title, string success)
        {
            var dialog = new SaveFileDialog { AddExtension = true, DefaultExt = ".txt", Filter = L.T("Text file (*.txt)") + "|*.txt",
                FileName = prefix + DateTime.Now.ToString("yyyy-MM-dd-HHmmss") + ".txt", Title = title };
            if (dialog.ShowDialog(Window) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, text, new UTF8Encoding(true));
                notification = success;
                Render(true);
            }
            catch (Exception) { Tell(L.T("Could not save the report. Choose a different location.")); }
        }

        private void AboutPage()
        {
            UpdatePanel();
            StylePage();
            var body = Ui.Stack(Ui.Pair(Ui.Text("Nabız", 23, Ui.White, true), Ui.Badge(Updates.Current.ToString(3), Ui.Mint)),
                Ui.Space(Ui.Paragraph(L.T("Local performance monitor for Windows. Select a resource card to open its detailed chart.")), 0, 9));
            Action<string, string> section = delegate(string name, string detail)
            {
                body.Children.Add(Ui.Rule());
                body.Children.Add(Ui.Text(name, 16, Ui.White, true));
                body.Children.Add(Ui.Space(Ui.Paragraph(detail), 0, 6));
            };
            section(L.T("Measurements"), L.T("Samples every two seconds, stored for 15 minutes. Long gaps reset the chart. Missing values appear as dashes."));
            section(L.T("Alert thresholds"), L.T("CPU 85%, memory 90%, GPU and disk 95%. Three consecutive high readings trigger an event, at most once per minute per resource. Storage alerts start below 10% free."));
            section(L.T("Hardware"), L.T("Uses the first supported NVIDIA GPU and temperature sensor, otherwise the busiest Windows GPU engine. Disk activity shows the busiest disk and throughput covers all drives."));
            section(L.T("Your data"), L.T("Readings and events stay in memory until you close Nabız. You can export events locally. Language and folder exclusions are saved on this PC."));
            content.Children.Add(Ui.Box(body));
        }
    }
}
