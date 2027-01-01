using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Nabiz
{
    internal sealed class SpaceNode
    {
        public readonly string Name;
        public readonly SpaceNode Parent;
        public readonly List<SpaceNode> Children;
        public long Bytes;
        public readonly DateTime Modified;
        public int FileCount;
        public bool Folder { get { return Children != null; } }
        public bool Removed { get; private set; }
        public string FullPath
        {
            get
            {
                var parts = new Stack<string>();
                for (var node = this; node != null; node = node.Parent) parts.Push(node.Name);
                return Path.Combine(parts.ToArray());
            }
        }

        public SpaceNode(SpaceNode parent, string name, bool folder, long bytes, DateTime modified)
        {
            Parent = parent;
            Name = name;
            Bytes = bytes;
            Modified = modified;
            if (folder) Children = new List<SpaceNode>();
            else FileCount = 1;
            if (parent != null) parent.Children.Add(this);
        }

        public string Extension
        {
            get
            {
                int dot = Name.LastIndexOf('.');
                if (dot <= 0 || dot == Name.Length - 1) return "";
                return Name.Substring(dot).ToLowerInvariant();
            }
        }

        public IEnumerable<SpaceNode> Files()
        {
            var pending = new Stack<SpaceNode>();
            pending.Push(this);
            while (pending.Count > 0)
            {
                var folder = pending.Pop();
                foreach (var node in folder.Children)
                {
                    if (node.Folder) pending.Push(node);
                    else yield return node;
                }
            }
        }

        public void RemoveFile()
        {
            if (Folder || Parent == null || !Parent.Children.Remove(this)) return;
            Removed = true;
            for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent)
            {
                ancestor.Bytes -= Bytes;
                ancestor.FileCount--;
                if (ancestor.Parent != null) ancestor.Parent.Children.Sort((a,b) => b.Bytes.CompareTo(a.Bytes));
            }
        }
    }

    internal sealed class SpaceIndex
    {
        public SpaceNode Root;
        public int Skipped, Folders;
        public bool Limited;
        private const FileAttributes Skip = FileAttributes.ReparsePoint | FileAttributes.Offline;

        public static SpaceIndex Read(string path, CancellationToken cancel, Action<int, long> progress, int maxItems = 1200000, ProtectedFolders rules = null)
        {
            cancel.ThrowIfCancellationRequested();
            var start = new DirectoryInfo(Path.GetFullPath(path));
            if (rules != null && rules.Covers(start.FullName)) throw new IOException();
            if (!start.Exists || new DriveInfo(start.Root.FullName).DriveType != DriveType.Fixed)
                throw new IOException(L.T("Choose an accessible local drive or folder."));
            for (var dir = start; dir != null; dir = dir.Parent)
                if ((dir.Attributes & Skip) != 0 || Excluded(dir.Name)) throw new IOException(L.T("Cannot scan links, offline folders or protected locations."));
            var result = new SpaceIndex { Root = new SpaceNode(null, start.FullName, true, 0, DateTime.MinValue) };
            var directories = new List<SpaceNode> { result.Root };
            int count = 0;
            long total = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < directories.Count && !result.Limited; i++)
            {
                cancel.ThrowIfCancellationRequested();
                var folder = directories[i];
                try
                {
                    var here = new DirectoryInfo(folder.FullPath);
                    if ((here.Attributes & Skip) != 0) { result.Skipped++; continue; }
                    foreach (var entry in here.EnumerateFileSystemInfos())
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (count + directories.Count >= maxItems) { result.Limited = true; break; }
                        try
                        {
                            if ((entry.Attributes & Skip) != 0 || Excluded(entry.Name) || (rules != null && rules.Covers(entry.FullName))) { result.Skipped++; continue; }
                            bool sub = (entry.Attributes & FileAttributes.Directory) != 0;
                            if (sub)
                                directories.Add(new SpaceNode(folder, entry.Name, true, 0, DateTime.MinValue));
                            else
                            {
                                long size = ((FileInfo)entry).Length;
                                new SpaceNode(folder, entry.Name, false, size, entry.LastWriteTimeUtc);
                                folder.Bytes += size;
                                folder.FileCount++;
                                total += size;
                                count++;
                            }
                            if (progress != null && clock.ElapsedMilliseconds > 250)
                            {
                                progress(count, total);
                                clock.Restart();
                            }
                        }
                        catch (IOException) { result.Skipped++; }
                        catch (UnauthorizedAccessException) { result.Skipped++; }
                    }
                }
                catch (IOException) { result.Skipped++; }
                catch (UnauthorizedAccessException) { result.Skipped++; }
            }
            for (int i = directories.Count - 1; i >= 0; i--)
            {
                cancel.ThrowIfCancellationRequested();
                var node = directories[i];
                node.Children.Sort((a,b) => b.Bytes.CompareTo(a.Bytes));
                if (node.Parent == null) continue;
                node.Parent.Bytes += node.Bytes;
                node.Parent.FileCount += node.FileCount;
            }
            result.Folders = directories.Count - 1;
            return result;
        }

        private static bool Excluded(string name)
        {
            return name.Equals("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class SpaceRow
    {
        public SpaceNode Node;
        public string Label;
        public long Bytes;
        public int Count;
        public SpaceRow(SpaceNode node)
        {
            Node = node;
            Label = node.Name;
            Bytes = node.Bytes;
            Count = node.FileCount;
        }
        public SpaceRow(string type) { Label = type; }

        public static List<SpaceRow> Query(SpaceNode folder, int mode, string type, CancellationToken token)
        {
            var rows = new List<SpaceRow>();
            if (mode == 0)
            {
                foreach (var child in folder.Children)
                {
                    token.ThrowIfCancellationRequested();
                    rows.Add(new SpaceRow(child));
                }
                return rows;
            }
            if (mode == 2 && type == null)
            {
                var totals = new Dictionary<string,SpaceRow>(StringComparer.OrdinalIgnoreCase);
                foreach (var node in folder.Files())
                {
                    token.ThrowIfCancellationRequested();
                    SpaceRow row;
                    string key = node.Extension;
                    if (!totals.TryGetValue(key, out row)) totals[key] = row = new SpaceRow(key);
                    row.Bytes += node.Bytes;
                    row.Count++;
                }
                return totals.Values.OrderByDescending(row => row.Bytes).ToList();
            }
            foreach (var file in folder.Files())
            {
                token.ThrowIfCancellationRequested();
                if (type != null && type != file.Extension) continue;
                if (rows.Count == 100 && file.Bytes <= rows[99].Bytes) continue;
                int at = rows.FindIndex(row => row.Bytes < file.Bytes);
                if (at < 0) at = rows.Count;
                rows.Insert(at, new SpaceRow(file));
                if (rows.Count > 100) rows.RemoveAt(100);
            }
            return rows;
        }
    }
}
