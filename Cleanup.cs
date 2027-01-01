using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Nabiz
{
    internal class CleanItem
    {
        public string Path;
        public int Kind;
        public long Size, Modified, Created;
        public ulong FileId;
        public uint Volume;
        public bool Selected;
        public BrowserCache Browser;
        public ProtectedFolders Rules;
    }

    internal class Scan
    {
        public readonly List<CleanItem> Files = new List<CleanItem>();
        public int Skipped;
        public bool Limited;
    }

    internal static class Cleanup
    {
        public static string[] Labels { get { return new[] { L.T("Temporary files"), L.T("Old logs"), L.T("Crash dumps") }; } }
        public static readonly int[] Days = { 7, 14, 30 };
        public static readonly string[] Suffix = { ".tmp", ".log", ".dmp" };
        private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        private static readonly string[] Roots = { Path.Combine(Local, "Temp"), Path.Combine(Local, "CrashDumps") };
        private const FileAttributes Unsafe = FileAttributes.ReparsePoint | FileAttributes.ReadOnly | FileAttributes.Hidden |
            FileAttributes.System | FileAttributes.Offline | FileAttributes.Encrypted;
        private const uint OpenExisting = 3, OpenReparsePoint = 0x00200000, ReadAttributes = 0x80, DeleteAccess = 0x10000;
        [StructLayout(LayoutKind.Sequential)]
        private struct FileDetails
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Modified;
            public uint Volume, SizeHigh, SizeLow, Links, IdHigh, IdLow;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle handle, StringBuilder path, uint size, uint flags);
        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileDetails info);
        [DllImport("kernel32.dll")]
        private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref byte value, uint size);

        private static long Stamp(System.Runtime.InteropServices.ComTypes.FILETIME time)
        {
            return ((long)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime;
        }

        private static int Classify(string path, BrowserCache browser)
        {
            if (string.IsNullOrEmpty(Local) || string.IsNullOrEmpty(path) || path.Length >= 260) return -1;
            if (path.IndexOf(':', 2) >= 0 || Path.GetFullPath(path) != path) return -1;
            if (browser != null) return browser.Classify(path);
            for (int i = 0; i < Suffix.Length; i++)
            {
                string root = Roots[i == 2 ? 1 : 0];
                if (path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) &&
                    path.EndsWith(Suffix[i], StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }

        private static CleanItem Inspect(string path, SafeFileHandle handle, BrowserCache browser, ProtectedFolders rules)
        {
            if (rules != null && rules.Covers(path)) return null;
            int kind = Classify(path, browser);
            if (kind < 0 || handle.IsInvalid) return null;
            var final = new StringBuilder(1024);
            uint len = GetFinalPathNameByHandle(handle, final, (uint)final.Capacity, 0);
            if (len == 0 || len >= final.Capacity || !string.Equals(final.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase)) return null;
            FileDetails data;
            if (!GetFileInformationByHandle(handle, out data) || data.Links != 1 ||
                ((FileAttributes)data.Attributes & (Unsafe | FileAttributes.Directory)) != 0) return null;
            long cutoff = DateTime.UtcNow.AddDays(-(browser == null ? Days[kind] : browser.Days)).ToFileTimeUtc();
            long size = ((long)data.SizeHigh << 32) | data.SizeLow;
            if (Stamp(data.Modified) >= cutoff || Stamp(data.Created) >= cutoff || size <= 0) return null;
            return new CleanItem { Path = path, Kind = kind, Browser = browser, Rules = rules, Size = size, Volume = data.Volume,
                FileId = ((ulong)data.IdHigh << 32) | data.IdLow, Modified = Stamp(data.Modified), Created = Stamp(data.Created) };
        }

        public static Scan Find(ProtectedFolders rules = null, BrowserCache browser = null, System.Threading.CancellationToken token = default(System.Threading.CancellationToken))
        {
            token.ThrowIfCancellationRequested();
            var result = new Scan();
            if (string.IsNullOrEmpty(Local)) return result;
            var pending = new Stack<string>(browser == null ? Roots.Where(Directory.Exists) : browser.Folders);
            int visited = 0;
            while (pending.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                string current = pending.Pop();
                try
                {
                    if (rules != null && rules.Covers(current)) continue;
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) { result.Skipped++; continue; }
                    foreach (FileSystemInfo file in new DirectoryInfo(current).EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        if (++visited > 150000 || result.Files.Count >= 20000) { result.Limited = true; return result; }
                        try
                        {
                            if ((file.Attributes & Unsafe) != 0 || file.FullName.Length >= 260) continue;
                            if ((file.Attributes & FileAttributes.Directory) != 0) { if (browser == null) pending.Push(file.FullName); continue; }
                            int kind = Classify(file.FullName, browser);
                            if (kind < 0 || file.LastWriteTimeUtc >= DateTime.UtcNow.AddDays(-(browser == null ? Days[kind] : browser.Days))) continue;
                            using (var handle = CreateFile(file.FullName, ReadAttributes, 7, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
                            {
                                if (handle.IsInvalid) { result.Skipped++; continue; }
                                var candidate = Inspect(file.FullName, handle, browser, rules);
                                if (candidate != null) result.Files.Add(candidate);
                            }
                        }
                        catch (UnauthorizedAccessException) { result.Skipped++; }
                        catch (IOException) { result.Skipped++; }
                    }
                }
                catch (IOException) { result.Skipped++; }
                catch (UnauthorizedAccessException) { result.Skipped++; }
            }
            result.Files.Sort((a, b) => b.Size.CompareTo(a.Size));
            return result;
        }

        // Re-open exclusively and verify identity on the very handle used for the disposition.
        public static bool DeleteSelected(CleanItem candidate)
        {
            if (!candidate.Selected || Classify(candidate.Path, candidate.Browser) != candidate.Kind || candidate.Kind < 0) return false;
            if (candidate.Browser != null && !candidate.Browser.Closed(candidate.Kind)) return false;
            using (var handle = CreateFile(candidate.Path, ReadAttributes | DeleteAccess, 0, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero))
            {
                var current = Inspect(candidate.Path, handle, candidate.Browser, candidate.Rules);
                if (current == null || current.Volume != candidate.Volume || current.FileId != candidate.FileId ||
                    current.Modified != candidate.Modified || current.Created != candidate.Created || current.Size != candidate.Size) return false;
                byte remove = 1;
                return SetFileInformationByHandle(handle, 4, ref remove, 1);
            }
        }
    }
}
