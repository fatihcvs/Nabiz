using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Forms = System.Windows.Forms;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private string duplicateRoot;
        private int minimumIndex = 1, groupPage, copiesPage;
        private static readonly long[] MinimumBytes = { 1, 1048576, 10485760, 104857600 };
        private DuplicateFinder duplicateResult;
        private CopyGroup viewedGroup;
        private CancellationTokenSource duplicateJob;
        private TextBlock duplicateProgress;

        private string PickLocalFolder()
        {
            using (var dialog = new Forms.FolderBrowserDialog { Description = L.T("Select a local folder"), ShowNewFolderButton = false })
                return dialog.ShowDialog() == Forms.DialogResult.OK ? dialog.SelectedPath : null;
        }

        private void DuplicatePage()
        {
            if (duplicateJob != null)
            {
                actions.Children.Add(Ui.Button(L.T("Cancel"), delegate { if (duplicateJob != null) duplicateJob.Cancel(); }));
                duplicateProgress = Ui.Paragraph(working ? L.T("Checking the original again…") : L.T("Checking file sizes…"));
                content.Children.Add(Ui.Box(Ui.Stack(Ui.Text(L.T("Comparing contents"), 19, Ui.White, true),
                    Ui.Space(duplicateProgress, 0, 9), Ui.Space(new ProgressBar { IsIndeterminate = true, Height = 5, Foreground = Ui.Brush(Ui.Mint) }, 0, 18))));
                return;
            }
            if (viewedGroup != null)
            {
                ShowCopies();
                return;
            }
            var browse = Ui.Button(L.T("Choose folder"), delegate
            {
                var path = PickLocalFolder();
                if (path == null) return;
                if (protection.Covers(path)) { Tell(L.T("This folder is protected.")); return; }
                duplicateRoot = path;
                duplicateResult = null;
                notification = null;
                Render(true);
            }, "\uE8B7", duplicateRoot == null);
            actions.Children.Add(browse);
            if (duplicateRoot != null)
                actions.Children.Add(Ui.Space(Ui.Button(L.T("Find copies"), StartDuplicates, "\uE721", true), 8));
            var title = Ui.Text(duplicateRoot ?? L.T("Find identical files"), 18, Ui.White, true);
            title.ToolTip = duplicateRoot;
            var options = Switch(new[] { L.T("All sizes"), "1 MB+", "10 MB+", "100 MB+" }, minimumIndex, delegate(int index)
            {
                minimumIndex = index;
                duplicateResult = null;
                notification = null;
                Render(true);
            });
            options.HorizontalAlignment = HorizontalAlignment.Left;
            var panel = Ui.Stack(title, Ui.Space(Ui.Paragraph(L.T("Choose a folder. Files of the same size are compared locally, byte by byte. Protected files, hard links and empty files are skipped.")), 0, 8, 0, 16),
                options);
            var card = Ui.Box(panel, "#152630", 22, 17, "#26464E");
            content.Children.Add(card);
            if (duplicateResult == null)
            {
                var rules = Ui.Button(L.T("Protected folders"), delegate { SetCleanTab(2); Navigate(1); }, "\uE72E", false, true);
                rules.HorizontalAlignment = HorizontalAlignment.Left;
                content.Children.Add(Ui.Space(rules, 0, 12));
                return;
            }
            var found = duplicateResult.Groups;
            var summary = Ui.Text(found.Count == 0 ? L.T("No matching files") : L.F("{0} groups · {1} in extra copies", found.Count, Format.Size(found.Sum(g => g.Extra))), 18, Ui.White, true);
            content.Children.Add(Ui.Space(summary, 0, 18));
            string stats = L.F("Compared {0} files · {1} skipped", duplicateResult.Examined, duplicateResult.Skipped);
            if (duplicateResult.Limited) stats += "  •  " + L.T("Partial scan. Choose a smaller folder.");
            content.Children.Add(Ui.Space(Ui.Paragraph(stats, 13, duplicateResult.Limited ? Ui.Amber : Ui.Muted), 0, 5, 0, 15));
            if (found.Count == 0) return;
            groupPage = Math.Min(groupPage, (found.Count - 1) / 12);
            AddPager(groupPage, found.Count, delegate(int pageIndex) { groupPage = pageIndex; });
            foreach (var group in found.Skip(groupPage * 12).Take(12))
            {
                var view = Ui.Button(L.T("Review"), delegate { viewedGroup = group; copiesPage = 0; notification = null; Render(true); }, "\uE76C", false, true);
                string name = Path.GetFileName(group.Copies[0].PathName);
                var icon = Ui.Box(Ui.Icon("\uE8C8", 20, Ui.Mint), "#213E41", 12, 11, Ui.Clear);
                var info = Ui.Stack(Ui.Text(name, 15, Ui.White, true), Ui.Space(Ui.Text(L.F("{0} files · {1} each", group.Copies.Count, Format.Size(group.Copies[0].Size)), 13, Ui.Muted), 0, 4));
                var line = Ui.Columns(58, -1, 126, 0);
                icon.HorizontalAlignment = HorizontalAlignment.Left;
                Ui.Place(line, icon, 0);
                Ui.Place(line, Ui.Space(info, 0, 0, 12), 1);
                Ui.Place(line, Ui.Text(Format.Size(group.Extra), 15, Ui.Mint, true), 2);
                Ui.Place(line, view, 3);
                content.Children.Add(Ui.Space(Ui.Box(line, Ui.CardColor, 14, 12), 0, 0, 0, 9));
            }
        }

        private void AddPager(int at, int count, Action<int> go)
        {
            int total = (count + 11) / 12;
            if (total < 2) return;
            var prev = Ui.Button(L.T("Previous"), delegate { go(at - 1); Render(true); });
            var next = Ui.Button(L.T("Next"), delegate { go(at + 1); Render(true); });
            prev.IsEnabled = at > 0;
            next.IsEnabled = at + 1 < total;
            content.Children.Add(Ui.Space(Ui.Pair(Ui.Text((at + 1) + " / " + total), Ui.Inline(prev, Ui.Space(next, 8))), 0, 0, 0, 14));
        }

        private void ShowCopies()
        {
            var group = viewedGroup;
            actions.Children.Add(Ui.Button(L.T("All groups"), delegate { viewedGroup = null; notification = null; Render(true); }, "\uE72B"));
            var title = Ui.Text(L.F("{0} files · {1} each", group.Copies.Count, Format.Size(group.Copies[0].Size)), 20, Ui.White, true);
            content.Children.Add(Ui.Space(Ui.Stack(title, Ui.Space(Ui.Paragraph(L.T("Choose the file to keep. You can then move other copies to the Recycle Bin one at a time.")), 0, 7)), 0, 0, 0, 18));
            copiesPage = Math.Min(copiesPage, (group.Copies.Count - 1) / 12);
            AddPager(copiesPage, group.Copies.Count, delegate(int index) { copiesPage = index; });
            foreach (var file in group.Copies.Skip(copiesPage * 12).Take(12))
            {
                var name = Ui.Text(Path.GetFileName(file.PathName), 16, Ui.White, true);
                bool keep = group.Keep == file;
                var label = keep ? Ui.Pair(name, Ui.Badge(L.T("Keeping"), Ui.Mint)) : Ui.Pair(name, Ui.Text(""));
                var buttons = Ui.Inline(Ui.Button(L.T("Show in folder"), delegate { Reveal(file.PathName); }, "\uE8B7", false, true));
                if (!keep)
                {
                    buttons.Children.Add(Ui.Space(Ui.Button(L.T("Keep this one"), delegate { group.Keep = file; Render(false); }, "\uE73E", group.Keep == null), 12));
                    if (group.Keep != null)
                        buttons.Children.Add(Ui.Space(Ui.Button(L.T("Move to Recycle Bin"), delegate { RecycleCopy(group, file); }, "\uE74D"), 12));
                }
                var box = Ui.Stack(label, Ui.Space(Ui.Paragraph(file.PathName, 13), 0, 7, 0, 12), buttons);
                content.Children.Add(Ui.Space(Ui.Box(box, keep ? "#142D33" : Ui.CardColor, 18, 14, keep ? "#327363" : Ui.Line), 0, 0, 0, 12));
            }
        }

        private async void StartDuplicates()
        {
            if (duplicateJob != null || duplicateRoot == null || working) return;
            var job = duplicateJob = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token);
            notification = null;
            groupPage = 0;
            duplicateResult = null;
            Render(true);
            try
            {
                string directory = duplicateRoot;
                long minimum = MinimumBytes[minimumIndex];
                Action<int,int> update = (done,total) => Window.Dispatcher.InvokeAsync(delegate
                {
                    if (!closing && page == 7 && duplicateJob == job) duplicateProgress.Text = L.F("File {0} of {1}", done, total);
                });
                duplicateResult = await Task.Run(() => DuplicateFinder.Find(directory, minimum, protection, job.Token, update), job.Token);
            }
            catch (OperationCanceledException) { if (page == 7) notification = L.T("Scan cancelled."); }
            catch (Exception) { if (page == 7) notification = L.T("Cannot read the folder. Choose another location."); }
            finally
            {
                duplicateJob = null;
                job.Dispose();
                if (!closing && page == 7) Render(true);
            }
        }

        private async void RecycleCopy(CopyGroup group, RecycleCandidate file)
        {
            if (working || group.Keep == null || file == group.Keep || viewedGroup != group) return;
            if (!Confirm(L.T("Move to Recycle Bin"), L.T("Keep this file") + "\n" + group.Keep.PathName +
                "\n\n" + L.T("Move to Recycle Bin") + "\n" + file.PathName + "\n\n" + L.T("Continue?"))) return;
            var job = duplicateJob = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token);
            working = true;
            notification = null;
            Render(true);
            bool done = false;
            try
            {
                using (var held = await Task.Run(() => group.VerifyPair(file, job.Token), job.Token))
                    if (held != null && !job.IsCancellationRequested) done = file.Recycle(new WindowInteropHelper(Window).Handle);
            }
            catch (Exception) { done = false; }
            finally
            {
                bool cancelled = job.IsCancellationRequested;
                job.Dispose();
                duplicateJob = null;
                working = false;
                if (done)
                {
                    Journal.Add(2,1,file.Size);
                    group.Copies.Remove(file);
                    if (group.Copies.Count < 2) { duplicateResult.Groups.Remove(group); viewedGroup = null; }
                    InvalidateMap();
                    InvalidateCare();
                    notification = L.T("Copy moved to the Recycle Bin. The original was kept.");
                }
                else notification = cancelled ? L.T("Cancelled.") : L.T("Could not verify both files. Scan again.");
                Render(true);
            }
        }

        private void InvalidateMap()
        {
            if (indexing != null) indexing.Cancel();
            basket.Clear(); reviewing=false;lastMap=null;filters=new FileFilter();
            space = null;
            currentFolder = selectedFile = null;
            entries.Clear();
        }
    }
}
