using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal sealed class Journal
    {
        public DateTime Time;
        public int Kind, Count;
        public long Bytes;
        public long? Net;
        internal static bool Failed;
        internal static string[] Names {get{return new[]{L.T("Cleanup"),L.T("Move to Recycle Bin"),L.T("Duplicates"),L.T("Disable at sign-in"),L.T("Restore startup"),L.T("Uninstall request"),L.T("Folder moved to the Recycle Bin."),L.T("Driver updates"),L.T("Software updates")};}}
        internal static Dictionary<string,long> Free(IEnumerable<CleanItem> files)
        {
            try{return files.Select(x=>Path.GetPathRoot(x.Path)).Distinct(StringComparer.OrdinalIgnoreCase)
                .ToDictionary(path=>path,path=>new DriveInfo(path).AvailableFreeSpace);}
            catch(Exception){return null;}
        }
        internal static List<Journal> Read()
        {
            var list=new List<Journal>();
            try{
                var path=Preferences.FileName("activity");
                if(!File.Exists(path)) return list;
                foreach(var line in File.ReadLines(path).Take(100)){
                    var parts=line.Split('|');long t,bytes,net;int kind,count;
                    if(parts.Length!=5 || !long.TryParse(parts[0],out t)|| t<=0|| t>DateTime.MaxValue.Ticks ||
                        !int.TryParse(parts[1],out kind)||kind<0||kind>=9|| !int.TryParse(parts[2],out count)||count<1||
                        !long.TryParse(parts[3],out bytes)||bytes<0)continue;
                    list.Add(new Journal{Time=new DateTime(t,DateTimeKind.Utc),Kind=kind,Count=count,Bytes=bytes,
                        Net=long.TryParse(parts[4],out net)&&net!=long.MinValue?(long?)net:null});
                }
            }catch(Exception){Failed=true;}
            return list;
        }
        internal static void Add(int kind,int count,long bytes=0,Dictionary<string,long> before=null)
        {
            if(count<=0)return;
            long? net=null;
            if(before!=null && before.Count>0)
                try {net=before.Sum(x=>new DriveInfo(x.Key).AvailableFreeSpace-x.Value);}catch(Exception){}
            var rows=Read();
            rows.Insert(0,new Journal{Time=DateTime.UtcNow,Kind=kind,Count=count,Bytes=bytes,Net=net});
            Failed=!Preferences.Save("activity",rows.Take(100).Select(r=>string.Format(CultureInfo.InvariantCulture,"{0}|{1}|{2}|{3}|{4}",
                r.Time.Ticks,r.Kind,r.Count,r.Bytes,r.Net)).ToArray());
        }
    }

    internal partial class MainWindow
    {
        private int eventTab;
        private void ActivityPage()
        {
            var sw=Switch(new[]{L.T("Event log"),L.T("Maintenance history"),L.T("Alerts")},eventTab,delegate(int i){eventTab=i;Render(true);});
            sw.HorizontalAlignment=HorizontalAlignment.Left;
            content.Children.Add(Ui.Space(sw,0,0,0,14));
            if(eventTab==0){EventsPage();return;}
            if(eventTab==2){AlertPage();return;}
            var data=Journal.Read();
            var clear=Ui.Button(L.T("Clear"),delegate{
                if(!Confirm(L.T("Maintenance history"),L.T("Clear local history?")))return;
                Journal.Failed=!Preferences.Save("activity",new string[0]);Render(true);
            },"\uE74D");
            clear.IsEnabled=data.Count>0;
            actions.Children.Add(clear);
            if(Journal.Failed)content.Children.Add(Ui.Paragraph(L.T("Could not save settings."),14,Ui.Amber));
            var cards=Ui.Columns(-1,12,-1,12,-1);
            string[] labels={L.T("Operations"),L.T("Deleted"),L.T("Sent to bin")};
            string[] values={data.Count.ToString(),Format.Size((long)Math.Min(9e18,data.Where(r=>r.Kind==0).Sum(r=>(double)r.Bytes))), Format.Size((long)Math.Min(9e18,data.Where(r=>r.Kind==1||r.Kind==2||r.Kind==6).Sum(r=>(double)r.Bytes)))};
            for(int i=0;i<3;i++)Ui.Place(cards,Ui.Box(Ui.Stack(Ui.Text(labels[i],13,Ui.Muted),Ui.Space(Ui.Text(values[i],23,Ui.Colors[i],true),0,4))),i*2);
            content.Children.Add(cards);
            content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Last 100 actions on this PC. File sizes are logical. Free space can change for other reasons."),13),0,10,0,14));
            if(data.Count==0){content.Children.Add(Ui.Box(Ui.Paragraph(L.T("No events yet"))));return;}
            var stack=Ui.Stack();
            foreach(var r in data)
            {
                if(stack.Children.Count>0)stack.Children.Add(Ui.Rule());
                string amount=r.Kind<3 ? r.Count+" "+L.T("files")+"  ·  "+Format.Size(r.Bytes):r.Kind==6?Format.Size(r.Bytes):"";
                var left=Ui.Stack(Ui.Text(Journal.Names[r.Kind],15,Ui.White,true),Ui.Space(Ui.Text(r.Time.ToLocalTime().ToString("g",L.Culture),13,Ui.Muted),0,4));
                var right=Ui.Stack(Ui.Text(amount,14,Ui.Mint,true));
                if(r.Net.HasValue)right.Children.Add(Ui.Space(Ui.Text(L.T("Free space change")+"  "+SignedSize(r.Net.Value),13,Ui.Muted),0,4));
                stack.Children.Add(Ui.Pair(left,right));
            }
            content.Children.Add(Ui.Box(stack));
        }
    }
}
