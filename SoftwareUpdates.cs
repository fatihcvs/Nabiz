using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Nabiz
{
    internal sealed class SoftwareOffer
    {
        internal string Name, Id, Current, Available;
        internal bool Valid
        {
            get{
                return !string.IsNullOrWhiteSpace(Name) && !Name.Any(char.IsControl) &&
                    Regex.IsMatch(Id??"", @"\A[A-Za-z0-9][A-Za-z0-9_+-]*(?:\.[A-Za-z0-9_+-]+)+\z") &&
                    !Id.EndsWith(".Nabiz",StringComparison.OrdinalIgnoreCase) &&
                    new[]{Current,Available}.All(v=>Regex.IsMatch(v??"",@"\A[0-9A-Za-z][0-9A-Za-z._+-]{0,119}\z")&&v.Any(char.IsDigit)&&!v.Contains("..")) &&
                    Current!=Available;
            }
        }
        internal string Arguments()
        {
            if(!Valid)throw new InvalidDataException();
            return "upgrade --id "+Id+" --exact --version "+Available+" --source winget --disable-interactivity";
        }
    }

    internal sealed class SoftwareCatalog
    {
        internal List<SoftwareOffer> Items=new List<SoftwareOffer>();
        internal int Skipped;
        internal DateTime Checked=DateTime.Now;
        internal const string ListArgs="list --upgrade-available --source winget --disable-interactivity --output-locale en-US";
        internal static string PathToClient
        {
            get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Microsoft\WindowsApps\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\winget.exe");}
        }
        private static readonly Regex Escape=new Regex(@"\x1b\[[0-9;?]*[a-zA-Z]");
        internal static SoftwareCatalog Parse(string output,int exit)
        {
            if(exit!=0){
                if(exit==unchecked((int)0x8A150014) && output.IndexOf("No installed package",StringComparison.OrdinalIgnoreCase)>=0)return new SoftwareCatalog();
                throw new InvalidDataException("WinGet "+exit.ToString("X8"));
            }
            var result=new SoftwareCatalog();
            var lines=Escape.Replace(output,"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            int start=Array.FindIndex(lines,l=>Regex.IsMatch(l,@"^\s*Name\s+Id\s+Version\s+Available(?:\s+Source)?\s*$"));
            if(start<0 || start+1>=lines.Length || !Regex.IsMatch(lines[start+1],@"^\s*-{5,}\s*$"))throw new InvalidDataException();
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var duplicates=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var raw in lines.Skip(start+2))
            {
                string line=raw.Trim();
                if(line.Length==0)continue;
                if(Regex.IsMatch(line,@"^\d+\s+upgrade",RegexOptions.IgnoreCase)||line.StartsWith("The following",StringComparison.Ordinal))break;
                var m=Regex.Match(line,@"^(.+?)\s+(\S+)\s+(\S+)\s+(\S+)(?:\s+winget)?$");
                if(!m.Success){result.Skipped++;continue;}
                var row=new SoftwareOffer{Name=m.Groups[1].Value.Trim(),Id=m.Groups[2].Value,Current=m.Groups[3].Value,Available=m.Groups[4].Value};
                if(!row.Valid){result.Skipped++;continue;}
                if(!seen.Add(row.Id))duplicates.Add(row.Id);
                result.Items.Add(row);
            }
            result.Skipped+=result.Items.RemoveAll(o=>duplicates.Contains(o.Id));
            return result;
        }

        private static Tuple<int,string> Run(string args,bool scan)
        {
            var exe=PathToClient;
            if(!File.Exists(exe))throw new FileNotFoundException();
            var info=new ProcessStartInfo(exe,args){
                WorkingDirectory=Environment.SystemDirectory,CreateNoWindow=true,UseShellExecute=false,
                RedirectStandardError=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
            };
            using(var p=Process.Start(info))
            {
                var output=p.StandardOutput.ReadToEndAsync();
                var error=p.StandardError.ReadToEndAsync();
                if(scan && !p.WaitForExit(120000))
                {
                    try{p.Kill();}catch(InvalidOperationException){}
                    throw new TimeoutException();
                }
                p.WaitForExit();
                Task.WaitAll(output,error);
                return Tuple.Create(p.ExitCode,output.Result);
            }
        }
        internal static SoftwareCatalog Scan()
        {
            var raw=Run(ListArgs,true);
            return Parse(raw.Item2,raw.Item1);
        }

        internal static bool HasVersion(string output,int code,SoftwareOffer target)
        {
            if(code!=0 || !target.Valid)return false;
            var lines=Escape.Replace(output,"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            int head=Array.FindIndex(lines,l=>Regex.IsMatch(l,@"^\s*Name\s+Id\s+Version(?:\s+Available)?(?:\s+Source)?\s*$"));
            if(head<0 || head+1>=lines.Length || !Regex.IsMatch(lines[head+1],@"^\s*-{5,}\s*$"))return false;
            var rows=lines.Skip(head+2).Where(l=>!string.IsNullOrWhiteSpace(l)).ToArray();
            return rows.Length==1 && Regex.IsMatch(rows[0],@"^.+\s+"+Regex.Escape(target.Id)+@"\s+"+
                Regex.Escape(target.Available)+@"(?:\s+\S+)?(?:\s+winget)?\s*$");
        }
        private static bool ConfirmVersion(SoftwareOffer offer)
        {
            var result=Run("list --id "+offer.Id+" --exact --source winget --disable-interactivity --output-locale en-US",true);
            return HasVersion(result.Item2,result.Item1,offer);
        }
        internal static InstallStatus Upgrade(SoftwareOffer chosen,Func<SoftwareCatalog> check,Func<string,int> apply,Func<SoftwareOffer,bool> confirm)
        {
            if(chosen==null || !chosen.Valid)return InstallStatus.Changed;
            var exact=check().Items.Where(x=>x.Id==chosen.Id).ToArray();
            if(exact.Length!=1 || exact[0].Available!=chosen.Available || exact[0].Current!=chosen.Current ||
                exact[0].Name!=chosen.Name)return InstallStatus.Changed;
            int code=apply(chosen.Arguments());
            if(code==3010)return InstallStatus.Restart;
            if(code==1223 || code==1602)return InstallStatus.Cancelled;
            if(code!=0)return InstallStatus.Failed;
            try{
                if(!confirm(chosen))return InstallStatus.VerifyAgain;
            }catch(Exception){return InstallStatus.VerifyAgain;}
            return InstallStatus.Done;
        }
        internal static InstallStatus Install(SoftwareOffer selected,Action<string> stage)
        {
            return Upgrade(selected,Scan,args=>{
                stage("Installing…");
                int code=Run(args,false).Item1;
                stage("Checking the result…");
                return code;
            },ConfirmVersion);
        }
    }
}
