using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;

namespace Nabiz
{
    internal sealed class Thresholds
    {
        public static readonly int[][] Levels={new[]{0,5,10,15,20},new[]{0,75,80,85,90,95},new[]{0,70,75,80,85,90,95},new[]{0,70,75,80,85,90,95}};
        public readonly int[] Limit=new int[4];
        private readonly Dictionary<string,int> hits=new Dictionary<string,int>();
        private readonly Dictionary<string,DateTime> seen=new Dictionary<string,DateTime>(),sent=new Dictionary<string,DateTime>();
        public Thresholds()
        {
            try{
                var lines=File.ReadAllLines(Preferences.FileName("alerts"));
                for(int i=0;i<4 && i<lines.Length;i++){int value;if(int.TryParse(lines[i],out value)&&Levels[i].Contains(value))Limit[i]=value;}
            }catch(Exception){}
        }
        internal bool Set(int i,int value)
        {
            if(!Levels[i].Contains(value))return false;
            var next=(int[])Limit.Clone();next[i]=value;
            if(!Preferences.Save("alerts",next.Select(n=>n.ToString()).ToArray()))return false;
            Limit[i]=value;hits.Clear();seen.Clear();return true;
        }
        internal bool Check(int i,string id,double value,DateTime time)
        {
            var key=i+"/"+id;
            DateTime prev;
            int streak;
            hits.TryGetValue(key,out streak);
            if(!seen.TryGetValue(key,out prev)||time<=prev||(time-prev).TotalSeconds>(i==3?75:7)) streak=0;
            seen[key]=time;
            bool high=Limit[i]!=0 && value>=0 && (i==0?value<Limit[i]:value>=Limit[i]) && value<=(i>1?150:100);
            hits[key]=high ? streak+1:0;
            if(hits[key]!=(i==3?2:3) || (sent.TryGetValue(key,out prev)&&(time-prev).TotalMinutes<15))return false;
            sent[key]=time;return true;
        }
    }

    internal partial class MainWindow
    {
        private readonly Thresholds alerts=new Thresholds();
        private readonly List<string> alertLog=new List<string>();
        private bool cpuProbe;
        private DateTime nextProbe;
        private void CheckAlerts(Sample s)
        {
            if(alerts.Limit[0]>0)
                foreach(var d in s.Drives)
                    if(alerts.Check(0,d.Name,d.PercentFree,s.Time))NotifyLoad(d.Name+"  ·  "+L.T("Low disk space")+"  "+Format.Percent(d.PercentFree,"0.#"));
            if(alerts.Check(1,"",s.Values[1],s.Time))NotifyLoad(L.T("Memory")+"  ·  "+Format.Percent(s.Values[1],"0.#"));
            if(alerts.Check(2,"",s.Temperature,s.Time))NotifyLoad(L.T("GPU")+"  ·  "+Celsius(s.Temperature));
            if(alerts.Limit[3]>0 && !cpuProbe && s.Time>=nextProbe) ProbeCpu(s.Time);
        }
        private async void ProbeCpu(DateTime now)
        {
            cpuProbe=true;nextProbe=now.AddSeconds(30);
            try
            {
                int temp=await Task.Run(()=>HardwareReport.ReadCpu());
                if(!closing && alerts.Check(3,"",temp,now))NotifyLoad(L.T("CPU")+"  ·  "+Celsius(temp));
            }
            catch(Exception){}
            finally{cpuProbe=false;}
        }
        private void NotifyLoad(string message)
        {
            string line=DateTime.Now.ToString("HH:mm:ss")+"   "+message;
            alertLog.Insert(0,line);if(alertLog.Count>30)alertLog.RemoveAt(30);
            var host=(StackPanel)Window.FindName("AlertNotice");
            host.Children.Clear();
            var open=Ui.Button(L.T("Alerts"),delegate{host.Children.Clear();eventTab=2;Navigate(4);},"",false,true);
            var close=Ui.Button("×",delegate{host.Children.Clear();},"",false,true);
            host.Children.Add(Ui.Space(Ui.Box(Ui.Pair(Ui.Text(line,14,Ui.Amber,true),Ui.Inline(open,close)),Ui.CardColor,8,10),0,0,0,10));
            if(tray!=null && tray.Visible)try{tray.ShowBalloonTip(6000,"Nabız",message,System.Windows.Forms.ToolTipIcon.Warning);}catch(Exception){}
            if(page==4 && eventTab==2)Render(false);
        }
        private void AlertPage()
        {
            var names=new[]{L.T("Low disk space"),L.T("Memory"),L.T("GPU")+" · °C",L.T("CPU")+" · °C"};
            var settings=Ui.Stack(Ui.Text(L.T("Alert thresholds"),19,Ui.White,true),
                Ui.Space(Ui.Paragraph(L.T("Alerts appear here and in the tray when hidden. Three readings trigger an alert, with a 15-minute cooldown. CPU uses two checks 30 seconds apart."),13),0,6));
            for(int i=0;i<4;i++)
            {
                int k=i;
                var choices=Thresholds.Levels[k].Select(n=>n==0?L.T("Off"):(k==0?"< ":"≥ ")+(k<2?Format.Percent(n):Celsius(n))).ToArray();
                var field=Choice(choices,Array.IndexOf(Thresholds.Levels[k],alerts.Limit[k]),names[k]);
                field.Width=150;
                field.SelectionChanged+=delegate{
                    if(field.SelectedIndex>=0 && !alerts.Set(k,Thresholds.Levels[k][field.SelectedIndex])){
                        Tell(L.T("Could not save settings."));Render(false);
                    }
                };
                settings.Children.Add(Ui.Rule());
                settings.Children.Add(Ui.Pair(Ui.Text(names[k],15,Ui.White,true),field));
            }
            settings.Children.Add(Ui.Space(Ui.Paragraph(L.T("Temperature alerts need sensor readings. CPU requires LibreHardwareMonitor."),13),0,13));
            content.Children.Add(Ui.Box(settings));
            foreach(var msg in alertLog)content.Children.Add(Ui.Space(Ui.Box(Ui.Text(msg,14,Ui.Amber),Ui.CardColor,12),0,10));
        }

        private void StylePage()
        {
            var accent=Switch(new[]{L.T("Mint"),L.T("Sky"),L.T("Rose")},Palette.Accent,delegate(int i){SaveStyle(i,Palette.Motion);});
            var motion=Switch(new[]{L.T("Off"),L.T("On")},Palette.Motion?1:0,delegate(int i){SaveStyle(Palette.Accent,i==1);});
            var box=Ui.Stack(Ui.Pair(Ui.Text(L.T("Accent color"),15,Ui.White,true),accent),Ui.Rule(),
                Ui.Pair(Ui.Text(L.T("Page transitions"),15,Ui.White,true),motion));
            content.Children.Add(Ui.Space(Ui.Box(box),0,0,0,14));
        }
        private void SaveStyle(int i,bool motion)
        {
            if(!Preferences.Save("style",new[]{i.ToString(),motion?"on":"off"})){Tell(L.T("Could not save settings."));return;}
            Palette.Accent=i; Palette.Motion=motion;
            ApplyPalette();DrawUpdateNotice();Render(false);Transition();
        }
        private void Transition()
        {
            if(!Window.IsVisible || !Palette.Motion || !SystemParameters.ClientAreaAnimation)return;
            var fade=new DoubleAnimation(.66,1,TimeSpan.FromMilliseconds(165)){FillBehavior=FillBehavior.Stop};
            content.BeginAnimation(UIElement.OpacityProperty,fade);
        }
    }
}
