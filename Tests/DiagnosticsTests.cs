using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private static void LabCheck(bool ok,string name)
        {
            if (!ok) throw new Exception(name);
            Console.WriteLine("OK "+name);
        }

        internal void VerifyPerformance()
        {
            var now=DateTime.UtcNow;
            var begin=now.AddMinutes(-1);
            var sampleRun=new PerformanceRun(begin);
            var compare=new PerformanceRun(begin);
            var rng=new Random(811);
            LabCheck(!sampleRun.Mark(),"empty run cannot mark");
            for(int i=0;i<=30;i++)
            {
                var item=new Sample { Time=begin.AddSeconds(i*2),Temperature=57,
                    Values=new double[]{ i>=18 && i<=23?91+i%5:17+rng.Next(36), 63+i%3,36+i%6,6+i%8 } };
                item.Apps.Add(new AppUsage{Name="Studio",Timed=true,Cpu=i==19?60:9,Memory=1640L<<20});
                item.Apps.Add(new AppUsage{Name="Browser",Timed=true,Cpu=5.1,Memory=2250L<<20});
                item.Apps.Add(new AppUsage{Name="Explorer",Timed=true,Cpu=1.8,Memory=320L<<20});
                item.Apps.Add(new AppUsage{Name="No reading",Timed=false,Cpu=98,Memory=-1});
                history.Add(item);
                sampleRun.Add(item);
                compare.Add(new Sample {Time=item.Time,Values=new double[]{20,30,10,-1}});
                if(i==23) LabCheck(sampleRun.Mark() && !sampleRun.Mark(),"one marker per sample");
            }
            sampleRun.Add(new Sample{Time=now.AddSeconds(2), Values=new double[]{12,50,99,99}});
            var summary=sampleRun.Summary();
            LabCheck(summary.Concern==0 && summary.Stats[0].LongestRun==6 && summary.Stats[0].Peak==95,"sustained load ranked above spike");
            LabCheck(summary.Top(0).First().Name=="Studio" && summary.Top(0).First().Cpu==60 &&
                summary.Top(1).First().Name=="Browser" && !summary.Top(0).Any(a=>!a.Timed),"CPU and RAM leaders at distinct peaks");
            var marked=sampleRun.Summary(0);
            LabCheck(marked.Points.Length==16 && marked.Points.Last().Time==begin.AddSeconds(46) &&
                marked.Points.First().Time==begin.AddSeconds(16) && marked.Stats[2].Peak<99,"marker excludes later readings and stays within thirty seconds");
            LabCheck(summary.Export(null,false).Contains(L.T("Stutter marked")) && !summary.Export(null,false).Contains("Studio") &&
                summary.Export(null,true).Contains("Studio"),"recording export defaults to private");
            var other=compare.Summary();
            LabCheck(summary.Delta(other,0).StartsWith("+") && other.Delta(summary,0).StartsWith("-") && summary.Delta(other,3)=="—",
                "comparison deltas and missing sensors");
            LabCheck(PerformanceRun.Recent(history,now.AddSeconds(9)).Points.Count==0 &&
                PerformanceRun.Recent(history,now).Points.Count==31,"one minute snapshot and stale exclusion");
            var limit=new PerformanceRun(begin);
            for(int i=0;i<1800;i++) {limit.Add(new Sample{Time=begin.AddSeconds(i*2)});limit.Mark();}
            LabCheck(!limit.Add(new Sample{Time=begin.AddSeconds(3600)}) && limit.Points.Count==1800 &&
                limit.Marks.Count==100 && limit.Marks.First()==1700, "recording memory and marker bounds");
            var pause=new PerformanceRun(begin);
            pause.Add(new Sample{Time=begin});
            LabCheck(!pause.Add(new Sample{Time=begin.AddSeconds(7)}) && pause.Interrupted && pause.Points.Count==1,"suspend gap stops recording");
            var warm=new PerformanceRun(begin);
            warm.Add(new Sample{Time=begin,Values=new[]{2.0,90,-1,0}});
            warm.Add(new Sample{Time=begin.AddSeconds(2),Values=new[]{2.0,91,-1,0}});
            warm.Add(new Sample{Time=begin.AddSeconds(4),Values=new[]{2.0,96,-1,0}});
            LabCheck(warm.Summary().Concern==1 && warm.Summary().Mean(2)==-1,"memory diagnosis independent of GPU");
            var report=HardwareReport.Read();
            LabCheck(report.Time.Year>=2020 && report.Drives.All(d=>d.Status.Length>0),"hardware query tolerates unavailable counters");
            LabCheck(HardwareReport.Reading(null)==-1 && HardwareReport.Reading(0)==-1 && HardwareReport.Reading(255)==-1 &&
                HardwareReport.Reading(48)==48 && Celsius(-1)=="—","sensor sentinels hidden");
            LabCheck(new HardwareReport.Drive{Health=0}.Status==L.T("Healthy") && new HardwareReport.Drive{Health=1}.Status==L.T("Warning") &&
                new HardwareReport.Drive{Health=2}.Status==L.T("Unhealthy") && new HardwareReport.Drive{Health=5}.Status==L.T("Unknown"),"disk health states");
            hardware=new HardwareReport{Time=now.ToLocalTime(),CpuTemperature=-1};
            hardware.Drives.Add(new HardwareReport.Drive{Name="Demo SSD",Health=0,Size=512L<<30});
            hardware.Drives.Add(new HardwareReport.Drive{Name="Archive",Health=1,Temperature=39,Size=960L<<30});
            UpdateStatus();
            Navigate(0);
            ActionButton(actions,L.T("Why is it slow?")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            LabCheck(page==9 && labTab==0 && recent.Points.Count>=20,"diagnose shortcut opens recent analysis");
            recent=PerformanceRun.Recent(history,now);
            labMetric=0;
            completed=sampleRun;
            previousRun=compare;
            foreach(int i in new[]{0,2,3,4,1})
            {
                labTab=0;
                ChangeLanguage(i);
                Render(true);
                Picture("analysis-"+L.Codes[i],1240,920);
                ActionButton(content,L.T("Recording")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Picture("comparison-"+L.Codes[i],974,664);
                if(heading.DesiredSize.Width+actions.DesiredSize.Width>((Grid)Window.FindName("Header")).ActualWidth ||
                    menu.DesiredSize.Height>menu.ActualHeight || labTab!=1) throw new Exception("Layout "+L.Codes[i]);
                if(i==1) Picture("comparison-full",1240,1220);
                var combo=Controls<ComboBox>(content).Single();
                combo.SelectedIndex=1;
                if(selectedMark!=0 || Controls<TextBlock>(content).Any(t=>t.Text==L.T("Compare averages"))) throw new Exception("Marker navigation");
                selectedMark=-1;
                ActionButton(content,L.T("Hardware")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(labTab!=2) throw new Exception("Hardware navigation");
                if(i==1) Picture("sensors",1100,790);
                ToggleTheme();
                if(!Palette.Light || !Palette.Load()) throw new Exception("Theme save");
                labTab=0;
                Render(true);
                Picture("light-"+L.Codes[i],974,740);
                ToggleTheme();
                if(Palette.Light || Palette.Load()) throw new Exception("Theme restore");
                Console.WriteLine("OK diagnostics theme and tabs "+L.Codes[i]);
            }
            labTab=1;
            Render(true);
            ActionButton(actions,L.T("Start recording")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            RecordPoint(new Sample());
            FinishRecording();
            LabCheck(completed==sampleRun && previousRun==compare,"short run preserves comparison");
            StartRecording();
            var first=recording.Start;
            for(int j=0;j<4;j++) RecordPoint(new Sample {Time=first.AddSeconds(j*2)});
            FinishRecording();
            LabCheck(completed.Points.Count==4 && previousRun==sampleRun,"two most recent completed runs");
            clock.Stop();
        }
    }
}
