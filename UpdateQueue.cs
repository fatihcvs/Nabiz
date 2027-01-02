using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal sealed class InstallChoice
    {
        internal DriverPackage Driver;
        internal SoftwareOffer App;
        internal bool Selected=true;
        internal bool IsDriver{get{return Driver!=null;}}
        internal string Name{get{return IsDriver?Driver.Title:App.Name;}}
        internal string Before{get{return IsDriver?Driver.Device.Version:App.Current;}}
        internal string After{get{return IsDriver?Driver.Target:App.Available;}}
        internal string Label{get{return Name+"   ·   "+Before+"  →  "+After;}}
    }

    internal partial class MainWindow
    {
        private List<InstallChoice> preview;
        private bool queueStop;
        private int queueTotal,queueIndex;
        private readonly List<Tuple<string,InstallStatus>> receipts=new List<Tuple<string,InstallStatus>>();
        private Func<bool> confirmBackup=null;
        private List<InstallChoice> EligibleUpdates(bool driver)
        {
            var rows=new List<InstallChoice>();
            if(driver && offers!=null && offers.Complete){
                var ready=offers.Items.Where(x=>x.Eligible && !skippedDrivers.Contains(x.Ticket));
                // Never choose between two different offers targeting the same device automatically.
                foreach(var group in ready.GroupBy(x=>x.Device.Instance,StringComparer.OrdinalIgnoreCase))
                    if(group.Count()==1)rows.Add(new InstallChoice{Driver=group.First()});
            }else if(!driver && software!=null){
                foreach(var group in software.Items.Where(x=>x.Valid && !skippedApps.Contains(SkippedOffers.Key(x)))
                    .GroupBy(x=>x.Id,StringComparer.OrdinalIgnoreCase))
                    if(group.Count()==1)rows.Add(new InstallChoice{App=group.First()});
            }
            return rows;
        }
        private void DrawQueueControls(bool driver,StackPanel header)
        {
            var eligible=EligibleUpdates(driver);
            var all=Ui.Button(L.T("Update all"),delegate{
                if(packageBusy || working || page!=(driver?10:11))return;
                preview=EligibleUpdates(driver);
                if(preview.Count==0)preview=null;
                Render(true);
            },"\uE896");
            all.IsEnabled=!packageBusy && eligible.Count>0 && preview==null;
            all.ToolTip=L.F("Eligible for the queue · {0}",eligible.Count);
            actions.Children.Insert(0,Ui.Space(all,0,0,8));
            if(applyingPackage && queueTotal>1){
                var stop=Ui.Button(queueStop?L.T("Stopping after this item…"):L.T("Stop after this item"),delegate{
                    queueStop=true;Render(false);
                },"\uE71A",false,true);
                stop.IsEnabled=!queueStop;
                header.Children.Add(Ui.Space(Ui.Pair(Ui.Text(queueIndex+" / "+queueTotal,14,Ui.White,true),stop),0,8));
            }
            if(preview!=null && preview[0].IsDriver==driver){
                var current=preview;
                header.Children.Add(Ui.Rule());
                header.Children.Add(Ui.Paragraph(L.T("Review the queue. Close affected apps. The queue stops on an error, cancellation or restart request."),14,Ui.White));
                if(driver)header.Children.Add(Ui.Space(Ui.Paragraph(L.T("Each driver will be backed up and verified before installation. Only unambiguous, newer offers are included."),13,Ui.Amber),0,5));
                var selected=Ui.Text("",14,Ui.Mint,true);
                var start=Ui.Button(driver?L.T("Back up and update"):L.T("Start updates"),delegate{
                    if(preview!=current || packageBusy || working)return;
                    var chosen=current.Where(x=>x.Selected).ToList();
                    if(chosen.Count==0)return;
                    preview=null;RunPackages(chosen);
                },"\uE73E",true);
                Action sync=delegate{
                    var count=current.Count(x=>x.Selected);
                    selected.Text=count+" / "+current.Count;
                    start.IsEnabled=count>0 && !packageBusy;
                };
                foreach(var row in current){
                    var chosen=row;
                    var check=new CheckBox{IsChecked=row.Selected,Content=Ui.Text(row.Label,13,Ui.White),ToolTip=row.Label};
                    System.Windows.Automation.AutomationProperties.SetName(check,row.Label);
                    check.Click+=delegate{chosen.Selected=check.IsChecked==true;sync();};
                    header.Children.Add(Ui.Space(check,0,10));
                }
                var cancel=Ui.Button(L.T("Cancel"),delegate{preview=null;Render(true);});
                header.Children.Add(Ui.Space(Ui.Pair(selected,Ui.Inline(cancel,Ui.Space(start,10))),0,16));
                sync();
            }
            if(!applyingPackage && packagePage==page && receipts.Count>0 && queueTotal>1){
                header.Children.Add(Ui.Rule());
                header.Children.Add(Ui.Paragraph(L.F("Processed {0} of {1} · Not started {2}",receipts.Count,queueTotal,queueTotal-receipts.Count),14,Ui.White));
                foreach(var receipt in receipts)
                    header.Children.Add(Ui.Paragraph(receipt.Item1+"   ·   "+ResultText(receipt.Item2),13,receipt.Item2==InstallStatus.Done?Ui.Mint:Ui.Amber));
            }
        }
        private bool StillListed(InstallChoice item)
        {
            if(item.IsDriver)return offers!=null && offers.Complete && offers.Items.Contains(item.Driver) &&
                item.Driver.Eligible && !skippedDrivers.Contains(item.Driver.Ticket);
            return item.App!=null && software!=null && software.Items.Contains(item.App) &&
                item.App.Valid && !skippedApps.Contains(SkippedOffers.Key(item.App));
        }
        private void ApplyPackage(DriverPackage driver,SoftwareOffer app)
        {
            if(packageBusy || closing || working || preview!=null || (driver==null)==(app==null))return;
            var choice=new InstallChoice{Driver=driver,App=app};
            if(page!=(choice.IsDriver?10:11) || !StillListed(choice))return;
            if(driver!=null && !(confirmBackup!=null?confirmBackup():
                Confirm(L.T("Back up and update"),choice.Label+"\n\n"+L.T("Each driver will be backed up and verified before installation. Only unambiguous, newer offers are included."))))return;
            RunPackages(new List<InstallChoice>{choice});
        }
        private async void RunPackages(List<InstallChoice> choices)
        {
            if(packageBusy || closing || working || choices.Count==0 || choices.Any(x=>!StillListed(x)))return;
            packagePage=page;packageResult=null;applyingPackage=true;
            queueStop=false;queueIndex=0;queueTotal=choices.Count;receipts.Clear();
            bool refreshInventory=false;
            try{
                foreach(var task in choices){
                    if(queueStop || closing)break;
                    var item=task;
                    int ordinal=++queueIndex;
                    packageName=item.Name;packageStage="Checking the offer again…";
                    Render(true);
                    IProgress<string> progress=new Progress<string>(stage=>{
                        if(!applyingPackage || closing || queueIndex!=ordinal)return;
                        packageStage=stage;
                        if(page==10 || page==11)Render(false);
                    });
                    InstallStatus status;
                    try{
                        status=!StillListed(item)?InstallStatus.Changed:await Task.Run(()=>item.IsDriver?
                            driverInstall(item.Driver,progress.Report):softwareInstall(item.App,progress.Report));
                    }catch(Exception){status=InstallStatus.Failed;}
                    packageResult=status;
                    receipts.Add(Tuple.Create(item.Name,status));
                    UpdateHistory.Record(item,status);
                    if(status==InstallStatus.Done || status==InstallStatus.Restart){
                        Journal.Add(item.IsDriver?7:8,1);
                        if(item.IsDriver){
                            offers.Items.RemoveAll(p=>p.Id==item.Driver.Id ||
                                (p.Device!=null && p.Device.Instance==item.Driver.Device.Instance));
                            if(offers.Items.Count==0)offers=null;
                        }else{
                            software.Items.Remove(item.App);
                            if(software.Items.Count==0)software=null;
                        }
                    }
                    if(item.IsDriver)refreshInventory=true;
                    if(status!=InstallStatus.Done){
                        if(status==InstallStatus.Changed || status==InstallStatus.VerifyAgain || status==InstallStatus.Restart){
                            if(item.IsDriver)offers=null;else software=null;
                        }
                        break;
                    }
                }
            }finally{
                applyingPackage=false;
                if(refreshInventory)localDrivers=null;
                if(!closing && page==10 && localDrivers==null && !readingDrivers)ReadDrivers();
                else if(!closing && (page==10 || page==11))Render(true);
            }
        }
    }
}
