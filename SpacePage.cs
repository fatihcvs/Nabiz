using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private SpaceIndex space;
        private SpaceNode currentFolder, selectedFile;
        private List<SpaceRow> entries = new List<SpaceRow>();
        private CancellationTokenSource indexing;
        private int spaceMode, spacePage;
        private string extension, spaceNotice, progressText;
        private TextBlock progressLabel;
        private const int RowsPerPage = 25;
        private readonly string[] mapColors = { "#53DFC1", "#9B9BFB", "#6BB5FA", "#F8BC77", "#E896BC", "#80D5E8", "#B4D898", "#C2A3EE", "#83A6BD" };

        private void SpacePage()
        {
            if (indexing != null)
            {
                actions.Children.Add(Ui.Button(L.T("Cancel"), delegate { if (indexing != null) indexing.Cancel(); }));
                progressLabel = Ui.Text(progressText, 14, Ui.Muted);
                var bar = new ProgressBar { IsIndeterminate = true, Height = 5, Foreground = Ui.Brush(Ui.Mint), Background = Ui.Brush(Ui.Line) };
                content.Children.Add(Ui.Box(Ui.Stack(Ui.Text(L.T("Calculating sizes"), 20, Ui.White, true), Ui.Space(progressLabel, 0, 9), Ui.Space(bar, 0, 18))));
                return;
            }
            if (spaceNotice != null) content.Children.Add(Ui.Space(Ui.Box(Ui.Paragraph(spaceNotice, 14, Ui.White), "#1A3340", 14, 12), 0, 0, 0, 14));
            if (space == null)
            {
                actions.Children.Add(Ui.Button(L.T("Choose folder"), ChooseFolder, "\uE8B7", true));
                content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Choose a drive or folder. Larger tiles represent larger items.")), 0, 0, 0, 20));
                foreach (var drive in DiskInfo.List())
                {
                    long used = drive.Total - drive.Free;
                    var name = Ui.Inline(Ui.Space(Ui.Icon("\uEDA2", 21, Ui.Mint), 0, 0, 12), Ui.Text(drive.Name, 20, Ui.White, true));
                    var scanButton = Ui.Button(L.T("Scan drive"), delegate { LoadSpace(drive.Name + "\\"); }, "\uE721");
                    var meter = Ui.Bar(100 - drive.PercentFree, drive.PercentFree < 10 ? Ui.Amber : Ui.Mint);
                    var legend = Ui.Pair(Ui.Text(Format.Size(used) + (" " + L.T("used")), 13, Ui.Muted),
                        Ui.Text(Format.Size(drive.Free) + (" " + L.T("free  /") + "  ") + Format.Size(drive.Total), 13, Ui.Muted));
                    content.Children.Add(Ui.Space(Ui.Box(Ui.Stack(Ui.Pair(name, scanButton), Ui.Space(meter, 0, 15, 0, 9), legend)), 0, 0, 0, 15));
                }
                content.Children.Add(Ui.Paragraph(L.T("This scan reads file details and sizes. Links, protected and offline items may be skipped."), 13));
                return;
            }
            actions.Children.Add(Ui.Button(L.T("New location"), delegate
            {
                InvalidateMap(); spaceNotice = null;
                Render(true);
            }, "\uE8B7"));
            actions.Children.Add(Ui.Space(Ui.Button(L.T("Scan again"), delegate { ReadSpace(spaceMode==4?currentFolder.FullPath:space.Root.FullPath,null,spaceMode==4?4:0,null,null); }, "\uE72C", true), 9));
            var path = Ui.Text(currentFolder.FullPath, 16, Ui.White, true);
            path.ToolTip = path.Text;
            var up = Ui.Button(L.T("Up one level"), delegate { Browse(currentFolder.Parent, 0, null); }, "\uE74A", false, true);
            up.IsEnabled = currentFolder.Parent != null;
            content.Children.Add(Ui.Pair(path, up));
            string stats = Format.Size(currentFolder.Bytes) + "   •   " + currentFolder.FileCount.ToString("N0", Format.Tr) + (" " + L.T("files"));
            if (space.Skipped > 0) stats += ("   " + L.T("•   Scan") + " ") + space.Skipped + (" " + L.T("items skipped"));
            if (space.Limited) stats += ("   " + L.T("•   Scan limit reached"));
            content.Children.Add(Ui.Space(Ui.Paragraph(stats, 13, space.Limited ? Ui.Amber : Ui.Muted), 0, 3, 0, 14));
            var picker = Switch(new[] { L.T("Contents"), L.T("Largest 100"), L.T("File types"), L.T("Filters"), L.T("Changes") }, spaceMode, delegate(int mode) { Browse(currentFolder, mode, null); });
            picker.HorizontalAlignment = HorizontalAlignment.Left;
            content.Children.Add(Ui.Space(picker, 0, 0, 0, 14));
            if(basket.Count>0) SelectionPanel();
            if(reviewing && basket.Count>0)return;
            if(spaceMode==4){CompareSpace();return;}
            if(spaceMode==3)FilterPanel();
            if (extension != null) content.Children.Add(Ui.Space(Ui.Text((extension == "" ? L.T("No extension") : extension) + ("   " + L.T("•   100 largest files")), 15, Ui.Mint, true), 0, 0, 0, 12));
            if (selectedFile != null) FilePreview();
            if (entries.Count == 0)
            {
                content.Children.Add(Ui.Box(Ui.Paragraph(L.T("No items in this view."))));
                return;
            }
            var list = Ui.Stack();
            var mapRows = entries.Take(9).Where(r => r.Bytes > 0).ToList();
            if (mapRows.Count == 9 && entries.Count > 9)
            {
                var rest = new SpaceRow(L.T("Other")) { Bytes = entries.Skip(8).Sum(r => r.Bytes) };
                mapRows[8] = rest;
            }
            if (mapRows.Count > 0 && selectedFile == null)
            {
                var map = Map(mapRows, 0, mapRows.Count, 3.6, delegate { list.BringIntoView(new Rect(0, 0, 50, 80)); });
                map.Height = 200;
                map.ClipToBounds = true;
                content.Children.Add(Ui.Space(map, -2, 0, -2, 11));
                if(spaceMode==3)
                {
                    var legend=new WrapPanel();
                    foreach(var group in entries.GroupBy(x=>FileFilter.Kind(x.Node.Extension)).OrderByDescending(g=>g.Sum(i=>i.Bytes)))
                    {
                        var dot=Ui.Box(new Grid(),mapColors[group.Key-1],0,4,Ui.Clear);
                        dot.Width=dot.Height=10;
                        var label=Ui.Text(FileFilter.Names[group.Key]+"  "+Format.Size(group.Sum(i=>i.Bytes)),13,Ui.Muted);
                        legend.Children.Add(Ui.Space(Ui.Inline(Ui.Space(dot,0,0,7),label),0,0,20,9));
                    }
                    content.Children.Add(legend);
                }
            }
            var summary = Ui.Paragraph(L.T("The map compares logical sizes. Compression and hard links can change the actual space used."), 12, Ui.Dim);
            content.Children.Add(Ui.Space(summary, 0, 0, 0, 13));
            int pages = (entries.Count + RowsPerPage - 1) / RowsPerPage;
            spacePage = Math.Min(spacePage, pages - 1);
            if (pages > 1)
            {
                var prev = Ui.Button(L.T("Previous"), delegate { spacePage--; selectedFile = null; Render(false); });
                var next = Ui.Button(L.T("Next"), delegate { spacePage++; selectedFile = null; Render(false); });
                prev.IsEnabled = spacePage > 0;
                next.IsEnabled = spacePage + 1 < pages;
                list.Children.Add(Ui.Space(Ui.Pair(Ui.Text((L.T("Page") + " ") + (spacePage + 1) + " / " + pages, 14, Ui.Muted),
                    Ui.Inline(prev, Ui.Space(next, 6))), 0, 0, 0, 9));
            }
            foreach (var entry in entries.Skip(spacePage * RowsPerPage).Take(RowsPerPage))
            {
                bool folder = entry.Node != null && entry.Node.Folder;
                var line = Ui.Columns(30, -1, 125, 105, 26);
                Ui.Place(line, Ui.Icon(entry.Node == null ? "\uE8D2" : folder ? "\uE8B7" : "\uE8A5", 16, folder ? Ui.Mint : Ui.Muted), 0);
                var label = Ui.Text(DisplayLabel(entry), 14, Ui.White, true);
                if (spaceMode != 0 && entry.Node != null)
                    Ui.Place(line, Ui.Stack(label, Ui.Space(Ui.Text(entry.Node.Parent.FullPath, 12, Ui.Dim), 0, 3)), 1);
                else Ui.Place(line, label, 1);
                string detail = folder || entry.Node == null ? entry.Count.ToString("N0", Format.Tr) + (" " + L.T("files")) : entry.Node.Modified.ToLocalTime().ToString("dd.MM.yyyy");
                Ui.Place(line, Ui.Text(detail, 13, Ui.Muted), 2);
                var size = Ui.Text(Format.Size(entry.Bytes), 14, Ui.White, true);
                size.HorizontalAlignment = HorizontalAlignment.Right;
                Ui.Place(line, size, 3);
                Ui.Place(line, Ui.Space(Ui.Icon("\uE76C", 12, Ui.Dim), 12), 4);
                var button = Ui.Button(entry.Label, delegate { Explore(entry); });
                button.Content = line;
                button.ToolTip = entry.Node == null ? entry.Label : entry.Node.FullPath;
                button.Background = Ui.Brush(entry.Node != null && entry.Node == selectedFile ? "#1C3737" : Ui.Clear);
                button.Padding = new Thickness(7, 10, 7, 10);
                button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                if(entry.Node==null) list.Children.Add(button);
                else {
                    var select=new CheckBox{IsChecked=basket.ContainsKey(entry.Node),VerticalAlignment=VerticalAlignment.Center,ToolTip=L.T("Select up to 20 files.")};
                    System.Windows.Automation.AutomationProperties.SetName(select,entry.Node.Name);
                    select.Click+=delegate{SelectMapFile(entry.Node,select.IsChecked==true);};
                    var grid=Ui.Columns(25,-1,0);
                    var delete=Ui.Button(L.T("Delete"),delegate{selectedFile=entry.Node;spaceNotice=null;Render(true);});
                    delete.Content=Ui.Inline(Ui.Space(Ui.Icon("\uE74D",14,Ui.Amber),0,0,6),Ui.Text(L.T("Delete"),13,Ui.Amber,true));
                    delete.Background=Ui.Brush("#18"+Ui.Amber.Substring(1));delete.ToolTip=L.T("Move to Recycle Bin");
                    delete.Padding=new Thickness(9,6,9,6);
                    if(!folder)Ui.Place(grid,select,0);
                    Ui.Place(grid,button,1);Ui.Place(grid,Ui.Space(delete,6),2);list.Children.Add(grid);
                }
            }
            content.Children.Add(Ui.Box(list, Ui.CardColor, 10));
        }

        private FrameworkElement Map(List<SpaceRow> rows, int first, int count, double aspect, Action showRest)
        {
            if (count == 1)
            {
                var item = rows[first];
                bool rest = first == 8 && entries.Count > 9;
                var button = Ui.Button(item.Label, delegate { if (rest) showRest(); else Explore(item); });
                var number = Ui.Text(Format.Size(item.Bytes), 14, "#193147", true);
                var name = Ui.Text(DisplayLabel(item), 16, "#101E31", true);
                button.Content = Ui.Stack(name, Ui.Space(number, 0, 4));
                button.ToolTip = (item.Node == null ? item.Label : item.Node.FullPath) + "  •  " + Format.Size(item.Bytes);
                int category=item.Node!=null && !item.Node.Folder ? FileFilter.Kind(item.Node.Extension) :
                    item.Node==null && !rest ? FileFilter.Kind(item.Label) : 0;
                if(category>0) button.ToolTip=FileFilter.Names[category]+" · "+button.ToolTip;
                var shade = Ui.Brush(mapColors[category>0?category-1:first]).Color;
                var light = Color.FromRgb((byte)(shade.R*.72+71), (byte)(shade.G*.72+71), (byte)(shade.B*.72+71));
                button.Background = new LinearGradientBrush(light, shade, 65);
                button.Padding = new Thickness(12, 6, 12, 6);
                button.HorizontalContentAlignment = HorizontalAlignment.Left;
                button.VerticalAlignment = VerticalAlignment.Stretch;
                button.ClipToBounds = true;
                button.SizeChanged += delegate
                {
                    number.Visibility = button.ActualHeight >= 57 && button.ActualWidth >= 83 ? Visibility.Visible : Visibility.Collapsed;
                    name.Visibility = button.ActualHeight >= 32 && button.ActualWidth >= 55 ? Visibility.Visible : Visibility.Collapsed;
                };
                return Ui.Space(button, 2, 2, 2, 2);
            }
            double sum = rows.Skip(first).Take(count).Sum(r => (double)r.Bytes);
            int split = 1;
            double left = rows[first].Bytes;
            while (split < count - 1 && left + rows[first + split].Bytes * .5 < sum / 2)
                left += rows[first + split++].Bytes;
            double fraction = Math.Max(.0000001, Math.Min(.9999999, left / sum));
            if (aspect >= 1)
            {
                var grid = Ui.Columns(-fraction, -(1 - fraction));
                Ui.Place(grid, Map(rows, first, split, aspect * fraction, showRest), 0);
                Ui.Place(grid, Map(rows, first + split, count - split, aspect * (1 - fraction), showRest), 1);
                return grid;
            }
            var column = new Grid();
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(fraction, GridUnitType.Star) });
            column.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1 - fraction, GridUnitType.Star) });
            column.Children.Add(Map(rows, first, split, aspect / fraction, showRest));
            var lower = Map(rows, first + split, count - split, aspect / (1 - fraction), showRest);
            Grid.SetRow(lower, 1);
            column.Children.Add(lower);
            return column;
        }

        private string DisplayLabel(SpaceRow row) { return row.Label == "" ? L.T("No extension") : row.Label; }

        private void Explore(SpaceRow row)
        {
            if (row.Node == null) Browse(currentFolder, 2, row.Label);
            else if (row.Node.Folder) Browse(row.Node, 0, null);
            else { selectedFile = row.Node; spaceNotice = null; Render(true); }
        }

        private void FilePreview()
        {
            var file = selectedFile;
            var preview = file.Folder ? RecycleCandidate.Folder(file,protection) : RecycleCandidate.From(file, protection,filters.Installers && spaceMode==3);
            var close = Ui.Button(L.T("Close"), delegate { selectedFile = null; Render(false); }, "", false, true);
            var title = Ui.Pair(Ui.Text(file.Name, 17, Ui.White, true), close);
            var removeFile = Ui.Button(L.T("Move to Recycle Bin"), delegate
            {
                if (preview == null || working || selectedFile != file) return;
                if (!Confirm(L.T("Move to Recycle Bin"), preview.PathName + "\n\n" + Format.Size(preview.Size) +
                    (file.Folder ? "\n"+L.F("Move this folder and its {0} files to the Recycle Bin?",file.FileCount) : " " + L.T("· Move this file to the Recycle Bin?\\nSpace is reclaimed when the bin is emptied.")))) return;
                working = true;
                bool moved = false;
                try { moved = preview.Recycle(new WindowInteropHelper(Window).Handle); }
                catch (Exception) { moved = false; }
                finally { working = false; }
                if (!moved)
                {
                    spaceNotice = L.T("Move unconfirmed. The file may have changed or be in use. Check the location and scan again.");
                    selectedFile = null;
                    Render(true);
                    return;
                }
                basket.Remove(file);if(!file.Folder) Journal.Add(1,1,preview.Size);
                if(file.Folder){
                    Journal.Add(6,1,preview.Size);InvalidateCare();duplicateResult=null;viewedGroup=null;
                    string root=space.Root.FullPath;
                    InvalidateMap();
                    ReadSpace(root,null,0,null,L.T("Folder moved to the Recycle Bin."));
                    return;
                }
                file.RemoveFile();
                InvalidateCare();
                duplicateResult = null;
                viewedGroup = null;
                selectedFile = null;
                Browse(currentFolder, spaceMode, extension, L.T("File moved to the Recycle Bin. You can restore it in Windows."));
            }, "\uE74D");
            removeFile.IsEnabled = preview != null;
            var show = Ui.Button(file.Folder?L.T("Open folder"):L.T("Show in folder"), delegate { if(file.Folder)Browse(file,0,null);else Reveal(file.FullPath); }, "\uE8B7");
            var detail = Ui.Stack(title, Ui.Paragraph(file.FullPath, 13), Ui.Space(Ui.Text(Format.Size(file.Bytes) + "   •   " +
                (file.Folder?file.FileCount+" "+L.T("files"):file.Modified.ToLocalTime().ToString("dd.MM.yyyy HH:mm")), 14, Ui.Mint), 0, 8),
                Ui.Space(Ui.Inline(show, Ui.Space(removeFile, 8)), 0, 15));
            if (preview == null) detail.Children.Add(Ui.Space(Ui.Paragraph(RecycleCandidate.BlockReason(file,protection), 13, Ui.Amber), 0, 10));
            content.Children.Add(Ui.Space(Ui.Box(detail), 0, 0, 0, 13));
        }

        private void Reveal(string path)
        {
                try
                {
                    if (!File.Exists(path)) { Tell(L.T("The file is no longer here.")); return; }
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                        "/select,\"" + path + "\"") { UseShellExecute = false });
                }
                catch (Exception) { Tell(L.T("Unable to open this location.")); }
        }

        private void ChooseFolder()
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = L.T("Select a local folder"), ShowNewFolderButton = false })
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) LoadSpace(dialog.SelectedPath);
        }

        private void LoadSpace(string path) { filters=new FileFilter(); ReadSpace(path, null, 0, null, null); }
        private void Browse(SpaceNode folder, int mode, string type, string notice = null)
        {
            if (folder != null) ReadSpace(null, folder, mode, type, notice);
        }

        private async void ReadSpace(string path, SpaceNode folder, int mode, string type, string notice)
        {
            if (indexing != null || closing) return;
            indexing = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token);
            var source = indexing;
            var token = source.Token;
            spaceNotice = null;
            progressText = path ?? folder.FullPath;
            Render(true);
            try
            {
                var snapshot = space;
                if (path != null)
                {
                    Action<int,long> report = (files, size) => Window.Dispatcher.InvokeAsync(delegate
                    {
                        if (indexing != source || closing) return;
                        progressText = files.ToString("N0", Format.Tr) + (" " + L.T("files   •") + "   ") + Format.Size(size);
                        if (page == 6 && progressLabel != null) progressLabel.Text = progressText;
                    });
                    snapshot = await Task.Run(() => SpaceIndex.Read(path, token, report), token);
                    folder = snapshot.Root;
                }
                var criteria=filters;
                var view = await Task.Run(() => mode==4 ? new List<SpaceRow>() : mode==3?criteria.Find(folder,token):SpaceRow.Query(folder, mode, type, token), token);
                token.ThrowIfCancellationRequested();
                if(path!=null){
                    lastMap=space!=null && !space.Limited && currentFolder!=null ? FolderBasis.Take(currentFolder,mapStamp,space.Skipped):null;
                    mapStamp=DateTime.UtcNow; basket.Clear();
                }
                reviewing=false;
                space = snapshot;
                currentFolder = folder;
                selectedFile = null;
                entries = view;
                extension = type;
                spaceMode = mode;
                spacePage = 0;
                spaceNotice = notice;
            }
            catch (OperationCanceledException) { spaceNotice = L.T("Scan cancelled."); }
            catch (Exception) { spaceNotice = L.T("Cannot read this location. Select another drive or folder."); }
            finally
            {
                source.Dispose();
                indexing = null;
                if (!closing && page == 6) Render(true);
            }
        }
    }
}
