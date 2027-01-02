using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal sealed class UpdateHistory
    {
        internal string Name,Before,After;
        internal InstallStatus Status;
        internal DateTime Time;
        internal static bool SaveFailed;
        internal static bool Enabled
        {
            get{try{return File.ReadAllText(Preferences.FileName("update-details")).Trim()=="on";}catch(Exception){return false;}}
        }
        internal static List<UpdateHistory> Read()
        {
            var list=new List<UpdateHistory>();
            try{
                foreach(string line in File.ReadLines(Preferences.FileName("update-log")).Take(100)){
                    var parts=line.Split('|');long time;int status;
                    if(parts.Length!=5 || !long.TryParse(parts[0],out time) || time<=0 || time>DateTime.MaxValue.Ticks ||
                        !int.TryParse(parts[1],out status) || !Enum.IsDefined(typeof(InstallStatus),status))continue;
                    try{
                        list.Add(new UpdateHistory{Time=new DateTime(time,DateTimeKind.Utc),Status=(InstallStatus)status,
                            Before=parts[2],After=parts[3],Name=Encoding.UTF8.GetString(Convert.FromBase64String(parts[4]))});
                    }catch(FormatException){}
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            return list;
        }
        internal static bool Clear(){SaveFailed=!Preferences.Save("update-log",new string[0]);return !SaveFailed;}
        internal static void Record(InstallChoice item,InstallStatus status)
        {
            if(!Enabled)return;
            try{
                var rows=Read();
                rows.Insert(0,new UpdateHistory{Time=DateTime.UtcNow,Status=status,Name=item.IsDriver?item.Driver.Device.Name:item.App.Name,
                    Before=item.Before,After=item.After});
                SaveFailed=!Preferences.Save("update-log",rows.Take(100).Select(r=>string.Join("|",r.Time.Ticks.ToString(CultureInfo.InvariantCulture),
                    ((int)r.Status).ToString(CultureInfo.InvariantCulture),r.Before,r.After,Convert.ToBase64String(Encoding.UTF8.GetBytes(r.Name??"")))).ToArray());
            }catch(Exception){SaveFailed=true;}
        }
    }

    internal partial class MainWindow
    {
        private bool historyOpen,vaultBusy;
        private string recoveryMessage;
        private DriverBackup pendingRecovery;
        private string pendingInstance;
        internal static bool CanRestore(DriverBackup backup,DriverRow device)
        {
            Version current,old;
            return backup!=null && backup.Matches(device) && Version.TryParse(device.Version,out current) &&
                Version.TryParse(backup.Version,out old) && old<current && !DriverMatch.Same(backup.Version,device.Version);
        }
        private void HistoryControls(StackPanel header)
        {
            var open=Ui.Button(L.T("Detailed history"),delegate{historyOpen=!historyOpen;Render(false);},historyOpen?"\uE70E":"\uE70D",false,true);
            open.HorizontalAlignment=HorizontalAlignment.Left;
            header.Children.Add(Ui.Space(open,0,5));
            if(!historyOpen)return;
            var toggle=new CheckBox{Content=Ui.Text(L.T("Keep the last 100 update results on this PC"),14,Ui.White,true),IsChecked=UpdateHistory.Enabled};
            toggle.Click+=delegate{
                if(!Preferences.Save("update-details",new[]{toggle.IsChecked==true?"on":"off"})){
                    Tell(L.T("Could not save settings."));return;
                }
                Render(false);
            };
            header.Children.Add(Ui.Space(toggle,0,8));
            header.Children.Add(Ui.Space(Ui.Paragraph(L.T("Stores names, versions, times, results and restart requests locally. Clearing this log preserves backups."),13),0,6));
            if(UpdateHistory.SaveFailed)header.Children.Add(Ui.Paragraph(L.T("Could not save settings."),13,Ui.Amber));
            var rows=UpdateHistory.Read();
            if(rows.Count==0){header.Children.Add(Ui.Paragraph(L.T("No events yet"),13));return;}
            var clear=Ui.Button(L.T("Clear"),delegate{
                if(!Confirm(L.T("Detailed history"),L.T("Clear local history?")))return;
                UpdateHistory.Clear();Render(false);
            },"\uE74D");
            clear.HorizontalAlignment=HorizontalAlignment.Left;
            header.Children.Add(Ui.Space(clear,0,8));
            var log=Ui.Stack();
            foreach(var entry in rows){
                log.Children.Add(Ui.Space(Ui.Paragraph(entry.Time.ToLocalTime().ToString("g",L.Culture)+"    "+entry.Name+"   "+entry.Before+" → "+entry.After,13,Ui.White),0,9));
                log.Children.Add(Ui.Paragraph(ResultText(entry.Status),13,entry.Status==InstallStatus.Done?Ui.Mint:Ui.Amber));
            }
            header.Children.Add(new ScrollViewer{Content=log,MaxHeight=240,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        }

        private async void SaveDriver(DriverRow row)
        {
            if(packageBusy || working || page!=10 || !DriverMatch.Exportable(row))return;
            if(!Confirm(L.T("Back up driver"),row.Name+" · "+row.Version+"\n\n"+L.T("Save a copy of this driver package on this PC?")))return;
            vaultBusy=true;recoveryOpen=true;recoveryMessage=L.T("Backing up and verifying…");Render(true);
            try{
                var backup=await Task.Run(()=>DriverVault.Export(row));
                recoveryMessage=L.T("Backup verified.")+"   "+row.Name+"   ·   "+Format.Size(backup.Bytes);
            }catch(UnauthorizedAccessException){recoveryMessage=ResultText(InstallStatus.BackupDenied);}
            catch(IOException ex){recoveryMessage=ResultText(ex.Message=="Space"?InstallStatus.NoSpace:InstallStatus.BackupFailed);}
            catch(Exception){recoveryMessage=ResultText(InstallStatus.BackupFailed);}
            finally{EndVaultTask();}
        }

        private void EndVaultTask()
        {
            vaultBusy=false;
            if(!closing && (page==10 || page==11))Render(false);
        }
        private async void CheckRecovery(DriverBackup backup,DriverRow row,bool after)
        {
            if(packageBusy || working || closing || !backup.Matches(row) || page!=10)return;
            vaultBusy=true;recoveryMessage=L.T("Checking the result…");Render(true);
            try{
                bool valid=await Task.Run(()=>DriverVault.Validate(backup));
                var active=DriverMatch.Active(row.Instance);
                if(!valid || !backup.Matches(active)){recoveryMessage=L.T("Backup or device could not be verified.");return;}
                if(after){
                    bool restored=active.Problem==0 && DriverMatch.Same(active.Version,backup.Version);
                    recoveryMessage=(restored?L.T("Previous version verified."):L.T("Previous version not confirmed."))+"  "+
                        active.Version+"  ·  "+L.F("Device error code · {0}",active.Problem);
                    if(restored){pendingRecovery=null;pendingInstance=null;}
                    var updated=await Task.Run(()=>DriverRow.Inventory());
                    localDrivers=updated;offers=null;
                    return;
                }
                if(!CanRestore(backup,active) || row.Version!=active.Version || row.Inf!=active.Inf){
                    recoveryMessage=L.T("The offer changed. Check again.");return;
                }
                recoveryMessage=L.T("Backup verified.");
                if(closing || page!=10 || !Confirm(L.T("Restore in Windows"),row.Name+"   "+active.Version+" → "+backup.Version+"\n\n"+
                    L.T("Open Device Manager and confirm the change in Windows. Then return here to check the version.")))return;
                pendingRecovery=backup;pendingInstance=row.Instance;
                recoveryMessage=L.T("Open Device Manager and confirm the change in Windows. Then return here to check the version.");
                Launch(Path.Combine(Environment.SystemDirectory,"devmgmt.msc"));
            }catch(Exception){recoveryMessage=L.T("Backup or device could not be verified.");}
            finally{EndVaultTask();}
        }
        private void DrawVault(StackPanel header)
        {
            var open=Ui.Button(L.T("Manage backups"),delegate{
                try{Directory.CreateDirectory(DriverVault.Root);Launch(DriverVault.Root);}
                catch(Exception){Tell(L.T("Unavailable"));}
            },"\uE8B7",false,true);
            open.IsEnabled=!packageBusy;
            header.Children.Add(Ui.Space(Ui.Pair(Ui.Text(L.T("Driver backups"),16,Ui.White,true),open),0,12));
            header.Children.Add(Ui.Paragraph(L.T("Use the installed list to make a backup. Open its folder to manage copies in Windows."),13));
            if(!string.IsNullOrEmpty(recoveryMessage))header.Children.Add(Ui.Space(Ui.Paragraph(recoveryMessage,14,Ui.Amber),0,6));
            if(pendingRecovery!=null){
                var pending=pendingRecovery;
                var check=Ui.Button(L.T("Check restored version"),delegate{
                    CheckRecovery(pending,new DriverRow{Instance=pendingInstance},true);
                },"\uE72C",true);
                check.IsEnabled=!packageBusy;
                header.Children.Add(Ui.Space(Ui.Pair(Ui.Text(pending.Name,14,Ui.White,true),check),0,8));
            }
            List<DriverBackup> list;
            try{list=DriverVault.List();}
            catch(Exception){header.Children.Add(Ui.Paragraph(L.T("Unavailable"),13,Ui.Amber));return;}
            if(list.Count==0){header.Children.Add(Ui.Paragraph(L.T("No driver backups yet."),13));return;}
            var body=Ui.Stack();
            foreach(var entry in list){
                var backup=entry;
                var current=(localDrivers??new List<DriverRow>()).Where(backup.Matches).ToArray();
                var device=current.Length==1?current[0]:null;
                var meta=Ui.Stack(Ui.Text(backup.Name+"   ·   "+backup.Version,14,Ui.White,true),
                    Ui.Text(backup.Created.ToLocalTime().ToString("g",L.Culture)+"   ·   "+Format.Size(backup.Bytes)+"   ·   "+backup.Files+" "+L.T("files"),13,Ui.Muted));
                var restore=Ui.Button(L.T("Restore in Windows"),delegate{CheckRecovery(backup,device,false);},"\uE7A7");
                restore.IsEnabled=!packageBusy && CanRestore(backup,device);
                var folder=Ui.Button(L.T("Show in folder"),delegate{Launch(backup.Folder);},"\uE8B7",false,true);
                folder.HorizontalAlignment=HorizontalAlignment.Left;meta.Children.Add(folder);
                body.Children.Add(Ui.Rule());body.Children.Add(Ui.Pair(meta,restore));
            }
            header.Children.Add(new ScrollViewer{Content=body,MaxHeight=270,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        }
    }
}
