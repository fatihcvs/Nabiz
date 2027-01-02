using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal sealed class DriverRow
    {
        internal string Name, Provider, Version, Group,Inf,Instance;
        internal int Problem=-1;
        internal DateTime Date;
        internal static List<DriverRow> Inventory()
        {
            var result=new List<DriverRow>();
            const string query="SELECT DeviceID,DeviceName,DriverProviderName,DriverVersion,DeviceClass,DriverDate FROM Win32_PnPSignedDriver";
            var options=new EnumerationOptions{Timeout=TimeSpan.FromSeconds(15),Rewindable=false};
            using(var reader=new ManagementObjectSearcher(new ManagementScope(@"root\cimv2"),new ObjectQuery(query),options))
            using(var rows=reader.Get())
            foreach(ManagementBaseObject entry in rows)
            using(entry)
            {
                var row=new DriverRow{Name=Convert.ToString(entry["DeviceName"]).Trim(),Provider=Convert.ToString(entry["DriverProviderName"]),
                    Version=Convert.ToString(entry["DriverVersion"]),Group=Convert.ToString(entry["DeviceClass"])};
                if(row.Name.Length==0)continue;
                try{row.Date=ManagementDateTimeConverter.ToDateTime(Convert.ToString(entry["DriverDate"]));}catch(ArgumentException){}
                DeviceProperties.Refresh(Convert.ToString(entry["DeviceID"]),row);
                if(row.Version.Length!=0)result.Add(row);
            }
            return result.GroupBy(d=>new{d.Name,d.Provider,d.Version,d.Group,d.Instance}).Select(g=>g.First())
                .OrderBy(d=>d.Provider=="Microsoft").ThenBy(d=>d.Name).ToList();
        }
        internal bool Matches(string term)
        {
            return (Name+" "+Provider+" "+Group+" "+Version).IndexOf(term.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
        }
    }

    internal partial class MainWindow
    {
        private bool readingDrivers, checkingDrivers, slowSearch;
        private List<DriverRow> localDrivers;
        private DriverOffers offers;
        private string driverTerm="";
        private int driverPage;
        private void ShowDrivers()
        {
            if(working)return;
            Navigate(10);
        }
        private async void ReadDrivers()
        {
            if(readingDrivers || closing)return;
            readingDrivers=true;Render(false);
            try{localDrivers=await Task.Run(()=>DriverRow.Inventory());}
            catch(Exception){localDrivers=new List<DriverRow>();}
            finally{
                readingDrivers=false;
                if(!closing && page==10)Render(false);
            }
        }
        private async void FindDrivers()
        {
            if(packageBusy || closing || working)return;
            if(packagePage==10)packageResult=null;
            checkingDrivers=true;slowSearch=false;offers=null;Render(true);
            try
            {
                var work=Task.Run(driverCheck);
                if(await Task.WhenAny(work,Task.Delay(60000))!=work){
                    slowSearch=true;
                    if(!closing && page==10)Render(false);
                }
                offers=await work;
            }
            catch(Exception){offers=new DriverOffers();}
            finally{
                checkingDrivers=slowSearch=false;
                if(!closing && (page==10||page==11))Render(page==10);
            }
        }

        private void DriversPage()
        {
            DrawUpdates(true);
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
                    var details=Ui.Stack(version,Ui.Space(Ui.Text(row.Date==DateTime.MinValue?"—":row.Date.ToString("d",L.Culture),13,Ui.Muted),0,4));
                    var tools=Ui.Inline(details);
                    if(DriverMatch.Exportable(row)){
                        var backup=Ui.Button(L.T("Back up driver"),delegate{SaveDriver(row);},"\uE74E",false,true);
                        backup.IsEnabled=!packageBusy && preview==null;
                        tools.Children.Add(Ui.Space(backup,14));
                    }
                    var line=Ui.Pair(Ui.Stack(name,Ui.Space(Ui.Text(row.Provider+"   ·   "+row.Group,13,Ui.Muted),0,4)),tools);
                    body.Children.Add(Ui.Rule());body.Children.Add(line);
                }
            };
            input.TextChanged+=delegate{driverPage=0;driverTerm=input.Text;draw();}; draw();
            content.Children.Add(Ui.Box(Ui.Stack(Ui.Pair(count,Ui.Inline(Ui.Text(L.T("Search"),13,Ui.Muted),Ui.Space(input,8),Ui.Space(refreshList,8))),body)));
        }
    }
}
