using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Nabiz
{
    internal sealed partial class RecycleCandidate
    {
        public readonly string PathName;
        public readonly long Size;
        private readonly DateTime modified;
        private readonly uint volume;
        private readonly ulong id;
        private ProtectedFolders protection;
        private bool installer;
        internal FileStream OpenVerified()
        {
            if (protection != null && protection.Covers(PathName)) throw new IOException();
            var stream = new FileStream(PathName, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
            try
            {
                var found = InspectHandle(stream.SafeFileHandle, PathName, Size, modified);
                if (found == null || found.volume != volume || found.id != id) throw new IOException();
                return stream;
            }
            catch { stream.Dispose(); throw; }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Info
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Creation, Access, Modified;
            public uint Volume, High, Low, Links, IdHigh, IdLow;
        }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
        private static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint capacity, uint flags);
        [DllImport("kernel32.dll")]
        private static extern bool GetFileInformationByHandle(SafeFileHandle file, out Info info);

        private RecycleCandidate(string path, long size, DateTime time, Info info)
        {
            PathName = path;
            Size = size;
            modified = time;
            volume = info.Volume;
            id = ((ulong)info.IdHigh << 32) | info.IdLow;
        }

        private static bool IsInside(string path, string root)
        {
            return !string.IsNullOrEmpty(root) && path.StartsWith(root.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        private static bool Allowed(string path,bool setup)
        {
            if (string.IsNullOrEmpty(path) || path.Length >= 260 || path.Length < 4 || path[1] != ':' ||
                path[2] != '\\' || path.IndexOf(':', 2) >= 0 || Path.GetFullPath(path) != path) return false;
            var drive = new DriveInfo(Path.GetPathRoot(path));
            if (drive.DriveType != DriveType.Fixed || drive.DriveFormat != "NTFS") return false;
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string system = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (IsInside(path, Path.GetPathRoot(system)) && !IsInside(path, profile)) return false;
            string[] parts = path.Substring(3).Split('\\');
            foreach (var part in parts)
            {
                if (part.StartsWith(".") || part.StartsWith("$") || part.EndsWith(".") || part.EndsWith(" ")) return false;
                switch (part.ToUpperInvariant())
                {
                    case "APPDATA": case "WINDOWS": case "PROGRAM FILES": case "PROGRAM FILES (X86)":
                    case "PROGRAMDATA": case "WINDOWSAPPS": case "SYSTEM VOLUME INFORMATION":
                    case "STEAMAPPS": case "XBOXGAMES": case "RECOVERY": case "BOOT": return false;
                }
            }
            switch (Path.GetExtension(path).ToUpperInvariant())
            {
                case ".EXE": if(!setup || !FileFilter.SetupFile(Path.GetFileName(path)))return false; break;
                case ".SYS": case ".DLL": case ".EFI": case ".DRV": case ".OCX":
                case ".VHD": case ".VHDX": case ".LNK": case ".INI": case ".REG": return false;
            }
            for (var parent = new DirectoryInfo(Path.GetDirectoryName(path)); parent != null && parent.Parent != null; parent = parent.Parent)
                if ((parent.Attributes & (FileAttributes.System | FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) return false;
            return true;
        }

        private static RecycleCandidate Inspect(string path, long expectedSize, DateTime expectedTime,bool setup=false)
        {
            try
            {
                if (!Allowed(path,setup) || (setup && expectedTime>DateTime.UtcNow.AddDays(-30))) return null;
                const uint readAttributesAndDelete = 0x10080;
                using (var file = CreateFile(path, readAttributesAndDelete, 0, IntPtr.Zero, 3, 0x00200000, IntPtr.Zero))
                {
                    return InspectHandle(file, path, expectedSize, expectedTime);
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
        }

        private static RecycleCandidate InspectHandle(SafeFileHandle file, string path, long expectedSize, DateTime expectedTime)
        {
            Info info;
            if (file.IsInvalid || !GetFileInformationByHandle(file, out info) || info.Links != 1) return null;
            const FileAttributes reject = FileAttributes.ReadOnly | FileAttributes.System | FileAttributes.Hidden |
                FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.Encrypted;
            if (((FileAttributes)info.Attributes & reject) != 0) return null;
            var real = new StringBuilder(512);
            uint length = GetFinalPathNameByHandle(file, real, (uint)real.Capacity, 0);
            if (length == 0 || length >= real.Capacity || !String.Equals(real.ToString(), @"\\?\" + path, StringComparison.OrdinalIgnoreCase)) return null;
            long size = ((long)info.High << 32) | info.Low;
            long time = ((long)info.Modified.dwHighDateTime << 32) | (uint)info.Modified.dwLowDateTime;
            if (size != expectedSize || time != expectedTime.ToFileTimeUtc()) return null;
            return new RecycleCandidate(path, size, expectedTime, info);
        }

        public static RecycleCandidate From(SpaceNode entry, ProtectedFolders rules = null,bool setup=false)
        {
            // SpaceNode registers with its parent on construction. Avoid searching
            // the same large directory once per candidate during duplicate scans.
            if (entry == null || entry.Folder || entry.Parent == null || entry.Removed) return null;
            string path = entry.FullPath;
            if (rules != null && rules.Covers(path)) return null;
            var found = Inspect(path, entry.Bytes, entry.Modified,setup);
            if(found!=null) found.installer=setup;
            if (found != null) found.protection = rules;
            return found;
        }

        internal bool Current()
        {
            if (protection != null && protection.Covers(PathName)) return false;
            if(directory!=null)return TreeUnchanged();
            var value = Inspect(PathName, Size, modified,installer);
            return value != null && value.id == id && value.volume == volume;
        }

        public bool Recycle(IntPtr owner)
        {
            if (!Current()) return false;
            return RecycleShell.Send(this, owner);
        }
    }

    // Windows Shell recycle operation. The progress sink vetoes any non-recycle transfer.
    internal static class RecycleShell
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        private static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler();
            void GetParent();
            void GetDisplayName(uint format, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            void Advise();
            void Unadvise();
            void SetOperationFlags(uint flags);
            void SetProgressMessage();
            void SetProgressDialog();
            void SetProperties();
            void SetOwnerWindow(IntPtr window);
            void ApplyPropertiesToItem();
            void ApplyPropertiesToItems();
            void RenameItem();
            void RenameItems();
            void MoveItem();
            void MoveItems();
            void CopyItem();
            void CopyItems();
            void DeleteItem(IShellItem source, ISink sink);
            void DeleteItems();
            void NewItem();
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }

        [ComVisible(true), Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISink
        {
            [PreserveSig] int StartOperations();
            [PreserveSig] int FinishOperations(int result);
            [PreserveSig] int PreRenameItem(uint flags, IntPtr file, IntPtr name);
            [PreserveSig] int PostRenameItem(uint flags, IntPtr file, IntPtr name, int result, IntPtr dest);
            [PreserveSig] int PreMoveItem(uint flags, IntPtr file, IntPtr dest, IntPtr name);
            [PreserveSig] int PostMoveItem(uint flags, IntPtr file, IntPtr dest, IntPtr name, int result, IntPtr target);
            [PreserveSig] int PreCopyItem(uint flags, IntPtr file, IntPtr dest, IntPtr name);
            [PreserveSig] int PostCopyItem(uint flags, IntPtr file, IntPtr dest, IntPtr name, int result, IntPtr target);
            [PreserveSig] int PreDeleteItem(uint flags, IShellItem file);
            [PreserveSig] int PostDeleteItem(uint flags, IntPtr file, int result, IntPtr newItem);
            [PreserveSig] int PreNewItem(uint flags, IntPtr folder, IntPtr name);
            [PreserveSig] int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr newItem);
            [PreserveSig] int UpdateProgress(uint total, uint complete);
            [PreserveSig] int ResetTimer();
            [PreserveSig] int PauseTimer();
            [PreserveSig] int ResumeTimer();
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        private sealed class Guard : ISink
        {
            private const int Cancel = unchecked((int)0x800704C7);
            public RecycleCandidate Expected;
            public bool Done;
            public int PreDeleteItem(uint flags, IShellItem file)
            {
                try
                {
                    if ((flags & 0x80) == 0) return Cancel;
                    string path;
                    file.GetDisplayName(0x80058000, out path);
                    return string.Equals(Expected.PathName, path, StringComparison.OrdinalIgnoreCase) && Expected.Current() ? 0 : Cancel;
                }
                catch (Exception) { return Cancel; }
            }
            public int PostDeleteItem(uint flags, IntPtr file, int result, IntPtr newItem)
            {
                Done = result >= 0 && newItem != IntPtr.Zero;
                return 0;
            }
            public int StartOperations() { return 0; }
            public int FinishOperations(int result) { return 0; }
            public int PreRenameItem(uint flags, IntPtr file, IntPtr name) { return Cancel; }
            public int PostRenameItem(uint flags, IntPtr file, IntPtr name, int result, IntPtr dest) { return 0; }
            public int PreMoveItem(uint flags, IntPtr file, IntPtr dest, IntPtr name) { return Cancel; }
            public int PostMoveItem(uint flags, IntPtr file, IntPtr dest, IntPtr name, int result, IntPtr target) { return 0; }
            public int PreCopyItem(uint flags, IntPtr file, IntPtr dest, IntPtr name) { return Cancel; }
            public int PostCopyItem(uint flags, IntPtr file, IntPtr dest, IntPtr name, int result, IntPtr target) { return 0; }
            public int PreNewItem(uint flags, IntPtr folder, IntPtr name) { return Cancel; }
            public int PostNewItem(uint flags, IntPtr folder, IntPtr name, IntPtr template, uint attributes, int result, IntPtr newItem) { return 0; }
            public int UpdateProgress(uint total, uint complete) { return 0; }
            public int ResetTimer() { return 0; }
            public int PauseTimer() { return 0; }
            public int ResumeTimer() { return 0; }
        }

        internal static bool Send(RecycleCandidate file, IntPtr owner)
        {
            IShellItem item = null;
            IFileOperation operation = null;
            try
            {
                Guid shellItem = typeof(IShellItem).GUID;
                SHCreateItemFromParsingName(file.PathName, IntPtr.Zero, ref shellItem, out item);
                Type type = Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"));
                operation = (IFileOperation)Activator.CreateInstance(type);
                const uint recycle = 0x80000, undo = 0x40, warnPermanent = 0x4000, noLinkedFiles = 0x2000;
                const uint noProgress = 4, noRepeatConfirm = 0x10, noErrors = 0x400, failEarly = 0x100000;
                operation.SetOperationFlags(recycle | undo | warnPermanent | noLinkedFiles | noProgress | noRepeatConfirm | noErrors | failEarly);
                if (owner != IntPtr.Zero) operation.SetOwnerWindow(owner);
                var guard = new Guard { Expected = file };
                operation.DeleteItem(item, guard);
                operation.PerformOperations();
                bool aborted;
                operation.GetAnyOperationsAborted(out aborted);
                return !aborted && guard.Done && !File.Exists(file.PathName) && !Directory.Exists(file.PathName);
            }
            catch (COMException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally
            {
                if (item != null) Marshal.ReleaseComObject(item);
                if (operation != null) Marshal.ReleaseComObject(operation);
            }
        }
    }
}
