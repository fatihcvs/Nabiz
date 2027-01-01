using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Nabiz
{
    internal sealed class InstalledApp
    {
        public string Name, Publisher, Version, Msi;
        public long Bytes;
        public string Key { get { return Name + "\0" + Publisher + "\0" + Version; } }

        public static List<InstalledApp> List()
        {
            var apps = new Dictionary<string, InstalledApp>(StringComparer.OrdinalIgnoreCase);
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            foreach (var keyName in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
            {
                try
                {
                    using (var key = hive.OpenSubKey(keyName))
                    {
                        if (key == null) continue;
                        foreach (string child in key.GetSubKeyNames())
                        {
                            try
                            {
                                using (var entry = key.OpenSubKey(child))
                                {
                                    if (entry == null || Convert.ToString(entry.GetValue("SystemComponent")) == "1") continue;
                                    string name = Convert.ToString(entry.GetValue("DisplayName")).Trim();
                                    if (name.Length == 0) continue;
                                    string publisher = Convert.ToString(entry.GetValue("Publisher")).Trim();
                                    string version = Convert.ToString(entry.GetValue("DisplayVersion")).Trim();
                                    long kb;
                                    if (!long.TryParse(Convert.ToString(entry.GetValue("EstimatedSize")), out kb) || kb <= 0 || kb > long.MaxValue / 1024) kb = -1;
                                    string id = name + "\0" + publisher + "\0" + version;
                                    InstalledApp previous;
                                    long bytes = kb > 0 ? kb * 1024 : -1;
                                    if (apps.TryGetValue(id, out previous) && previous.Bytes >= bytes) continue;
                                    apps[id] = new InstalledApp { Msi=Convert.ToString(entry.GetValue("WindowsInstaller"))=="1"?child:null, Name = name, Publisher = publisher, Version = version, Bytes = bytes };
                                }
                            }
                            catch (UnauthorizedAccessException) { }
                            catch (System.IO.IOException) { }
                            catch (System.Security.SecurityException) { }
                        }
                    }
                }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
                catch (System.IO.IOException) { }
            }
            return apps.Values.OrderByDescending(a => a.Bytes).ThenBy(a => a.Name).ToList();
        }
    }

    internal partial class MainWindow
    {
        private bool installedView;
        private readonly HashSet<string> rareApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string installedSearch = "";
        private void ApplicationPage()
        {
            var tabs = Switch(new[] { L.T("Startup"), L.T("Installed apps"), L.T("Leftovers"), L.T("Drivers") }, remnants?2:installedView ? 1 : 0, delegate(int index)
            {
                if(index==3){ShowDrivers();return;}
                remnants=index==2;
                installedView = index == 1;
                Render(true);
            });
            tabs.HorizontalAlignment = HorizontalAlignment.Left;
            content.Children.Add(Ui.Space(tabs, 0, 0, 0, 15));
            if(remnants){RemnantPanel();return;}
            if (!installedView) { StartupPage(); return; }
            actions.Children.Add(Ui.Space(Ui.Button(L.T("Updates"),delegate{Navigate(11);},"\uE895",false,true),0,0,10));
            actions.Children.Add(Ui.Button(L.T("Manage in Windows"), delegate { Launch("ms-settings:appsfeatures"); }, "\uE8A7", true));
            ShowPrograms(InstalledApp.List());
        }

        private void ShowPrograms(List<InstalledApp> programs)
        {
            var input = new TextBox { Text = installedSearch, Background = Ui.Brush("#10151D"), Foreground = Ui.Brush(Ui.White), CaretBrush = Ui.Brush(Ui.Mint),
                BorderBrush = Ui.Brush(Ui.Line), Padding = new Thickness(9,6,9,6), Width = 210, ToolTip = L.T("Search apps or publishers") };
            var count = Ui.Text("", 17, Ui.White, true);
            var list = Ui.Stack();
            var openSummary = Ui.Button(L.T("Maintenance"), delegate { Navigate(8); }, "\uE9D5", false, true);
            var note = Ui.Paragraph(L.T("Tick apps you rarely use. Your choices last for this session and do not uninstall anything."), 13);
            var marked = Ui.Text("", 14, Ui.Mint, true);
            Action updateMarked = delegate { marked.Text = L.F("Marked for review  {0}", programs.Count(p => rareApps.Contains(p.Key))); };
            updateMarked();
            Action filter = delegate
            {
                list.Children.Clear();
                string query = input.Text.Trim();
                var found = programs.Where(program => (program.Name + " " + program.Publisher)
                    .IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                count.Text = found.Count + (" " + L.T("apps"));
                foreach (var program in found)
                {
                    var stats = Ui.Text(program.Bytes < 0 ? L.T("Unknown") : Format.Size(program.Bytes), 14, program.Bytes < 0 ? Ui.Dim : Ui.Mint, true);
                    var title = Ui.Text(program.Name, 14, Ui.White, true);
                    title.ToolTip = program.Name;
                    var detail = string.Join("  •  ", new[] { program.Publisher, program.Version }.Where(label => !string.IsNullOrWhiteSpace(label)));
                    var row = Ui.Stack(title);
                    if (detail.Length > 0) row.Children.Add(Ui.Space(Ui.Text(detail, 13, Ui.Muted), 0, 4));
                    list.Children.Add(Ui.Rule());
                    var check = new CheckBox { IsChecked = rareApps.Contains(program.Key), ToolTip = L.T("Rarely used") };
                    System.Windows.Automation.AutomationProperties.SetName(check, L.T("Rarely used") + " · " + program.Name);
                    check.Click += delegate
                    {
                        if (check.IsChecked == true) rareApps.Add(program.Key);
                        else rareApps.Remove(program.Key);
                        updateMarked();
                    };
                    var entry = Ui.Columns(33, -1, 0);
                    Ui.Place(entry, check, 0);
                    Ui.Place(entry, Ui.Space(row,0,0,14), 1);
                    var uninstall=Ui.Button(L.T("Uninstall"),delegate{Uninstall(program);},"",false,true);
                    uninstall.IsEnabled=!inspecting;
                    Ui.Place(entry, Ui.Inline(stats,Ui.Space(uninstall,14)), 2);
                    list.Children.Add(entry);
                }
            };
            input.TextChanged += delegate { installedSearch = input.Text; filter(); };
            filter();
            content.Children.Add(Ui.Box(Ui.Stack(Ui.Pair(count, Ui.Inline(Ui.Space(Ui.Text(L.T("Search"), 13, Ui.Muted), 0, 0, 8), input)),
                Ui.Space(Ui.Paragraph(L.T("Desktop apps are sorted by estimated install size. Open Windows to manage or uninstall them."), 13), 0, 12),
                Ui.Space(note,0,4), Ui.Space(Ui.Pair(marked, openSummary),0,8), list)));
        }
    }
}
