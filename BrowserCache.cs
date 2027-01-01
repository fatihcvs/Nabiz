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
        internal readonly bool Smart;
        internal static string[] SmartLabels { get {return new[]{"Windows · DirectX","Visual Studio Code","Discord"};}}
        private static readonly string[] editors={"","Code","Discord"};

        public static BrowserCache Desktop()
        {
            return new BrowserCache(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),IsRunning);
        }
        internal BrowserCache(string local,string roaming,Func<string,bool> processCheck)
        {
            Days=30;running=processCheck; Smart=true;
            for(int i=0;i<3;i++)
            {
                string root=i==0?local:roaming;
                if(string.IsNullOrEmpty(root))continue;
                string path=i==0?Path.Combine(root,"D3DSCache"):Path.Combine(root,editors[i],"Code Cache");
                try{
                    if(!Directory.Exists(path)||!Ordinary(path,root))continue;
                    Present[i]=true;
                    Open[i]=i>0 && running(editors[i]);
                    if(Open[i]) continue;
                    if(i==0){
                        allowed[path]=i;
                        foreach(var sub in new DirectoryInfo(path).EnumerateDirectories().Take(2048))
                            if(Regex.IsMatch(sub.Name,@"\A[a-fA-F0-9]{16}\z") && Ordinary(sub.FullName,root))allowed[sub.FullName]=i;
                        continue;
                    }
                    foreach(var format in new[]{"js","wasm"}){
                        var sub=Path.Combine(path,format);
                        if(Directory.Exists(sub)&&Ordinary(sub,root))allowed[sub]=i;
                    }
                } catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }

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
        public bool Closed(int kind) { return Smart ? kind==0 || !running(editors[kind]) : !running(Processes[kind]); }

        public int Classify(string path)
        {
            int kind;
            if(!allowed.TryGetValue(Path.GetDirectoryName(path),out kind))return -1;
            if(Smart && kind==0) return Regex.IsMatch(Path.GetFileName(path),@"\A(?:[\w.-]+\.(?:cache|bin)|[a-f0-9-]{36}(?:_[a-z0-9_&-]+)?\.dxcache)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)?0:-1;
            return Entry.IsMatch(Path.GetFileName(path)) ? kind : -1;
        }
    }
}
