using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal enum InstallStatus
    {
        Failed=30, Done, Restart, Cancelled, Changed, Busy, RestartFirst, DownloadFailed,
        License, WindowsOnly, CheckFailed, Denied, VerifyAgain, BackupFailed, NoSpace, BackupDenied
    }

    internal class DriverPackage
    {
        public Guid Id;
        public int Revision, Action;
        public string Title, Group, Model, Provider, License, Hardware;
        internal DriverRow Device;
        internal string Target{get{return DriverMatch.Target(Title);}}
        internal bool Eligible{get{return Supported && !string.IsNullOrEmpty(Hardware) && DriverMatch.Exportable(Device) &&
            DriverMatch.Newer(Device,Target,Date);}}
        public DateTime Date;
        public long Bytes;
        public bool Beta, LicenseNeeded;
        internal bool Supported
        {
            get
            {
                return Id!=Guid.Empty && Revision>0 && !string.IsNullOrWhiteSpace(Title)
                    && !string.IsNullOrWhiteSpace(Group) && !Beta && (Action==1 || Action==4)
                    && (!LicenseNeeded || !string.IsNullOrWhiteSpace(License))
                    && !new[]{"firmware","bios","uefi","microcode"}.Any(k=>
                        (Title+" "+Group+" "+Model).IndexOf(k,StringComparison.OrdinalIgnoreCase)>=0);
            }
        }
        // Bind the review, including any terms shown, to the exact offered revision.
        public string Ticket
        {
            get
            {
                var data=string.Join("\n",Id.ToString("D"),Revision.ToString(CultureInfo.InvariantCulture),
                    Action.ToString(CultureInfo.InvariantCulture),Title,Group,Model,Provider,LicenseNeeded?License:"",Hardware,
                    Device==null?"":string.Join("\n",Device.Instance,Device.Inf,Device.Version));
                using(var sha=SHA256.Create())
                    return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data))).Replace("-","");
            }
        }
        internal static DriverPackage Read(dynamic update)
        {
            if((int)update.Type!=2 || (bool)update.IsHidden || (bool)update.IsInstalled)return null;
            dynamic identity=update.Identity;
            try{
                var result=new DriverPackage {Id=Guid.Parse((string)identity.UpdateID),Revision=(int)identity.RevisionNumber,
                    Title=(string)update.Title, Beta=(bool)update.IsBeta,Action=(int)update.DeploymentAction,
                    Bytes=Convert.ToInt64(update.MaxDownloadSize),LicenseNeeded=!(bool)update.EulaAccepted};
                try{
                    result.Group=(string)update.DriverClass;
                    result.Hardware=(string)update.DriverHardwareID;
                    result.Model=(string)update.DriverModel;
                    result.Provider=(string)update.DriverProvider;
                    result.Date=(DateTime)update.DriverVerDate;
                }catch(COMException){}catch(Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}
                if(result.LicenseNeeded)result.License=(string)update.EulaText;
                return result;
            }finally{DriverOffers.Release((object)identity);}
        }
    }

    internal sealed class DriverOffers
    {
        internal const string Query="IsInstalled=0 and IsHidden=0 and Type='Driver'";
        internal readonly List<DriverPackage> Items=new List<DriverPackage>();
        internal int Code;
        internal DateTime Checked=DateTime.Now;
        internal bool Complete {get{return Code==2;}}
        internal static void Release(object value)
        {
            if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);
        }

        internal static DriverOffers Search() {return Visit(null,null);}
        internal static DriverOffers Visit(string ticket,Action<object,object,DriverPackage> install)
        {
            dynamic session=null,searcher=null,result=null,items=null;
            try
            {
                session=Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session",true));
                session.ClientApplicationID="Nabiz";
                searcher=session.CreateUpdateSearcher();
                searcher.Online=true;
                result=searcher.Search(Query);
                var offers=new DriverOffers{Code=(int)result.ResultCode};
                if(offers.Code!=2 && offers.Code!=3)return offers;
                items=result.Updates;
                int count=(int)items.Count;
                List<DriverMatch> devices=new List<DriverMatch>();
                if(count>0)try{devices=DriverMatch.Inventory();}catch(System.Management.ManagementException){}
                for(int i=0;i<count;i++)
                {
                    dynamic item=items[i];
                    try{
                        DriverPackage package=DriverPackage.Read(item);
                        if(package==null)continue;
                        package.Device=DriverMatch.Unique(package.Hardware,devices,DeviceProperties.Refresh);
                        offers.Items.Add(package);
                        if(install!=null && offers.Complete && package.Eligible && package.Ticket==ticket){
                            install((object)session,(object)item,package);
                            break;
                        }
                    }finally{Release((object)item);}
                }
                return offers;
            }
            finally{
                Release((object)items);Release((object)result);Release((object)searcher);Release((object)session);
            }
        }
    }

    internal static class DriverWorker
    {
        internal static string SessionName(Guid id,string ticket){return @"Local\Nabiz.Driver."+id.ToString("N")+"."+ticket;}
        internal static bool Arguments(string[] args)
        {
            Guid id;
            return args.Length==3 && args[0]=="--install-driver" && Guid.TryParseExact(args[1],"N",out id) && id!=Guid.Empty &&
                args[2].Length==64 && args[2].All(c=>"0123456789ABCDEF".IndexOf(c)>=0);
        }
        public static InstallStatus Request(DriverPackage driver,Action<string> stage)
        {
            if(!driver.Eligible)return InstallStatus.WindowsOnly;
            stage("Backing up and verifying…");
            try{
                DriverVault.Export(driver.Device);
            }catch(UnauthorizedAccessException){return InstallStatus.BackupDenied;}
            catch(System.IO.IOException ex){return ex.Message=="Space"?InstallStatus.NoSpace:InstallStatus.BackupFailed;}
            catch(Exception){return InstallStatus.BackupFailed;}
            stage("Checking the offer again…");
            var nonce=Guid.NewGuid();
            var name=SessionName(nonce,driver.Ticket);
            var path=Assembly.GetExecutingAssembly().Location;
            var info=new ProcessStartInfo(path,"--install-driver "+nonce.ToString("N")+" "+driver.Ticket){
                Verb="runas",UseShellExecute=true,WorkingDirectory=Environment.SystemDirectory
            };
            try{
                using(var live=new EventWaitHandle(true,EventResetMode.ManualReset,name))
                using(var download=new EventWaitHandle(false,EventResetMode.AutoReset,name+".get"))
                using(var install=new EventWaitHandle(false,EventResetMode.AutoReset,name+".apply"))
                using(var child=Process.Start(info))
                {
                    if(child==null)return InstallStatus.Failed;
                    stage("Checking the offer again…");
                    while(!child.WaitForExit(300))
                    {
                        if(download.WaitOne(0))stage("Downloading…");
                        if(install.WaitOne(0))stage("Installing…");
                    }
                    if(Enum.IsDefined(typeof(InstallStatus),child.ExitCode)){
                        var status=(InstallStatus)child.ExitCode;
                        if(status==InstallStatus.Done){
                            stage("Checking the result…");
                            for(int i=0;i<5;i++){
                                var current=DriverMatch.Active(driver.Device.Instance);
                                if(current!=null && current.Problem==0 && DriverMatch.Same(current.Version,driver.Target))return status;
                                Thread.Sleep(400);
                            }
                            return InstallStatus.VerifyAgain;
                        }
                        return status;
                    }
                    return InstallStatus.Failed;
                }
            }catch(System.ComponentModel.Win32Exception ex){return ex.NativeErrorCode==1223?InstallStatus.Cancelled:InstallStatus.Denied;}
        }

        // The short-lived elevated entry point only accepts a fresh WUA offer.
        // No paths, commands, external packages or server overrides from the caller.
        public static int Run(string[] args)
        {
            if(!Arguments(args))return (int)InstallStatus.Denied;
            try{
                using(var user=WindowsIdentity.GetCurrent())
                    if(!new WindowsPrincipal(user).IsInRole(WindowsBuiltInRole.Administrator))return (int)InstallStatus.Denied;
                var name=SessionName(Guid.Parse(args[1]),args[2]);
                using(var alive=EventWaitHandle.OpenExisting(name))
                using(var download=EventWaitHandle.OpenExisting(name+".get"))
                using(var install=EventWaitHandle.OpenExisting(name+".apply"))
                using(var guard=new Mutex(false,@"Local\Nabiz.Driver.One"))
                {
                    if(!alive.WaitOne(0)||!guard.WaitOne(0))return (int)InstallStatus.Busy;
                    try{
                        var status=InstallStatus.Changed;
                        var scan=DriverOffers.Visit(args[2],(session,item,package)=>{
                            if(!DriverVault.Unchanged(package.Device,DriverMatch.Active(package.Device.Instance))){
                                status=InstallStatus.Changed;return;
                            }
                            status=Apply(session,item,package,args[2],()=>download.Set(),()=>install.Set(),CreateCollection,ReviewTerms);
                        });
                        return (int)(scan.Complete?status:InstallStatus.CheckFailed);
                    }finally{guard.ReleaseMutex();}
                }
            }catch(UnauthorizedAccessException){return (int)InstallStatus.Denied;}
            catch(COMException ex){return (int)(ex.ErrorCode==unchecked((int)0x80070005)?InstallStatus.Denied:InstallStatus.Failed);}
            catch(Exception){return (int)InstallStatus.Failed;}
        }

        private static bool ReviewTerms(DriverPackage package)
        {
            var panel=new DockPanel{Margin=new Thickness(20)};
            var window=new Window{Title="Nabız   ·   "+L.T("Driver license"),Content=panel,Width=670,Height=540,
                MinWidth=360,MinHeight=280,WindowStartupLocation=WindowStartupLocation.CenterScreen};
            var title=new TextBlock{Text=package.Title,TextWrapping=TextWrapping.Wrap,FontSize=17,Margin=new Thickness(0,0,0,14)};
            var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,14,0,0)};
            var cancel=new Button{Content=L.T("Cancel"),Padding=new Thickness(16,7,16,7),IsCancel=true,IsDefault=true};
            var accept=new Button{Content=L.T("Accept and install"),Padding=new Thickness(16,7,16,7),Margin=new Thickness(12,0,0,0)};
            accept.Click+=delegate{window.DialogResult=true;};
            controls.Children.Add(cancel);controls.Children.Add(accept);
            DockPanel.SetDock(title,Dock.Top);DockPanel.SetDock(controls,Dock.Bottom);
            panel.Children.Add(title);panel.Children.Add(controls);
            panel.Children.Add(new TextBox{Text=package.License,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(9),FontSize=14});
            return window.ShowDialog()==true;
        }
        private static object CreateCollection(){return Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl",true));}
        internal static InstallStatus Apply(dynamic session,dynamic item,DriverPackage pkg,string ticket,Action getting,
            Action applying,Func<object> collection,Func<DriverPackage,bool> consent)
        {
            if(!pkg.Supported||pkg.Ticket!=ticket || (bool)item.IsInstalled || (bool)item.IsHidden || (int)item.Type!=2)
                return InstallStatus.Changed;
            dynamic list=null,downloader=null,installer=null,download=null,installed=null,detail=null;
            try{
                installer=session.CreateUpdateInstaller();
                if((bool)installer.IsBusy)return InstallStatus.Busy;
                if((bool)installer.RebootRequiredBeforeInstallation)return InstallStatus.RestartFirst;
                if(!(bool)item.EulaAccepted){
                    if(!pkg.LicenseNeeded || string.IsNullOrWhiteSpace(pkg.License) || (string)item.EulaText!=pkg.License)
                        return InstallStatus.License;
                    if(!consent(pkg))return InstallStatus.Cancelled;
                    item.AcceptEula();
                    if(!(bool)item.EulaAccepted)return InstallStatus.License;
                }
                list=collection();
                list.Add(item);
                if((int)list.Count!=1)return InstallStatus.Changed;
                if(!(bool)item.IsDownloaded)
                {
                    getting();
                    downloader=session.CreateUpdateDownloader();
                    downloader.Updates=list;
                    download=downloader.Download();
                    if((int)download.ResultCode!=2 || !(bool)item.IsDownloaded)return InstallStatus.DownloadFailed;
                }
                if((bool)item.IsInstalled|| (bool)item.IsHidden)return InstallStatus.Changed;
                if((bool)installer.IsBusy)return InstallStatus.Busy;
                if((bool)installer.RebootRequiredBeforeInstallation)return InstallStatus.RestartFirst;
                applying();
                installer.Updates=list;
                installed=installer.Install();
                detail=installed.GetUpdateResult(0);
                if((int)installed.ResultCode==5 || (int)detail.ResultCode==5)return InstallStatus.Cancelled;
                if((int)installed.ResultCode!=2 || (int)detail.ResultCode!=2 || (int)detail.HResult<0)return InstallStatus.Failed;
                return (bool)installed.RebootRequired || (bool)detail.RebootRequired ? InstallStatus.Restart:InstallStatus.Done;
            }finally{
                DriverOffers.Release((object)detail);DriverOffers.Release((object)installed);DriverOffers.Release((object)download);
                DriverOffers.Release((object)installer);DriverOffers.Release((object)downloader);DriverOffers.Release((object)list);
            }
        }
    }
}
