using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Nabiz
{
    internal sealed class DriverBackup
    {
        internal string Folder,Name,Version,Device,Stamp;
        internal int Files;
        internal long Bytes;
        internal DateTime Created;
        internal string Payload{get{return Path.Combine(Folder,"package");}}
        internal bool Matches(DriverRow row)
        {
            return row!=null && !string.IsNullOrWhiteSpace(row.Instance) && Device==DriverVault.Identity(row.Instance);
        }
    }

    internal static class DriverVault
    {
        internal static string Root{get{return Path.Combine(Preferences.DirectoryName,"DriverBackups");}}
        internal static bool Protects(string path)
        {
            try{
                var full=Path.GetFullPath(path).TrimEnd('\\')+"\\";
                return full.StartsWith(Path.GetFullPath(Root).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
            }catch(Exception){return true;}
        }
        internal static string Identity(string value)
        {
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(
                Encoding.UTF8.GetBytes(value.ToUpperInvariant()))).Replace("-","");
        }
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
        private static extern bool SetupGetInfDriverStoreLocationW(string name,IntPtr platform,string locale,
            StringBuilder path,uint size,out uint required);
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        private struct FileInfoTrust {internal uint Size;internal string Path;internal IntPtr Handle,Subject;}
        [StructLayout(LayoutKind.Sequential)]
        private struct TrustData {
            internal uint Size;internal IntPtr CallBack,Sip;
            internal uint UI,Revocation,Choice;internal IntPtr File;
            internal uint State;internal IntPtr StateData,Url;internal uint Flags,Context;internal IntPtr SignatureSettings;
        }
        [DllImport("wintrust.dll",ExactSpelling=true)]
        private static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref TrustData data);
        private static bool Signed(string catalog)
        {
            var action=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            var file=new FileInfoTrust{Size=(uint)Marshal.SizeOf(typeof(FileInfoTrust)),Path=catalog};
            var pointer=Marshal.AllocHGlobal((int)file.Size);
            try{
                Marshal.StructureToPtr(file,pointer,false);
                try{
                    var check=new TrustData{Size=(uint)Marshal.SizeOf(typeof(TrustData)),UI=2,Choice=1,File=pointer,Flags=0x1000};
                    return WinVerifyTrust(new IntPtr(-1),ref action,ref check)==0;
                }finally{Marshal.DestroyStructure(pointer,typeof(FileInfoTrust));}
            }finally{Marshal.FreeHGlobal(pointer);}
        }
        private static string Hash(string path)
        {
            using(var stream=File.OpenRead(path))
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
        }
        private static void Plain(string path)
        {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        }
        private static void PlainTree(string folder)
        {
            for(var dir=new DirectoryInfo(folder);dir!=null;dir=dir.Parent)Plain(dir.FullName);
        }
        private static List<FileInfo> Contents(string folder,bool store=false)
        {
            PlainTree(folder);
            var found=new List<FileInfo>();
            var pending=new Stack<string>();pending.Push(folder);
            int total=0;
            while(pending.Count>0){
                foreach(string entry in Directory.EnumerateFileSystemEntries(pending.Pop())){
                    if(++total>20000)throw new IOException();
                    Plain(entry);
                    if(Directory.Exists(entry))pending.Push(entry);
                    else if(!store || !entry.EndsWith(".pnf",StringComparison.OrdinalIgnoreCase))found.Add(new FileInfo(entry));
                }
            }
            return found.OrderBy(f=>f.FullName,StringComparer.OrdinalIgnoreCase).ToList();
        }
        private static string Stamp(string folder,List<FileInfo> entries)
        {
            if(!entries.Any(f=>f.Extension.Equals(".inf",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException();
            var catalogs=entries.Where(f=>f.Extension.Equals(".cat",StringComparison.OrdinalIgnoreCase)).ToArray();
            if(catalogs.Length==0 || !catalogs.All(f=>Signed(f.FullName)))throw new InvalidDataException();
            return Identity(string.Join("\n",entries.Select(f=>f.FullName.Substring(folder.Length)+"|"+Hash(f.FullName))));
        }
        internal static bool Enough(long free,long bytes){return bytes>0 && free>=(32L<<20) && free-(32L<<20)>=bytes;}
        internal static bool Unchanged(DriverRow snapshot,DriverRow live)
        {
            return DriverMatch.Exportable(snapshot) && DriverMatch.Exportable(live) &&
                string.Equals(snapshot.Instance,live.Instance,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(snapshot.Inf,live.Inf,StringComparison.OrdinalIgnoreCase) && snapshot.Version==live.Version;
        }
        internal static DriverBackup Export(DriverRow row)
        {
            if(!DriverMatch.Exportable(row) || !Unchanged(row,DriverMatch.Active(row.Instance)))throw new InvalidDataException();
            var file=new StringBuilder(2048);uint required;
            string published=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"INF",row.Inf);
            if(!SetupGetInfDriverStoreLocationW(published,IntPtr.Zero,null,file,(uint)file.Capacity,out required) ||
               Hash(published)!=Hash(file.ToString()))throw new InvalidDataException();
            var source=Path.GetDirectoryName(file.ToString());
            var originals=Contents(source,true);
            long size=originals.Sum(f=>f.Length);
            Directory.CreateDirectory(Preferences.DirectoryName);
            PlainTree(Preferences.DirectoryName);
            Directory.CreateDirectory(Root);
            PlainTree(Root);
            if(!Enough(new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace,size))throw new IOException("Space");
            string stamp=Stamp(source,originals);
            var backup=new DriverBackup{Folder=Path.Combine(Root,Guid.NewGuid().ToString("N")),Version=row.Version,
                Device=Identity(row.Instance),Name=row.Name,Created=DateTime.UtcNow,Files=originals.Count,Bytes=size,Stamp=stamp};
            Directory.CreateDirectory(backup.Payload);PlainTree(backup.Payload);
            try{
                var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"pnputil.exe"),
                    "/export-driver "+row.Inf+" \""+backup.Payload+"\""){
                    WorkingDirectory=Environment.SystemDirectory,UseShellExecute=false,CreateNoWindow=true
                };
                using(var process=Process.Start(psi)){
                    process.WaitForExit();
                    if(process.ExitCode!=0)throw new IOException("Export");
                }
                if(!Validate(backup) || !Unchanged(row,DriverMatch.Active(row.Instance)))throw new InvalidDataException();
                File.WriteAllLines(Path.Combine(backup.Folder,"backup.txt"),new[]{backup.Device,backup.Version,
                    backup.Created.Ticks.ToString(CultureInfo.InvariantCulture),backup.Files.ToString(CultureInfo.InvariantCulture),
                    size.ToString(CultureInfo.InvariantCulture),stamp,Convert.ToBase64String(Encoding.UTF8.GetBytes(row.Name??""))});
                return backup;
            }catch{
                // Never treat a partial export as a recoverable package.
                try{Directory.Move(backup.Folder,backup.Folder+".incomplete");}catch(Exception){}
                throw;
            }
        }
        internal static bool Validate(DriverBackup backup)
        {
            try{
                if(backup==null || !Protects(backup.Folder))return false;
                var files=Contents(backup.Payload);
                return files.Count==backup.Files && files.Sum(f=>f.Length)==backup.Bytes && Stamp(backup.Payload,files)==backup.Stamp;
            }catch(Exception){return false;}
        }
        internal static List<DriverBackup> List()
        {
            var result=new List<DriverBackup>();
            if(!Directory.Exists(Root))return result;
            PlainTree(Root);
            foreach(var folder in Directory.EnumerateDirectories(Root)){
                Guid id;
                if(!Guid.TryParseExact(Path.GetFileName(folder),"N",out id))continue;
                try{
                    Plain(folder);
                    var path=Path.Combine(folder,"backup.txt");Plain(path);
                    if(new FileInfo(path).Length>8192)continue;
                    string[] data=File.ReadAllLines(path);
                    Version ver;
                    if(data.Length!=7 || data[0].Length!=64 || data[5].Length!=64 || !Version.TryParse(data[1],out ver))continue;
                    result.Add(new DriverBackup{Folder=folder,Device=data[0],Version=data[1],Created=new DateTime(long.Parse(data[2],CultureInfo.InvariantCulture),DateTimeKind.Utc),
                        Files=int.Parse(data[3],CultureInfo.InvariantCulture),Bytes=long.Parse(data[4],CultureInfo.InvariantCulture),Stamp=data[5],
                        Name=Encoding.UTF8.GetString(Convert.FromBase64String(data[6]))});
                }catch(Exception){}
            }
            return result.OrderByDescending(x=>x.Created).ToList();
        }
    }
}
