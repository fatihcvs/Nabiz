using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

namespace Nabiz
{
    internal static class DiskTests
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern bool CreateHardLink(string link, string source, IntPtr security);
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
            Console.WriteLine("OK disk " + message);
        }

        public static void Run(MainWindow ui)
        {
            string root = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, "Nabiz-Test-" + Guid.NewGuid().ToString("N"))).FullName;
            string sub = Directory.CreateDirectory(Path.Combine(root, "Çekimler")).FullName;
            var files = new List<string>();
            Action<string, int> create = delegate(string name, int size)
            {
                string path = Path.Combine(root, name);
                using (var output = new FileStream(path, FileMode.CreateNew)) output.SetLength(size);
                files.Add(path);
            };
            try
            {
                create(@"Çekimler\örnek.mp4", 6000000);
                create(@"Çekimler\kısa.mp4", 300000);
                create("arsiv.zip", 3200000);
                create("kapak.png", 500000);
                create("bilgi.txt", 150000);
                create("oku", 50000);
                create("korunan.sys", 1);
                var index = SpaceIndex.Read(root, CancellationToken.None, null);
                Check(index.Root.Bytes == 10200001 && index.Root.FileCount == 7 && index.Folders == 1, "recursive total and file count");
                var types = SpaceRow.Query(index.Root, 2, null, CancellationToken.None);
                Check(types[0].Label == ".mp4" && types[0].Bytes == 6300000 && types[0].Count == 2 && types.Any(t => t.Label == ""), "extension view");
                Check(SpaceRow.Query(index.Root, 1, null, CancellationToken.None).First().Node.Name == "örnek.mp4", "largest nested file");
                Check(SpaceRow.Query(index.Root, 2, ".mp4", CancellationToken.None).Count == 2, "type filter");
                Check(SpaceIndex.Read(root, CancellationToken.None, null, 3).Limited, "partial scan is marked");
                bool canceled = false;
                try { SpaceIndex.Read(root, new CancellationToken(true), null); } catch (OperationCanceledException) { canceled = true; }
                Check(canceled, "cancel");
                if (ui != null) ui.VerifyDisk(index);
                Check(RecycleCandidate.From(index.Root.Children.First()) == null, "folder blocked");
                Check(RecycleCandidate.From(index.Root.Files().First(n => n.Name == "korunan.sys")) == null, "protected suffix blocked");
                var target = index.Root.Files().First(n => n.Name == "kapak.png");
                var candidate = RecycleCandidate.From(target);
                Check(candidate != null && candidate.Current(), "ordinary file accepted");
                using (var opened = new FileStream(target.FullPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Check(!candidate.Current(), "locked file blocked");
                File.AppendAllText(target.FullPath, "changed");
                Check(!candidate.Current() && RecycleCandidate.From(target) == null, "change after preview blocked");
                string alias = Path.Combine(root,"alias.png");
                Check(CreateHardLink(alias, target.FullPath, IntPtr.Zero), "create test hard link");
                files.Add(alias);
                var linked = SpaceIndex.Read(root, CancellationToken.None, null);
                Check(RecycleCandidate.From(linked.Root.Files().Single(n => n.Name == "alias.png")) == null, "hard link blocked");
                File.Delete(alias);
                var many = new SpaceNode(null, "test", true, 0, DateTime.MinValue);
                for (int i = 0; i < 100000; i++) new SpaceNode(many, "f" + i + ".dat", false, i, DateTime.MinValue);
                var aggregate = SpaceRow.Query(many, 2, null, CancellationToken.None).Single();
                Check(aggregate.Count == 100000 && aggregate.Bytes == 4999950000L, "100000 entries and 64-bit total");
                Check(SpaceRow.Query(many, 1, null, CancellationToken.None).Last().Bytes == 99900, "top 100 on 100000 records");
                for (int i = 0; i < 135; i++) create("sample-" + i + ".bin", i);
                var larger = SpaceIndex.Read(root, CancellationToken.None, null);
                var top = SpaceRow.Query(larger.Root, 1, null, CancellationToken.None);
                Check(top.Count == 100 && top[0].Bytes == 6000000 && top[99].Bytes == 41, "top 100 and zero-byte files");
                string nonce = "NabizRecycle-" + Guid.NewGuid().ToString("N");
                create(nonce + ".txt", 97);
                var probeIndex = SpaceIndex.Read(root, CancellationToken.None, null);
                var probe = probeIndex.Root.Files().Single(n => n.Name == nonce + ".txt");
                var approved = RecycleCandidate.From(probe);
                Check(approved != null && approved.Recycle(IntPtr.Zero), "recycle disposable fixture");
                Check(!File.Exists(probe.FullPath) && !approved.Recycle(IntPtr.Zero), "repeat refused");
                long before = probeIndex.Root.Bytes;
                probe.RemoveFile();
                probe.RemoveFile();
                Check(probeIndex.Root.Bytes == before - 97, "total refreshed only once");
                RestoreProbe(probe.FullPath, nonce);
                Check(File.Exists(probe.FullPath) && new FileInfo(probe.FullPath).Length == 97, "restore only disposable fixture");
                Check(RecycleCandidate.From(probe) == null, "stale row refused after restore");
            }
            finally
            {
                foreach (var file in files) if (File.Exists(file)) File.Delete(file);
                if (!Directory.EnumerateFileSystemEntries(sub).Any()) Directory.Delete(sub);
                if (!Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root);
            }
        }

        internal static void RestoreProbe(string path, string nonce)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic bin = shell.NameSpace(10);
            foreach (dynamic entry in bin.Items())
            {
                string name = entry.Name;
                if (name != nonce && name != Path.GetFileName(path)) continue;
                string origin = entry.ExtendedProperty("System.Recycle.DeletedFrom");
                if (!string.Equals(origin, Path.GetDirectoryName(path), StringComparison.OrdinalIgnoreCase)) continue;
                entry.InvokeVerb("undelete");
                for (int i = 0; i < 50 && !File.Exists(path) && !Directory.Exists(path); i++) Thread.Sleep(100);
                return;
            }
        }
    }
}
