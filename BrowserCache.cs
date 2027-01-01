using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Nabiz
{
    internal sealed class BrowserCache
    {
        public static readonly string[] Names = { "Chrome", "Edge", "Brave" };
        private static readonly string[] Processes = { "chrome", "msedge", "brave" };
        private static readonly string[] Locations = { @"Google\Chrome\User Data", @"Microsoft\Edge\User Data", @"BraveSoftware\Brave-Browser\User Data" };
        private static readonly Regex Entry = new Regex(@"\A[0-9a-f]{16}_[01s]\z", RegexOptions.CultureInvariant);
        public readonly int Days;
        public readonly bool[] Open = new bool[3], Present = new bool[3];
        private readonly Dictionary<string,int> allowed = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        private readonly Func<string,bool> running;

        public BrowserCache(int days) : this(days, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), IsRunning) { }

        internal BrowserCache(int days, string local, Func<string,bool> processCheck)
        {
            if (days != 7 && days != 14 && days != 30) throw new ArgumentOutOfRangeException("days");
            Days = days;
            running = processCheck;
            if (string.IsNullOrEmpty(local)) return;
            for (int i = 0; i < Names.Length; i++)
            {
                string root = Path.Combine(local, Locations[i]);
                if (!Directory.Exists(root)) continue;
                Present[i] = true;
                Open[i] = running(Processes[i]);
                if (Open[i]) continue;
                try
                {
                    if (!Ordinary(root, local)) continue;
                    foreach (var profile in new DirectoryInfo(root).EnumerateDirectories())
                    {
                        if (profile.Name != "Default" && !Regex.IsMatch(profile.Name, @"\AProfile [0-9]+\z")) continue;
                        foreach (string format in new[] { "js", "wasm" })
                        {
                            string cache = Path.Combine(profile.FullName, "Code Cache", format);
                            if (Directory.Exists(cache) && Ordinary(cache, root)) allowed[cache] = i;
                        }
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static bool Ordinary(string path, string stop)
        {
            for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
            {
                if ((dir.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) return false;
                if (string.Equals(dir.FullName, stop, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool IsRunning(string name)
        {
            try
            {
                var list = Process.GetProcessesByName(name);
                foreach (var process in list) process.Dispose();
                return list.Length != 0;
            }
            catch (Exception) { return true; }
        }

        public IEnumerable<string> Folders { get { return allowed.Keys; } }
        public bool Closed(int kind) { return !running(Processes[kind]); }

        public int Classify(string path)
        {
            int kind;
            return allowed.TryGetValue(Path.GetDirectoryName(path), out kind) && Entry.IsMatch(Path.GetFileName(path)) ? kind : -1;
        }
    }
}
