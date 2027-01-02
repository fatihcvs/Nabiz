using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    // A single-update model of the WUA interfaces. No COM instance, installer or external process.
    internal sealed class FixtureAgent
    {
        public bool IsBusy,RebootRequiredBeforeInstallation,IsDownloaded,IsInstalled,IsHidden,RebootRequired;
        public bool EulaAccepted=true;
        public int Type=2,Count,Installs,Downloads,ResultCode=2,HResult;
        public string EulaText="Sample license";
        public object Updates {get;set;}
        public FixtureAgent CreateUpdateInstaller(){return this;}
        public FixtureAgent CreateUpdateDownloader(){return this;}
        public void AcceptEula(){EulaAccepted=true;}
        public int Add(object item){if(item!=this)throw new Exception();return Count++;}
        public FixtureAgent Download(){Downloads++;IsDownloaded=ResultCode==2;return this;}
        public FixtureAgent Install(){Installs++;return this;}
        public FixtureAgent GetUpdateResult(int index){if(index!=0 || Updates!=this || Count!=1 || !IsDownloaded)throw new Exception();return this;}
    }

    internal partial class MainWindow
    {
        private static DriverRow TestDevice(string id,string version)
        {
            return new DriverRow{Name=id,Group="Audio",Instance="Example\\"+id,Provider="Example",Inf="oem91.inf",Version=version,
                Problem=0,Date=new DateTime(2026,8,10)};
        }
        private static DriverPackage SampleDriver()
        {
            return new DriverPackage{Id=Guid.NewGuid(),Revision=2,Action=4,Title="Sonora · Studio Audio · 4.2.2",
                Hardware="Example.Audio",Device=TestDevice("Audio", "4.2.1"),Provider="Sonora",Model="Studio Audio",Group="Audio",Date=new DateTime(2026,11,20),Bytes=4211150};
        }
        private const string TableHead="Name               Id      Version     Available\n-----------------------------------------\n";
        private static SoftwareCatalog DemoApps()
        {
            return SoftwareCatalog.Parse(TableHead+"Slate Editor  Slate.Editor  4.18.2  4.20.0\n"+
                "Arco Studio   Arco.Studio  8.4.0  8.4.3\n"+
                "Northwind Sync  Northwind.Sync  3.0.1  3.2.0\n"+
                "Pine Archive   Pine.Archive  12.0  12.1\n"+
                "4 upgrades available.\n",0);
        }

        private static void VerifyProviders()
        {
            var p=SampleDriver();
            string ticket=p.Ticket;
            var nonce=Guid.NewGuid().ToString("N");
            LabCheck(DriverWorker.Arguments(new[]{"--install-driver",nonce,ticket}) &&
                !DriverWorker.Arguments(new[]{"--install-driver",nonce,"file.exe"}) &&
                !DriverWorker.Arguments(new[]{"--install-driver",nonce,ticket,"anything"}) &&
                !DriverWorker.Arguments(new[]{"--install-driver",Guid.Empty.ToString("N"),ticket}),"driver helper rejects paths and extra arguments");
            p.Revision++;bool changed=p.Ticket!=ticket;p.Revision--;
            p.Beta=true;bool blocked=!p.Supported;p.Beta=false;
            p.Group="Firmware";blocked&=!p.Supported;p.Group="Sound";
            p.Action=2;blocked&=!p.Supported;
            LabCheck(changed && blocked,"revision binding and beta firmware removal filters");
            p=SampleDriver();
            int stages=0,agreements=0;
            Func<FixtureAgent,string,bool,InstallStatus> run=(f,hash,accept)=>DriverWorker.Apply(f,f,p,hash,
                ()=>stages++,()=>stages++,()=>f,license=>{agreements++;return accept;});
            var agent=new FixtureAgent();
            LabCheck(run(agent,ticket,false)==InstallStatus.Changed && agent.Downloads+agent.Installs==0,"stale driver never downloaded");
            LabCheck(run(agent,p.Ticket,false)==InstallStatus.Done && stages==2 && agent.Downloads==1 && agent.Installs==1 &&
                agent.Count==1 && agreements==0,"one driver downloaded and installed through fixture only");
            LabCheck(run(new FixtureAgent{IsBusy=true},p.Ticket,false)==InstallStatus.Busy &&
                run(new FixtureAgent{RebootRequiredBeforeInstallation=true},p.Ticket,false)==InstallStatus.RestartFirst &&
                run(new FixtureAgent{IsInstalled=true},p.Ticket,false)==InstallStatus.Changed &&
                run(new FixtureAgent{IsHidden=true},p.Ticket,false)==InstallStatus.Changed &&
                run(new FixtureAgent{Type=1},p.Ticket,false)==InstallStatus.Changed,"busy restart hidden and non-driver protection");
            agent=new FixtureAgent{ResultCode=4};
            LabCheck(run(agent,p.Ticket,false)==InstallStatus.DownloadFailed && agent.Installs==0 &&
                run(new FixtureAgent{IsDownloaded=true,HResult=-1},p.Ticket,false)==InstallStatus.Failed &&
                run(new FixtureAgent{IsDownloaded=true,ResultCode=5},p.Ticket,false)==InstallStatus.Cancelled &&
                run(new FixtureAgent{RebootRequired=true},p.Ticket,false)==InstallStatus.Restart,"driver download error partial failure cancellation and restart states");
            p.LicenseNeeded=true;p.License="Sample license";
            agent=new FixtureAgent{EulaAccepted=false};
            string old=p.Ticket;
            LabCheck(run(agent,old,false)==InstallStatus.Cancelled && !agent.EulaAccepted && agent.Count==0 &&
                run(agent,old,true)==InstallStatus.Done && agent.EulaAccepted && agreements==2,"driver license requires positive consent");
            p.License+="!";
            LabCheck(p.Ticket!=old && run(new FixtureAgent{EulaAccepted=false},p.Ticket,true)==InstallStatus.License &&
                agreements==2,"changed license cannot be accepted");
            var catalog=SoftwareCatalog.Parse("\r  \u001b[2K\r"+TableHead+
                "Image viewer x64     Photo.Tool+  1.2.3  2.0.0\n"+
                "Duplicate A  D.Entry  2  3\nDuplicate B  D.Entry  3  4\nCut S…me.Id 1 2\nUnknown Sample.NoVersion Unknown 4\n"+
                "Fake  Unsafe.Package  1.0  --all\nIncomplete Row\n7 upgrades available.\n",0);
            LabCheck(catalog.Items.Single().Id=="Photo.Tool+" && catalog.Items[0].Name=="Image viewer x64" && catalog.Skipped==6,
                "WinGet rejects duplicate clipped unknown and malformed packages");
            bool failed=false;
            try{SoftwareCatalog.Parse("error",0);}catch(InvalidDataException){failed=true;}
            LabCheck(failed && SoftwareCatalog.Parse("No installed package found matching input criteria.",unchecked((int)0x8A150014)).Items.Count==0,
                "WinGet unavailable differs from no matching upgrades");
            var choice=DemoApps().Items[0];
            int checks=0,calls=0;
            string sent="";
            string installed="Name    Id    Version\n---------------------------------\nSlate Editor  Slate.Editor  4.20.0\n";
            var outcome=SoftwareCatalog.Upgrade(choice,()=>{checks++;return DemoApps();},a=>{calls++;sent=a;return 0;},
                row=>{checks++;return SoftwareCatalog.HasVersion(installed,0,row);});
            LabCheck(!SoftwareCatalog.HasVersion(installed.Replace("4.20.0","4.18.2"),0,choice) &&
                !SoftwareCatalog.HasVersion(installed.Replace("Slate.Editor","Other.Editor"),0,choice) &&
                !SoftwareCatalog.HasVersion(installed,1,choice) && !SoftwareCatalog.HasVersion(installed+"extra row\n",0,choice),
                "successful software receipt requires exact installed ID and version");
            LabCheck(outcome==InstallStatus.Done && checks==2 && calls==1 &&
                sent=="upgrade --id Slate.Editor --exact --version 4.20.0 --source winget --disable-interactivity",
                "exact one-app upgrade and second check with fixture");
            choice.Available="9.0";
            LabCheck(SoftwareCatalog.Upgrade(choice,DemoApps,a=>++calls,x=>false)==InstallStatus.Changed && calls==1,"no install after software version drift");
            choice.Available="2.0 --all";
            LabCheck(!choice.Valid && SoftwareCatalog.Upgrade(choice,DemoApps,a=>++calls,x=>false)==InstallStatus.Changed && calls==1,
                "WinGet command cannot include user switches");
            choice=DemoApps().Items[0];
            LabCheck(SoftwareCatalog.Upgrade(choice,DemoApps,a=>0,x=>false)==InstallStatus.VerifyAgain &&
                SoftwareCatalog.Upgrade(choice,DemoApps,a=>3010,x=>false)==InstallStatus.Restart &&
                SoftwareCatalog.Upgrade(choice,DemoApps,a=>1223,x=>false)==InstallStatus.Cancelled &&
                SoftwareCatalog.Upgrade(choice,DemoApps,a=>5,x=>false)==InstallStatus.Failed,"WinGet inconclusive result reboot cancellation and failure states");
        }

        private void VerifyHub()
        {
            VerifyProviders();
            localDrivers=new System.Collections.Generic.List<DriverRow>{
                new DriverRow{Name="Studio Audio",Provider="Sonora",Version="4.2.1",Group="MEDIA",Date=new DateTime(2026,8,10)},
                new DriverRow{Name="Atlas Network",Provider="Atlas",Version="8.0.1",Group="NET",Date=new DateTime(2026,9,5)},
                new DriverRow{Name="Orbit Graphics",Provider="Orbit",Version="21.6.0",Group="DISPLAY",Date=new DateTime(2026,7,11)}
            };
            offers=new DriverOffers{Code=2};offers.Items.Add(SampleDriver());
            offers.Items.Add(new DriverPackage{Id=Guid.NewGuid(),Action=4,Revision=2,Title="Atlas · Network · 8.1.0",
                Group="Network",Hardware="Example.Network",Device=TestDevice("Network","8.0.1"),Date=new DateTime(2026,11,16),Bytes=9240154});
            software=DemoApps();
            foreach(int i in new[]{0,2,3,4,1}){
                ChangeLanguage(i);
                ActionButton(menu,L.T("Software")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Picture("software-"+L.Codes[i],i==1?1160:974,i==1?832:664);
                if(page!=11 || ActionButton(actions,L.T("Check software"))==null || ActionButton(content,L.T("Update"))==null ||
                    !Controls<TextBlock>(content).Any(t=>t.Text=="4.20.0") || checkingSoftware)throw new Exception("Software UI");
                ActionButton(menu,L.T("Drivers")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Picture("hub-"+L.Codes[i],i==1?1160:974,i==1?832:664);
                if(page!=10 || ActionButton(content,L.T("Update"))==null || checkingDrivers)throw new Exception("Drivers UI");
            }
            LabCheck(true,"direct driver and software navigation and localized offers in five languages");
            var saved=offers.Items[0];
            var previous=ActionButton(content,L.T("Update"));
            ActionButton(content,L.T("Skip this version")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            previous.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(!applyingPackage && new SkippedOffers(true).Contains(saved.Ticket) &&
                !Controls<TextBlock>(content).Any(t=>t.Text==saved.Title),"skipped driver hidden across sessions and stale click rejected");
            ActionButton(content,L.F("Show skipped versions again · {0}",1)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ActionButton(content,L.T("Driver recovery")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(new SkippedOffers(true).Count==0 && ActionButton(content,L.T("Device Manager"))!=null &&
                ActionButton(content,L.T("Update history"))!=null,"driver recovery guidance and reset of skipped offers");
            Navigate(11);
            var choice=software.Items.First();
            ActionButton(content,L.T("Skip this version")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var persisted=new SkippedOffers(false);
            bool hidden=persisted.Contains(SkippedOffers.Key(choice)) && !Controls<TextBlock>(content).Any(t=>t.Text==choice.Name);
            choice.Available="4.21.0";Render(false);
            LabCheck(hidden && !persisted.Contains(SkippedOffers.Key(choice)) && Controls<TextBlock>(content).Any(t=>t.Text==choice.Name) &&
                !File.ReadAllText(Preferences.FileName("skipped-apps")).Contains(choice.Id),"skip covers only one software version without storing its name");
            ActionButton(content,L.F("Show skipped versions again · {0}",1)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(new SkippedOffers(false).Count==0 && software.Items.Count==4,"reset software skips without losing other results");
            var fallback=new DriverRow{Version="1.0"};
            LabCheck(!DeviceProperties.Refresh("",fallback) && fallback.Version=="1.0" &&
                !DeviceProperties.Refresh(@"INVALID\Fixture\0000",fallback) && fallback.Version=="1.0","missing device keeps inventory fallback");
            int active=0;
            using(var search=new System.Management.ManagementObjectSearcher("SELECT DeviceID FROM Win32_PnPSignedDriver"))
            using(var devices=search.Get())
            foreach(System.Management.ManagementBaseObject dev in devices)
            using(dev){
                var probe=new DriverRow();
                if(DeviceProperties.Refresh(Convert.ToString(dev["DeviceID"]),probe) && !string.IsNullOrEmpty(probe.Version))active++;
                if(active>=2)break;
            }
            LabCheck(active>0,"active Plug and Play driver version lookup by instance ID");
            Navigate(10);
            offers.Code=3;Render(false);
            LabCheck(ActionButton(content,L.T("Update"))==null,"partial driver result has no install action");
            offers.Code=2;offers.Items[0].Beta=true;offers.Items.RemoveAt(1);Render(false);
            LabCheck(ActionButton(content,L.T("Update"))==null && ActionButton(content,L.T("Check in Windows"))!=null,
                "unsupported packages have a Windows fallback only");
            software=null;softwareError=true;Navigate(11);
            LabCheck(ActionButton(content,L.T("Update"))==null && Controls<TextBlock>(content).Any(t=>t.Text.Contains("WinGet")),
                "missing WinGet cannot offer an install");
            clock.Stop();
        }
    }
}
