using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Nabiz
{
    internal partial class MainWindow
    {
        internal static void VerifyLiveBackup(string inf)
        {
            var row=DriverRow.Inventory().First(d=>DriverMatch.Exportable(d) &&
                string.Equals(d.Inf,inf,StringComparison.OrdinalIgnoreCase));
            var before=DriverMatch.Active(row.Instance);
            var backup=DriverVault.Export(row);
            var stored=DriverVault.List().Single();
            LabCheck(DriverVault.Validate(stored) && stored.Files==backup.Files && stored.Matches(row) &&
                stored.Bytes>0 && !stored.Matches(TestDevice("different","1.0")),"live package export and instance match");
            LabCheck(new ProtectedFolders().Covers(stored.Payload),"live backup directory protected from cleanup");
            var catalog=Directory.GetFiles(stored.Payload,"*.cat",SearchOption.AllDirectories).First();
            var bytes=File.ReadAllBytes(catalog);
            try{
                File.WriteAllBytes(catalog,new byte[bytes.Length]);
                LabCheck(!DriverVault.Validate(stored),"damaged backup catalog rejected");
            }finally{File.WriteAllBytes(catalog,bytes);}
            var driver=Directory.GetFiles(stored.Payload,"*.inf",SearchOption.AllDirectories).First();
            var original=File.ReadAllBytes(driver);
            try{
                var changed=(byte[])original.Clone();
                changed[0]^=1;
                File.WriteAllBytes(driver,changed);
                LabCheck(!DriverVault.Validate(stored),"changed INF with identical size rejected");
            }finally{File.WriteAllBytes(driver,original);}
            var extra=Path.Combine(stored.Payload,Guid.NewGuid().ToString("N")+".tmp");
            try{
                File.WriteAllText(extra,"Test");
                LabCheck(!DriverVault.Validate(stored),"extra file in backup rejected");
            }finally{File.Delete(extra);}
            LabCheck(DriverVault.Validate(stored) && DriverVault.Unchanged(before,DriverMatch.Active(row.Instance)),"export test preserved active device");
        }

        private static void Press17(DependencyObject parent,string caption)
        {
            var action=ActionButton(parent,L.T(caption));
            if(action==null || !action.IsEnabled)throw new InvalidOperationException("Unavailable: "+caption);
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        private void WaitForQueue()
        {
            if(!applyingPackage)return;
            var loop=new DispatcherFrame();
            var deadline=DateTime.UtcNow.AddSeconds(10);
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};
            timer.Tick+=delegate{if(!applyingPackage || DateTime.UtcNow>deadline)loop.Continue=false;};
            timer.Start();
            Dispatcher.PushFrame(loop);
            timer.Stop();
            if(applyingPackage)throw new TimeoutException("Fixture queue");
        }
        internal void Verify17()
        {
            var match=new DriverMatch{Instance="One",Name="Same name",Ids=new[]{"X1","Y2"}};
            var second=new DriverMatch{Instance="Two",Name="Same name",Ids=new[]{"X2","Y2"}};
            var pair=new[]{match,second};
            Func<string,DriverRow,bool> lookup=(id,r)=>{r.Instance=id;return true;};
            LabCheck(DriverMatch.Unique("x2",pair,lookup).Instance=="Two" && DriverMatch.Unique("X",pair,lookup)==null,
                "hardware ID exact match independent of device name");
            LabCheck(DriverMatch.Unique("Y2",pair,lookup)==null && DriverMatch.Unique("",pair,lookup)==null &&
                DriverMatch.Unique("X1",pair,(id,r)=>false)==null,"ambiguous absent and unavailable device IDs fail closed");
            var d=SampleDriver();
            var orig=d.Ticket;
            d.Device.Instance+="x";
            LabCheck(d.Ticket!=orig && !DriverVault.Unchanged(SampleDriver().Device,d.Device),"review bound to the device instance");
            LabCheck(d.Eligible && !DriverMatch.Newer(d.Device,"4.2.1.0",d.Date) && !DriverMatch.Newer(d.Device,"4.2",d.Date) &&
                !DriverMatch.Newer(d.Device,"5.1",d.Date.AddYears(-1)) && !DriverMatch.Newer(d.Device,"?",d.Date),
                "older unknown and equal normalized versions excluded");
            d.Device.Inf="system.inf";
            LabCheck(!d.Eligible && DriverMatch.Target("Audio 4.2.0 extra")=="","built-in and unclear package excluded");
            d.Device.Inf="oem8.inf";d.Device.Problem=43;
            LabCheck(!d.Eligible && !DriverMatch.Exportable(d.Device),"device error disables unattended selection");
            LabCheck(!DriverVault.Enough(5,50) && !DriverVault.Enough(80L<<20,64L<<20) && DriverVault.Enough(120L<<20,64L<<20),
                "backup space reserve enforced");
            var device=TestDevice("Device","2.4");
            var backup=new DriverBackup{Device=DriverVault.Identity(device.Instance),Version="2.3"};
            LabCheck(CanRestore(backup,device) && !CanRestore(backup,null) && !CanRestore(backup,TestDevice("Other","2.4")) &&
                !CanRestore(backup,TestDevice("Device","2.3.0")) && !CanRestore(backup,TestDevice("Device","2.2")),
                "recovery only offered for same device and earlier driver");
            var blocked=Path.Combine(DriverVault.Root,"example","x.cat");
            LabCheck(new ProtectedFolders().Covers(blocked) && !DriverVault.Protects(DriverVault.Root+"-other") &&
                !DriverVault.Validate(new DriverBackup{Folder=Path.GetTempPath()}),"backup protection respects path boundaries");
            var old=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Window.Dispatcher));
            try {
                localDrivers=new List<DriverRow>{TestDevice("Test hardware","4.2.1")};
                offers=new DriverOffers{Code=2};
                offers.Items.Add(SampleDriver());
                var next=SampleDriver();next.Device=TestDevice("Other","4.1.0");next.Title="Orbit · 4.2.4";offers.Items.Add(next);
                var conflict=SampleDriver();offers.Items.Add(conflict);
                LabCheck(EligibleUpdates(true).Count==1 && EligibleUpdates(true)[0].Driver==next,"multiple offers for one device never auto-selected");
                offers.Items.Remove(conflict);
                software=DemoApps();
                int calls=0;
                driverInstall=(pkg,stage)=>{Interlocked.Increment(ref calls);return InstallStatus.BackupFailed;};
                softwareInstall=(app,stage)=>{Interlocked.Increment(ref calls);return InstallStatus.Done;};
                foreach(int lang in new[]{0,2,3,4,1}){
                    ChangeLanguage(lang);Navigate(11);
                    Press17(actions,"Update all");
                    if(preview==null || preview.Count!=4 || calls!=0)throw new Exception("Unreviewed queue");
                    Picture("queue-"+L.Codes[lang],lang==1?1160:974,lang==1?832:664);
                    Press17(content,"Cancel");Navigate(10);
                    Press17(actions,"Update all");
                    if(preview.Count!=2 || ActionButton(content,L.T("Back up and update"))==null)throw new Exception("Driver queue");
                    Press17(content,"Cancel");
                }
                LabCheck(calls==0,"review and cancel both queues in five languages without installing");
                Press17(content,"Driver recovery");Picture("recovery-tr",1160,832);
                LabCheck(ActionButton(content,L.T("Manage backups"))!=null && ActionButton(content,L.T("Back up driver"))!=null &&
                    ActionButton(content,L.T("Restore in Windows"))==null,"empty recovery center has no rollback action");
                Press17(content,"Driver recovery");
                Press17(actions,"Update all");Press17(content,"Back up and update");Navigate(11);WaitForQueue();
                LabCheck(calls==1 && receipts.Count==1 && packageResult==InstallStatus.BackupFailed && offers.Items.Count==2,
                    "driver backup failure preserves pending offers and stops queue");
                calls=0;
                driverInstall=(pkg,stage)=>{Interlocked.Increment(ref calls);return InstallStatus.BackupDenied;};
                RunPackages(EligibleUpdates(true));WaitForQueue();
                LabCheck(calls==1 && packageResult==InstallStatus.BackupDenied && offers.Items.Count==2,
                    "denied backup permission halts queue before next driver");
                calls=0;
                driverInstall=(pkg,stage)=>{Interlocked.Increment(ref calls);return InstallStatus.Done;};
                RunPackages(EligibleUpdates(true));WaitForQueue();
                LabCheck(calls==2 && receipts.Count==2 && offers==null,"two distinct driver fixtures processed sequentially");
                LabCheck(!UpdateHistory.Enabled && UpdateHistory.Read().Count==0,"detailed history off by default");
                calls=0;
                var first=software.Items[0];
                skippedApps.Set(SkippedOffers.Key(first),true);Render(true);
                Press17(actions,"Update all");
                LabCheck(preview.Count==3 && preview.All(x=>x.App!=first),"skipped software excluded from batch");
                foreach(var c in Controls<CheckBox>(content)){
                    c.IsChecked=false;
                    c.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                LabCheck(!ActionButton(content,L.T("Start updates")).IsEnabled && calls==0,"empty selection cannot start");
                Press17(content,"Cancel");skippedApps.Clear();Render(true);
                Preferences.Save("update-details",new[]{"on"});
                softwareInstall=(app,stage)=>Interlocked.Increment(ref calls)==2?InstallStatus.Failed:InstallStatus.Done;
                Press17(actions,"Update all");Press17(content,"Start updates");WaitForQueue();
                LabCheck(calls==2 && receipts.Count==2 && software.Items.Count==3 && UpdateHistory.Read().Count==2,
                    "second application failure stops batch and leaves remaining apps");
                var choice=new InstallChoice{App=software.Items[0]};
                UpdateHistory.Record(choice,InstallStatus.Restart);
                var item=UpdateHistory.Read().First();
                LabCheck(item.Before==choice.Before && item.After==choice.After && item.Time.Year>=2020 && item.Status==InstallStatus.Restart,
                    "local history records version pair timestamp and restart");
                string marker=Path.Combine(DriverVault.Root,"fixture.txt");
                Directory.CreateDirectory(DriverVault.Root);File.WriteAllText(marker,"fixture");
                LabCheck(UpdateHistory.Clear() && UpdateHistory.Read().Count==0 && File.ReadAllText(marker)=="fixture",
                    "clearing update history leaves backups intact");
                Preferences.Save("update-details",new[]{"off"});
                calls=0;
                softwareInstall=(app,stage)=>{Interlocked.Increment(ref calls);Thread.Sleep(150);return InstallStatus.Done;};
                Press17(actions,"Update all");Press17(content,"Start updates");
                Press17(content,"Stop after this item");WaitForQueue();
                LabCheck(calls==1 && queueStop && software.Items.Count==2,"stop finishes the active installer and never starts the next");
                calls=0;softwareInstall=(app,stage)=>{Interlocked.Increment(ref calls);return InstallStatus.Restart;};
                Press17(actions,"Update all");Press17(content,"Start updates");WaitForQueue();
                LabCheck(calls==1 && packageResult==InstallStatus.Restart && software==null,"mandatory restart stops batch and invalidates stale offers");
                calls=0;software=DemoApps();Render(true);
                softwareInstall=(app,stage)=>{Interlocked.Increment(ref calls);return InstallStatus.Done;};
                Press17(actions,"Update all");Press17(content,"Start updates");WaitForQueue();
                LabCheck(calls==4 && receipts.Count==4 && software==null && !applyingPackage,"four selected apps processed exactly once");
                LabCheck(UpdateHistory.Read().Count==0,"disabling detailed history stops new records");
            }finally{SynchronizationContext.SetSynchronizationContext(old);clock.Stop();}
        }
    }
}
