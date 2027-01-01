using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private Func<DriverOffers> driverCheck=DriverOffers.Search;
        private Func<SoftwareCatalog> softwareCheck=SoftwareCatalog.Scan;
        private Func<DriverPackage,Action<string>,InstallStatus> driverInstall=DriverWorker.Request;
        private Func<SoftwareOffer,Action<string>,InstallStatus> softwareInstall=SoftwareCatalog.Install;
        private SoftwareCatalog software;
        private bool applyingPackage, checkingSoftware, softwareError;
        private bool packageBusy {get{return applyingPackage || checkingDrivers || checkingSoftware || downloading;}}
        private string packageName, packageStage;
        private InstallStatus? packageResult;
        private int packagePage;
        private readonly SkippedOffers skippedDrivers=new SkippedOffers(true),skippedApps=new SkippedOffers(false);
        private bool recoveryOpen;

        private void SetSkipped(bool driver,string key)
        {
            if(packageBusy || working || closing || page!=(driver?10:11))return;
            var list=driver?skippedDrivers:skippedApps;
            if(!(key==null?list.Clear():list.Set(key,true))){Tell(L.T("Could not save settings."));return;}
            Render(false);
        }

        private async void FindSoftware()
        {
            if(packageBusy || working || closing)return;
            software=null;softwareError=false;checkingSoftware=true;
            if(packagePage==11)packageResult=null;
            Render(true);
            try{software=await Task.Run(softwareCheck);}
            catch(Exception){softwareError=true;}
            finally{
                checkingSoftware=false;
                if(!closing && (page==10||page==11))Render(page==11);
            }
        }

        private void SoftwarePage(){DrawUpdates(false);}
        private void DrawUpdates(bool driver)
        {
            bool scanning=driver?checkingDrivers:checkingSoftware;
            bool error=driver?offers!=null && !offers.Complete:softwareError;
            bool checkedOnce=driver?offers!=null:software!=null;
            var excluded=driver?skippedDrivers:skippedApps;
            int total=checkedOnce?(driver?offers.Items.Count:software.Items.Count):0;
            int count=checkedOnce?(driver?offers.Items.Count(x=>!excluded.Contains(x.Ticket)):
                software.Items.Count(x=>!excluded.Contains(SkippedOffers.Key(x)))):0;
            var scanButton=Ui.Button(scanning?L.T("Scanning…"):driver?L.T("Check drivers"):L.T("Check software"),
                driver?(Action)FindDrivers:FindSoftware,"\uE721",true);
            scanButton.IsEnabled=!packageBusy;
            actions.Children.Add(scanButton);

            var source=driver?"Windows Update":"WinGet";
            string title=driver?L.T("Driver updates"):L.T("Software updates");
            var header=Ui.Stack(Ui.Pair(Ui.Text(title,19,Ui.White,true),Ui.Badge(source,Ui.Mint)));
            string note=driver?L.T("Optional drivers can be older. Update only if needed. Windows may ask for administrator approval."):
                L.T("Save your work and close the app first. WinGet checks supported apps. The installer may ask for approval.");
            header.Children.Add(Ui.Space(Ui.Paragraph(note,13),0,7));
            if(scanning || applyingPackage)
            {
                header.Children.Add(Ui.Space(new ProgressBar{IsIndeterminate=true,Height=4,Foreground=Ui.Brush(Ui.Mint)},0,12));
                if(slowSearch)header.Children.Add(Ui.Space(Ui.Paragraph(L.T("Windows is still checking. You can use other tabs."),13),0,9));
            }
            if(applyingPackage || (packageResult.HasValue && page==packagePage))
            {
                bool ok=packageResult==InstallStatus.Done;
                header.Children.Add(Ui.Space(Ui.Paragraph(packageName+"   ·   "+(applyingPackage?L.T(packageStage):ResultText(packageResult.Value)),
                    14,ok || applyingPackage?Ui.Mint:Ui.Amber),0,12));
            }
            if(driver){
                var settings=Ui.Button(L.T("Optional updates"),delegate{Launch("ms-settings:windowsupdate-optionalupdates");},"\uE8A7",false,true);
                var center=Ui.Button("Windows Update",delegate{Launch("ms-settings:windowsupdate");},"\uE8A7",false,true);
                var help=Ui.Button(L.T("Driver recovery"),delegate{recoveryOpen=!recoveryOpen;Render(false);},
                    recoveryOpen?"\uE70E":"\uE70D",false,true);
                var links=new WrapPanel();
                links.Children.Add(settings);links.Children.Add(Ui.Space(center,12));links.Children.Add(Ui.Space(help,12));
                header.Children.Add(Ui.Space(links,0,8));
                if(recoveryOpen){
                    header.Children.Add(Ui.Space(Ui.Paragraph(L.T("In Device Manager, open the device properties and choose Driver → Roll Back Driver. This option requires a previous driver and administrator access."),13,Ui.White),0,7));
                    var manager=Ui.Button(L.T("Device Manager"),delegate{
                        Launch(System.IO.Path.Combine(Environment.SystemDirectory,"devmgmt.msc"));
                    },"\uE8A7",false,true);
                    var log=Ui.Button(L.T("Update history"),delegate{Launch("ms-settings:windowsupdate-history");},"\uE81C",false,true);
                    header.Children.Add(Ui.Space(Ui.Inline(manager,Ui.Space(log,12)),0,6));
                }
            }else{
                var installed=Ui.Button(L.T("Installed apps"),delegate{remnants=false;installedView=true;Navigate(3);},"\uE71D",false,true);
                var historyButton=Ui.Button(L.T("Maintenance history"),delegate{eventTab=1;Navigate(4);},"\uE81C",false,true);
                header.Children.Add(Ui.Space(Ui.Inline(installed,Ui.Space(historyButton,12)),0,8));
            }
            if(excluded.Count>0){
                var reset=Ui.Button(L.F("Show skipped versions again · {0}",excluded.Count),delegate{SetSkipped(driver,null);},"\uE7A7",false,true);
                reset.IsEnabled=!packageBusy;reset.HorizontalAlignment=HorizontalAlignment.Left;
                header.Children.Add(Ui.Space(reset,0,7));
            }
            if(error)header.Children.Add(Ui.Space(Ui.Paragraph(driver?L.T("Check incomplete. Review Windows Update."):
                L.T("WinGet check failed. Update App Installer and check your connection."),14,Ui.Amber),0,10));
            else if(checkedOnce){
                var stamp=(driver?offers.Checked:software.Checked).ToString("g",L.Culture);
                string label=count>0?(driver?L.F("Available drivers · {0}",count):L.F("Available updates · {0}",count)):
                    total>0?L.T("All listed versions were skipped."):driver?L.T("Windows returned no driver offers."):L.T("No matching WinGet updates.");
                header.Children.Add(Ui.Rule());
                header.Children.Add(Ui.Pair(Ui.Paragraph(label,15,Ui.Mint),Ui.Text(stamp,13,Ui.Muted)));
                if(!driver && software.Skipped>0)header.Children.Add(Ui.Space(Ui.Paragraph(L.F("Unclear matches skipped · {0}",software.Skipped),13,Ui.Amber),0,5));
            }
            var box=Ui.Box(header,"#153139",18,15,"#2E4857");
            box.Background=new LinearGradientBrush(Ui.Brush("#153139").Color,Ui.Brush("#1A2A44").Color,16);
            content.Children.Add(Ui.Space(box,0,0,0,14));
            if(!checkedOnce || error || count==0)return;
            var rows=Ui.Stack();
            if(driver)foreach(var offer in offers.Items){
                var item=offer;
                if(excluded.Contains(item.Ticket))continue;
                var meta=new[]{item.Group,item.Date.Year>1900?item.Date.ToString("d",L.Culture):null,item.Bytes>0?Format.Size(item.Bytes):null};
                var details=Ui.Paragraph(string.Join("   ·   ",meta.Where(m=>!string.IsNullOrWhiteSpace(m))),13,Ui.Muted);
                var line=Ui.Stack();
                if(!string.IsNullOrWhiteSpace(item.Model) && item.Title.IndexOf(item.Model,StringComparison.OrdinalIgnoreCase)<0)
                    line.Children.Add(Ui.Paragraph(item.Model,13,Ui.White));
                if(item.Action==4){
                    var grid=Ui.Columns(0,-1);
                    Ui.Place(grid,Ui.Badge(L.T("Optional"),Ui.Amber),0);Ui.Place(grid,Ui.Space(details,9),1);
                    line.Children.Add(grid);
                }else line.Children.Add(details);
                AddPackage(rows,item.Title,line,item.Supported,delegate{ApplyPackage(item,null);},true,item.Ticket);
            }
            else foreach(var offer in software.Items){
                var item=offer;
                if(excluded.Contains(SkippedOffers.Key(item)))continue;
                var line=new WrapPanel();
                line.Children.Add(Ui.Text(item.Current,13,Ui.Muted));
                line.Children.Add(Ui.Space(Ui.Icon("\uE72A",12,Ui.Muted),10,0,10));
                line.Children.Add(Ui.Text(item.Available,14,Ui.Mint,true));
                var text=Ui.Text(item.Id,12,Ui.Muted);text.ToolTip=item.Id;
                AddPackage(rows,item.Name,Ui.Stack(line,Ui.Space(text,0,3)),item.Valid,delegate{ApplyPackage(null,item);},false,SkippedOffers.Key(item));
            }
            content.Children.Add(Ui.Space(Ui.Box(rows,Ui.CardColor,17,14),0,0,0,14));
        }

        private void AddPackage(StackPanel rows,string title,FrameworkElement info,bool supported,Action install,bool driver,string key)
        {
            if(rows.Children.Count!=0)rows.Children.Add(Ui.Rule());
            var label=Ui.Paragraph(title,15,Ui.White);label.FontWeight=FontWeights.SemiBold;
            var icon=Ui.Box(Ui.Icon(driver?"\uE950":"\uE8A9",19,driver?Ui.Mint:Ui.Colors[2]),driver?"#1C3737":"#173040",10,11,Ui.Clear);
            icon.VerticalAlignment=VerticalAlignment.Center;
            var grid=Ui.Columns(54,-1,0);
            Ui.Place(grid,icon,0);icon.HorizontalAlignment=HorizontalAlignment.Left;
            Ui.Place(grid,Ui.Space(Ui.Stack(label,Ui.Space(info,0,4)),0,0,14),1);
            var button=supported?Ui.Button(L.T("Update"),install,"\uE896"):
                Ui.Button(L.T("Check in Windows"),delegate{Launch("ms-settings:windowsupdate-optionalupdates");},"\uE8A7",false,true);
            button.ToolTip=title;
            button.IsEnabled=!packageBusy;
            if(supported){
                var skip=Ui.Button(L.T("Skip this version"),delegate{SetSkipped(driver,key);},"",false,true);
                skip.IsEnabled=!packageBusy;
                skip.ToolTip=title;
                Ui.Place(grid,Ui.Stack(button,Ui.Space(skip,0,4)),2);
            }else Ui.Place(grid,button,2);
            rows.Children.Add(grid);
        }

        private async void ApplyPackage(DriverPackage driver,SoftwareOffer app)
        {
            if(packageBusy || closing || working || (driver==null)==(app==null))return;
            if(driver!=null?skippedDrivers.Contains(driver.Ticket):skippedApps.Contains(SkippedOffers.Key(app)))return;
            if(driver!=null && (page!=10 || !driver.Supported || offers==null || !offers.Complete || !offers.Items.Contains(driver)))return;
            if(app!=null && (page!=11 || !app.Valid || software==null || !software.Items.Contains(app)))return;
            packagePage=page;packageResult=null;applyingPackage=true;
            packageName=driver!=null?driver.Title:app.Name;
            packageStage="Checking the offer again…";
            Render(true);
            IProgress<string> progress=new Progress<string>(stage=>{
                if(!applyingPackage || closing)return;
                packageStage=stage;
                if(page==10 || page==11)Render(false);
            });
            try{
                packageResult=await Task.Run(()=>driver!=null?driverInstall(driver,progress.Report):softwareInstall(app,progress.Report));
            }catch(Exception){packageResult=InstallStatus.Failed;}
            finally{
                applyingPackage=false;
                if(packageResult==InstallStatus.Done || packageResult==InstallStatus.Restart){
                    Journal.Add(driver!=null?7:8,1);
                    if(driver!=null)localDrivers=null;
                }
                if(packageResult==InstallStatus.Done){
                    if(driver!=null){
                        offers.Items.RemoveAll(p=>p.Id==driver.Id);
                        if(offers.Items.Count==0)offers=null;
                    }else{
                        software.Items.Remove(app);
                        if(software.Items.Count==0)software=null;
                    }
                }else if(packageResult!=InstallStatus.Cancelled && packageResult!=InstallStatus.Denied){
                    if(driver!=null)offers=null;else software=null;
                }
                if(!closing && page==10 && localDrivers==null && !readingDrivers)ReadDrivers();
                else if(!closing && (page==10 || page==11))Render(true);
            }
        }

        private static string ResultText(InstallStatus result)
        {
            switch(result)
            {
                case InstallStatus.Done:return L.T("Update installed.");
                case InstallStatus.Restart:return L.T("Installed. Restart Windows to finish.");
                case InstallStatus.Cancelled:return L.T("Cancelled.");
                case InstallStatus.Busy:return L.T("Another installation is in progress.");
                case InstallStatus.RestartFirst:return L.T("Restart Windows before installing.");
                case InstallStatus.DownloadFailed:return L.T("Download failed. Try again later.");
                case InstallStatus.Denied:return L.T("Administrator approval required.");
                case InstallStatus.Changed:return L.T("The offer changed. Check again.");
                case InstallStatus.VerifyAgain:return L.T("Check again to verify the installed version.");
                case InstallStatus.WindowsOnly:case InstallStatus.License:case InstallStatus.CheckFailed:
                    return L.T("Check incomplete. Review Windows Update.");
                default:return L.T("Update failed. Check again or use the publisher’s installer.");
            }
        }
    }
}
