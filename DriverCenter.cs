using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal sealed class DriverRow
    {
        internal string Name, Provider, Version, Group;
        internal DateTime Date;
        internal static List<DriverRow> Inventory()
        {
            var result=new List<DriverRow>();
            const string query="SELECT DeviceName,DriverProviderName,DriverVersion,DeviceClass,DriverDate FROM Win32_PnPSignedDriver";
            var options=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(15),Rewindable=false};
            using(var reader=new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"),new ObjectQuery(query),options))
            using(var rows=reader.Get())
            foreach(ManagementBaseObject entry in rows)
            using(entry)
            {
                var row=new DriverRow{Name=Convert.ToString(entry["DeviceName"]).Trim(),Provider=Convert.ToString(entry["DriverProviderName"]),
                    Version=Convert.ToString(entry["DriverVersion"]),Group=Convert.ToString(entry["DeviceClass"])};
                if(row.Name.Length==0 || row.Version.Length==0)continue;
                try{row.Date=ManagementDateTimeConverter.ToDateTime(Convert.ToString(entry["DriverDate"]));}catch(ArgumentException){}
                result.Add(row);
            }
            return result.GroupBy(d=>new{d.Name,d.Provider,d.Version,d.Group}).Select(g=>g.First())
                .OrderBy(d=>d.Provider=="Microsoft").ThenBy(d=>d.Name).ToList();
        }
        internal bool Matches(string term)
        {
            return (Name+" "+Provider+" "+Group+" "+Version).IndexOf(term.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
        }
    }

    internal sealed class DriverOffers
    {
        internal const string Query="IsInstalled=0 and IsHidden=0 and Type='Driver'";
        internal readonly List<string> Titles=new List<string>();
        internal int Code;
        internal DateTime Checked=DateTime.Now;
        internal bool Complete {get{return Code==2;}}
        private static void Release(object value)
        {
            if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);
        }

        // Read-only WUA search, using the update service configured on this PC.
        // Downloads, EULAs, installation and restart decisions stay in Windows Settings.
        internal static DriverOffers Search()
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
                for(int i=0;i<count;i++)
                {
                    dynamic item=items[i];
                    try{
                        if((int)item.Type==2 && !(bool)item.IsHidden && !(bool)item.IsInstalled)
                            offers.Titles.Add((string)item.Title);
                    }finally{Release((object)item);}
                }
                return offers;
            }
            finally
            {
                Release((object)items);Release((object)result);Release((object)searcher);Release((object)session);
            }
        }
    }

    internal partial class MainWindow
    {
        private bool drivers, readingDrivers, checkingDrivers, slowSearch;
        private List<DriverRow> localDrivers;
        private DriverOffers offers;
        private string driverTerm="";
        private int driverPage;
        private void ShowDrivers()
        {
            if(working)return;
            drivers=true;installedView=remnants=false;
            Navigate(3);
            if(localDrivers==null && !readingDrivers)ReadDrivers();
        }
        private async void ReadDrivers()
        {
            if(readingDrivers || closing)return;
            readingDrivers=true;Render(false);
            try{localDrivers=await Task.Run(()=>DriverRow.Inventory());}
            catch(Exception){localDrivers=new List<DriverRow>();}
            finally{
                readingDrivers=false;
                if(!closing && page==3 && drivers)Render(false);
            }
        }
        private async void FindDrivers()
        {
            if(checkingDrivers || closing || working)return;
            checkingDrivers=true;slowSearch=false;offers=null;Render(true);
            try
            {
                var work=Task.Run(()=>DriverOffers.Search());
                if(await Task.WhenAny(work,Task.Delay(60000))!=work){
                    slowSearch=true;
                    if(!closing && page==3 && drivers)Render(false);
                }
                offers=await work;
            }
            catch(Exception){offers=new DriverOffers();}
            finally{
                checkingDrivers=slowSearch=false;
                if(!closing && page==3 && drivers)Render(true);
            }
        }

        private void DriversPage()
        {
            var start=Ui.Button(checkingDrivers?L.T("Scanning…"):L.T("Check drivers"),FindDrivers,"\uE721",true);
            start.IsEnabled=!checkingDrivers;
            actions.Children.Add(start);
            var settings=Ui.Button(L.T("Optional updates"),delegate{Launch("ms-settings:windowsupdate-optionalupdates");},"\uE8A7");
            var center=Ui.Button("Windows Update",delegate{Launch("ms-settings:windowsupdate");},"\uE8A7",false,true);
            var panel=Ui.Stack(Ui.Pair(Ui.Text(L.T("Driver updates"),19,Ui.White,true),Ui.Badge("Windows Update",Ui.Mint)),
                Ui.Space(Ui.Paragraph(L.T("Check drivers contacts the Windows update service. Review available drivers and install them in Windows. Optional updates may be older."),13),0,7));
            if(checkingDrivers)
            {
                panel.Children.Add(Ui.Space(new ProgressBar{IsIndeterminate=true,Height=4,Foreground=Ui.Brush(Ui.Mint)},0,12));
                if(slowSearch)panel.Children.Add(Ui.Space(Ui.Paragraph(L.T("Windows is still checking. You can use other tabs."),13),0,9));
            }
            if(offers!=null)
            {
                panel.Children.Add(Ui.Rule());
                string state=!offers.Complete ? L.T("Check incomplete. Review Windows Update.") : offers.Titles.Count==0 ?
                    L.T("Windows returned no driver offers.") : L.F("Available drivers · {0}",offers.Titles.Count);
                panel.Children.Add(Ui.Pair(Ui.Paragraph(state,15,offers.Complete?Ui.Mint:Ui.Amber),Ui.Text(offers.Checked.ToString("g",L.Culture),13,Ui.Muted)));
                foreach(var title in offers.Titles)
                    panel.Children.Add(Ui.Space(Ui.Paragraph("•   "+title,14,Ui.White),0,10));
            }
            panel.Children.Add(Ui.Space(Ui.Inline(settings,Ui.Space(center,12)),0,14));
            content.Children.Add(Ui.Space(Ui.Box(panel,"#153139",18,15,"#2E4857"),0,0,0,14));
            var input=new TextBox{Text=driverTerm,Width=190,Padding=new Thickness(8,5,8,5),CaretBrush=Ui.Brush(Ui.Mint),Foreground=Ui.Brush(Ui.White),
                Background=Ui.Brush("#10151D"),BorderBrush=Ui.Brush(Ui.Line),ToolTip=L.T("Search")};
            var refreshList=Ui.Button(L.T("Refresh"),ReadDrivers,"\uE72C",false,true);
            refreshList.IsEnabled=!readingDrivers;
            var count=Ui.Text("",15,Ui.White,true);
            var body=Ui.Stack();
            Action draw=null;
            draw=delegate{
                body.Children.Clear();
                var rows=(localDrivers??new List<DriverRow>()).Where(d=>d.Matches(driverTerm)).ToArray();
                count.Text=L.T("Installed drivers")+"  ·  "+rows.Length;
                if(readingDrivers||rows.Length==0){
                    body.Children.Add(Ui.Space(Ui.Paragraph(readingDrivers?L.T("Scanning…"):localDrivers==null||localDrivers.Count==0?L.T("Unavailable"):L.T("No items in this view.")),0,15));return;
                }
                driverPage=Math.Min(driverPage,(rows.Length-1)/20);
                if(rows.Length>20)
                {
                    var prev=Ui.Button(L.T("Previous"),delegate{driverPage--;draw();});
                    var next=Ui.Button(L.T("Next"),delegate{driverPage++;draw();});
                    prev.IsEnabled=driverPage>0;next.IsEnabled=(driverPage+1)*20<rows.Length;
                    body.Children.Add(Ui.Space(Ui.Pair(Ui.Text((driverPage+1)+" / "+((rows.Length+19)/20),13,Ui.Muted),Ui.Inline(prev,Ui.Space(next,6))),0,12));
                }
                foreach(var row in rows.Skip(driverPage*20).Take(20))
                {
                    var name=Ui.Text(row.Name,14,Ui.White,true);name.ToolTip=name.Text;
                    var version=Ui.Text(row.Version,14,Ui.Mint,true);
                    var line=Ui.Pair(Ui.Stack(name,Ui.Space(Ui.Text(row.Provider+"   ·   "+row.Group,13,Ui.Muted),0,4)),
                        Ui.Stack(version,Ui.Space(Ui.Text(row.Date==DateTime.MinValue?"—":row.Date.ToString("d",L.Culture),13,Ui.Muted),0,4)));
                    body.Children.Add(Ui.Rule());body.Children.Add(line);
                }
            };
            input.TextChanged+=delegate{driverPage=0;driverTerm=input.Text;draw();}; draw();
            content.Children.Add(Ui.Box(Ui.Stack(Ui.Pair(count,Ui.Inline(Ui.Text(L.T("Search"),13,Ui.Muted),Ui.Space(input,8),Ui.Space(refreshList,8))),body)));
        }
    }
}
