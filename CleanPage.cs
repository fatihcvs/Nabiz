using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private Scan scan;
        private int cleanTab, ageIndex;
        private BrowserCache browserCache;
        private readonly int[] cacheDays = { 7, 14, 30 };
        private string[] CategoryNames { get { return cleanTab == 1 ? BrowserCache.Names : cleanTab==3 ? BrowserCache.SmartLabels : Cleanup.Labels; } }
        private bool scanning;
        private int detailKind = -1, filePage;
        private const int PageSize = 30;
        private TextBlock selection;
        private Button remove;
        private readonly CheckBox[] groups = new CheckBox[3];
        private readonly TextBlock[] groupCounts = new TextBlock[3];

        private void SetCleanTab(int index)
        {
            if (scanning || working) return;
            cleanTab = index;
            browserCache = null;
            scan = null;
            notification = null;
            detailKind = -1;
        }

        private void CleanPage()
        {
            if (!scanning && !working)
            {
                var tabs = Switch(new[] { L.T("Temporary files"), L.T("Browsers"), L.T("Protected folders"), L.T("Smart cleanup") }, cleanTab, delegate(int index)
                {
                    if (index != cleanTab) { SetCleanTab(index); Render(true); }
                });
                tabs.HorizontalAlignment = HorizontalAlignment.Left;
                content.Children.Add(Ui.Space(tabs, 0, 0, 0, 16));
            }
            if (!protection.Available)
            {
                content.Children.Add(Ui.Box(Ui.Paragraph(L.T("Protection settings could not be read. File operations are disabled."), 14, Ui.Amber)));
                return;
            }
            if (cleanTab == 2) { ProtectionPage(); return; }
            var start = Ui.Button(scanning ? L.T("Scanning…") : scan == null ? L.T("Start scan") : L.T("Scan again"), BeginScan, "\uE721", true);
            start.IsEnabled = !scanning && !working;
            actions.Children.Add(start);
            if (scanning || working)
            {
                var progress = Ui.Stack(Ui.Text(working ? L.T("Checking selected files") : L.T("Looking for old files"), 19, Ui.White, true),
                    Ui.Space(Ui.Paragraph(working ? L.T("Changed files and files in use are skipped.") : L.T("Scanning does not change files.")), 0, 7),
                    Ui.Space(new ProgressBar { IsIndeterminate = true, Height = 5, Foreground = Ui.Brush(Ui.Mint), Background = Ui.Brush(Ui.Line) }, 0, 22));
                content.Children.Add(Ui.Box(progress));
                return;
            }
            if (cleanTab == 1)
            {
                var age = Switch(cacheDays.Select(d => L.F("{0}+ days", d)).ToArray(), ageIndex, delegate(int i)
                {
                    SetCleanTab(1);
                    ageIndex = i;
                    Render(true);
                });
                var message = Ui.Paragraph(L.T("Close your browser before scanning. Only old JavaScript and WebAssembly code cache files are eligible. Cookies, history and passwords are kept."), 13);
                content.Children.Add(Ui.Space(Ui.Box(Ui.Stack(Ui.Pair(Ui.Text(L.T("Code cache"), 16, Ui.Mint, true), age), Ui.Space(message, 0, 10)), "#142832", 18, 14, "#26444B"), 0, 0, 0, 14));
            }
            var headline = Ui.Text(scan == null ? L.T("What gets scanned?") : Format.Size(scan.Files.Sum(f => f.Size)) + (" " + L.T("found")), 20, Ui.White, true);
            var hint = Ui.Paragraph(scan == null ? L.T("Review temporary files and crash dumps in your user profile, then choose what to delete.") :
                scan.Files.Count == 0 ? L.T("No files match these rules.") :
                L.T("Review the paths first. Logs and crash dumps can help diagnose problems."));
            if(cleanTab==3){
                hint.Text=L.T("Local DirectX cache and code caches of closed apps, 30+ days old. Rebuilding the cache may slow the next launch.");
                var pick=Ui.Button(L.T("Choose folder"),delegate{
                    if(indexing!=null){Tell(L.T("Scanning…"));return;}
                    string dir=PickLocalFolder(); if(dir==null)return;
                    Navigate(6);
                    filters=new FileFilter{Installers=true,Age=1,Category=6};
                    ReadSpace(dir,null,3,null,null);
                },"\uE8B7");
                content.Children.Add(Ui.Space(Ui.Box(Ui.Pair(Ui.Stack(Ui.Text(L.T("Old installers"),17,Ui.White,true),
                    Ui.Space(Ui.Paragraph(L.T("Review packages and setup files older than 30 days in the disk map."),13),0,5)),pick),"#153139",16,14,"#2E4857"),0,0,0,14));
            }
            if (cleanTab == 1) hint.Text = L.T("Open browsers are skipped. Select files after reviewing the results.");
            var body = Ui.Stack(headline, Ui.Space(hint, 0, 6, 0, 6));
            for (int i = 0; i < 3; i++)
            {
                int kind = i;
                var items = scan == null ? new List<CleanItem>() : scan.Files.Where(f => f.Kind == kind).ToList();
                string description = Cleanup.Days[i] + (" " + L.T("days or older  •  *")) + Cleanup.Suffix[i];
                if (cleanTab == 1)
                {
                    description = L.T("Code cache");
                    if (browserCache != null && !browserCache.Present[i]) description = L.T("No local profile");
                    if (browserCache != null && browserCache.Open[i]) description = L.T("Browser running · skipped");
                }
                if(cleanTab==3){
                    description=L.F("{0}+ days",30)+" · "+(i==0?"*.dxcache, *.cache, *.bin":L.T("Code cache"));
                    if(browserCache!=null && !browserCache.Present[i])description=L.T("No local profile");
                    if(browserCache!=null && browserCache.Open[i])description=L.T("Running · skipped");
                }
                var label = Ui.Stack(Ui.Text(CategoryNames[i], 15, Ui.White, true),
                    Ui.Space(Ui.Text(description, 13, Ui.Muted), 0, 4));
                var row = Ui.Columns(-1, 135, 120);
                if (scan == null) Ui.Place(row, label, 0);
                else
                {
                    var check = new CheckBox { Content = label, IsEnabled = items.Count > 0, IsChecked = items.Count > 0 && items.All(f => f.Selected) };
                    groups[i] = check;
                    check.Click += delegate
                    {
                        foreach (var file in items) file.Selected = check.IsChecked == true;
                        Render(false);
                    };
                    Ui.Place(row, check, 0);
                    groupCounts[i] = Ui.Text(items.Count + (" " + L.T("files")), 13, Ui.Muted);
                    Ui.Place(row, Ui.Stack(Ui.Text(Format.Size(items.Sum(f => f.Size)), 15, Ui.White, true),
                        Ui.Space(groupCounts[i], 0, 4)), 1);
                    var show = Ui.Button(detailKind == i ? L.T("Hide") : L.T("View files"), delegate
                    {
                        detailKind = detailKind == kind ? -1 : kind;
                        filePage = 0;
                        Render(false);
                    }, "", false, true);
                    show.IsEnabled = items.Count > 0;
                    Ui.Place(row, show, 2);
                }
                body.Children.Add(Ui.Rule());
                body.Children.Add(row);
                if (scan != null && detailKind == i && items.Count != 0) FileList(body, items);
            }
            content.Children.Add(Ui.Box(body));
            if (scan == null) return;
            if (scan.Skipped > 0 || scan.Limited) content.Children.Add(Ui.Space(Ui.Paragraph(
                (scan.Limited ? (L.T("Scan limit reached.") + " ") : "") + scan.Skipped + (" " + L.T("unavailable or linked items skipped.")), 13, Ui.Amber), 0, 12));
            selection = Ui.Text("", 15, Ui.White, true);
            remove = Ui.Button(L.T("Delete selected"), DeleteFiles, "\uE74D");
            remove.Background = Ui.Brush("#733848");
            var footer = Ui.Pair(Ui.Stack(selection, Ui.Space(Ui.Paragraph(L.T("Permanent deletion cannot be undone."), 13, Ui.Amber), 0, 5)), remove);
            content.Children.Add(Ui.Space(Ui.Box(footer), 0, 16));
            UpdateSelection();
        }

        private void FileList(StackPanel parent, List<CleanItem> files)
        {
            int pages = (files.Count + PageSize - 1) / PageSize;
            filePage = Math.Min(filePage, pages - 1);
            var list = Ui.Stack();
            foreach (var file in files.Skip(filePage * PageSize).Take(PageSize))
            {
                var check = new CheckBox { IsChecked = file.Selected, VerticalAlignment = VerticalAlignment.Center };
                string name = Path.GetFileName(file.Path);
                System.Windows.Automation.AutomationProperties.SetName(check, name);
                check.Click += delegate { file.Selected = check.IsChecked == true; UpdateSelection(); };
                var info = Ui.Stack(Ui.Text(name, 13, Ui.White, true),
                    Ui.Space(Ui.Paragraph(file.Path, 12, Ui.Muted), 0, 1));
                var row = Ui.Columns(33, -1, 102);
                Ui.Place(row, check, 0);
                Ui.Place(row, info, 1);
                Ui.Place(row, Ui.Stack(Ui.Text(Format.Size(file.Size), 13), Ui.Text(DateTime.FromFileTimeUtc(file.Modified).ToLocalTime().ToString("dd.MM.yyyy"), 12, Ui.Dim)), 2);
                list.Children.Add(Ui.Space(row, 0, 7, 0, 7));
            }
            if (pages > 1)
            {
                var prev = Ui.Button(L.T("Previous"), delegate { filePage--; Render(true); });
                var next = Ui.Button(L.T("Next"), delegate { filePage++; Render(true); });
                prev.IsEnabled = filePage > 0;
                next.IsEnabled = filePage + 1 < pages;
                list.Children.Insert(0, Ui.Pair(Ui.Text((L.T("Page") + " ") + (filePage + 1) + " / " + pages), Ui.Inline(prev, Ui.Space(next, 8))));
            }
            parent.Children.Add(Ui.Space(Ui.Box(list, "#10151E", 14, 12), 0, 15));
        }

        private void UpdateSelection()
        {
            var chosen = scan.Files.Where(f => f.Selected).ToList();
            selection.Text = chosen.Count + (" " + L.T("files selected  •") + "  ") + Format.Size(chosen.Sum(f => f.Size));
            remove.IsEnabled = chosen.Count > 0;
            for (int i = 0; i < 3; i++)
            {
                int count = scan.Files.Count(f => f.Kind == i);
                int selected = chosen.Count(f => f.Kind == i);
                groups[i].IsChecked = selected == 0 ? false : selected == count ? true : (bool?)null;
                groupCounts[i].Text = selected == 0 ? count + (" " + L.T("files")) : selected + "/" + count + (" " + L.T("selected"));
                groups[i].ToolTip = selected + " / " + count + (" " + L.T("chosen"));
            }
        }

        private async void BeginScan()
        {
            if (scanning || working) return;
            scanning = true;
            notification = null;
            scan = null;
            detailKind = -1;
            Render(true);
            try
            {
                var cache = cleanTab==3 ? BrowserCache.Desktop() : cleanTab == 1 ? new BrowserCache(cacheDays[ageIndex]) : null;
                browserCache = cache;
                scan = await Task.Run(() => Cleanup.Find(protection, cache));
            }
            catch (Exception) { if (page == 1) notification = L.T("Scan failed. Check access and try again."); }
            finally
            {
                scanning = false;
                if (!closing && page == 1) Render(true);
            }
        }

        private async void DeleteFiles()
        {
            if (working || scanning || scan == null) return;
            var chosen = scan.Files.Where(f => f.Selected).ToList();
            if (chosen.Count == 0) return;
            string groupsText = string.Join("\n", chosen.GroupBy(f => f.Kind).Select(g => "• " + CategoryNames[g.Key] + " (" + g.Count() + ")"));
            if (!Confirm(L.T("Confirm permanent deletion"), groupsText + "\n\n" + chosen.Count + (" " + L.T("files (")) + Format.Size(chosen.Sum(f => f.Size)) +
                L.T(") will be permanently deleted without using the Recycle Bin. Continue?"))) return;
            working = true;
            detailKind = -1;
            notification = null;
            Render(true);
            var freeBefore=Journal.Free(chosen);
            var deleted = new List<CleanItem>();
            try
            {
                await Task.Run(delegate
                {
                    foreach (var file in chosen)
                    {
                        try { if (Cleanup.DeleteSelected(file)) deleted.Add(file); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                });
            }
            catch (Exception) { notification = (L.T("Operation interrupted.") + " "); }
            finally
            {
                var removed = new HashSet<CleanItem>(deleted);
                scan.Files.RemoveAll(f => removed.Contains(f));
                foreach (var file in scan.Files) file.Selected = false;
                if (deleted.Count > 0) { Journal.Add(0,deleted.Count,deleted.Sum(x=>x.Size),freeBefore); InvalidateMap(); InvalidateCare(); }
                notification += deleted.Count + (" " + L.T("files deleted (")) + Format.Size(deleted.Sum(f => f.Size)) + "). " +
                    (chosen.Count - deleted.Count) + (" " + L.T("files skipped. Scan again for current results."));
                working = false;
                Render(true);
            }
        }

        private void ProtectionPage()
        {
            var add = Ui.Button(L.T("Protect folder"), delegate
            {
                string path = PickLocalFolder();
                if (path == null) return;
                if (path.Length < 3 || path[1] != ':') { Tell(L.T("Select a local folder")); return; }
                ChangeProtection(path, true);
            }, "\uE710", true);
            add.IsEnabled = duplicateJob == null;
            actions.Children.Add(add);
            var card = Ui.Stack(Ui.Text(L.T("Protected folders"), 19, Ui.White, true),
                Ui.Space(Ui.Paragraph(L.T("These folders and their subfolders are excluded from cleanup and duplicate searches. The disk map keeps them read-only. Your list is stored on this PC.")), 0, 8));
            foreach (string item in protection.Paths)
            {
                var undo = Ui.Button(L.T("Remove protection"), delegate
                {
                    if (Confirm(L.T("Remove protection"), item + "\n\n" + L.T("Continue?"))) ChangeProtection(item, false);
                }, "", false, true);
                undo.IsEnabled = duplicateJob == null;
                card.Children.Add(Ui.Rule());
                card.Children.Add(Ui.Pair(Ui.Paragraph(item, 14, Ui.White), undo));
            }
            if (protection.Paths.Length == 0)
                card.Children.Add(Ui.Space(Ui.Badge(L.T("No folders added"), Ui.Muted), 0, 17));
            content.Children.Add(Ui.Box(card));
        }

        private void ChangeProtection(string path, bool add)
        {
            if (duplicateJob != null || working || scanning) return;
            if (!protection.Update(path, add)) { Tell(L.T("Could not save settings.")); return; }
            InvalidateCare(); leftovers.Clear(); basket.Clear();reviewing=false;
            scan = null;
            duplicateResult = null;
            viewedGroup = null;
            if (duplicateRoot != null && protection.Covers(duplicateRoot)) duplicateRoot = null;
            Render(false);
        }
    }
}
