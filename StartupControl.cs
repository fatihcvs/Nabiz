using System;
using System.Linq;
using System.Text;
using System.IO;
using System.Security.Cryptography;
using Microsoft.Win32;
using System.Text.RegularExpressions;

namespace Nabiz
{
    internal sealed class StartupControl
    {
        internal const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
        internal const string StatePath=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private readonly string name, identity, prior;
        internal readonly bool Restore;
        private StartupControl(string label,string id,string state,bool restore)
        {
            name=label;identity=id;prior=state;Restore=restore;
        }
        static string Key(string text)
        {
            using(var hash=SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");
        }
        private string Backup {get{return "undo-"+Key(name);}}
        private static object Raw(RegistryKey key,string label)
        {
            return key.GetValue(label,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        }
        internal static StartupControl Read(RegistryKey run, RegistryKey status,string label)
        {
            if(status==null || run==null || string.IsNullOrWhiteSpace(label)) return null;
            try
            {
                var cmd=Raw(run,label) as string;
                if(string.IsNullOrWhiteSpace(cmd) || Regex.IsMatch(label+" "+cmd,
                    "defender|antivirus|security|malware|endpoint|firewall|crowdstrike|sentinel|eset|kaspersky|avast|sophos|bitdefender|vpn|windows\\\\system32|rundll32",
                    RegexOptions.IgnoreCase|RegexOptions.CultureInvariant))return null;
                var state=Raw(status,label) as byte[];
                if(state==null || state.Length!=12 || state[1]!=0 || state[2]!=0 || state[3]!=0)return null;
                bool disabled=state[0]==3;
                if(!disabled && (state[0]!=2||state.Skip(1).Any(b=>b!=0)))return null;
                var action=new StartupControl(label,Key(run.Name+"\n"+label+"\n"+cmd),Convert.ToBase64String(state),disabled);
                if(disabled)
                {
                    var values=File.ReadAllLines(Preferences.FileName(action.Backup));
                    if(values.Length!=2||values[0]!=action.identity||values[1]!=action.prior)return null;
                }
                return action;
            }catch(Exception){return null;}
        }
        internal bool Apply(RegistryKey run, RegistryKey status)
        {
            try
            {
                var latest=Read(run,status,name);
                if(latest==null || latest.prior!=prior || latest.identity!=identity)return false;
                var bytes=new byte[12];
                bytes[0]=(byte)(Restore?2:3);
                if(!Restore)
                {
                    Array.Copy(BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()),0,bytes,4,8);
                    if(!Preferences.Save(Backup,new[]{identity,Convert.ToBase64String(bytes)}))return false;
                }
                latest=Read(run,status,name);
                if(latest==null || latest.prior!=prior || latest.identity!=identity)return false;
                status.SetValue(name,bytes,RegistryValueKind.Binary);
                var saved=Raw(status,name) as byte[];
                if(saved==null || !saved.SequenceEqual(bytes))return false;
                if(Restore)Preferences.Save(Backup,new string[0]);
                return true;
            }catch(Exception){return false;}
        }
        internal bool Apply()
        {
            try
            {
                using(var run=Registry.CurrentUser.OpenSubKey(RunPath))
                using(var status=Registry.CurrentUser.OpenSubKey(StatePath,true))return Apply(run,status);
            }catch(Exception){return false;}
        }
    }
    internal partial class MainWindow
    {
        private void ChangeStartup(StartupItem entry)
        {
            if(working || entry.Control==null)return;
            var action=entry.Control;
            string label=action.Restore?L.T("Restore startup"):L.T("Disable at sign-in");
            if(!Confirm(label,entry.Name+"\n\n"+L.T("Change this account’s next sign-in? Running apps stay open.")))return;
            if(!action.Apply())Tell(L.T("Setting changed or unavailable. Check Windows Settings."));
            else{Journal.Add(action.Restore?4:3,1);InvalidateCare();}
            Render(false);
        }
    }
}
