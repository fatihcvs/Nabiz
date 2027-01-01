using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nabiz
{
    internal partial class MainWindow
    {
        private int labTab, labMetric, selectedMark=-1;
        private PerformanceRun recent, recording, completed, previousRun;
        private void OpenDiagnosis()
        {
            labTab=0;
            CaptureRecent();
            Navigate(9);
        }
        private void CaptureRecent()
        {
            recent=PerformanceRun.Recent(history,DateTime.UtcNow);
            labMetric=Math.Max(0,recent.Summary().Concern);
        }
        private void RecordPoint(Sample s)
        {
            if(recording!=null && !recording.Add(s)) FinishRecording();
        }
        private void StartRecording()
        {
            if(working || recording!=null) return;
            recording=new PerformanceRun(DateTime.UtcNow);
            labTab=1;
            selectedMark=-1;
            notification=null;
            Render(true);
        }
        private void FinishRecording()
        {
            if(recording==null) return;
            bool enough=recording.Points.Count>=3;
            if(enough)
            {
                previousRun=completed;
                completed=recording;
                labMetric=Math.Max(0,completed.Summary().Concern);
            }
            recording=null;
            selectedMark=-1;
            if(tray!=null) tray.Text="Nabız · "+L.T("Live monitoring");
            if(page==9 && labTab==1)
            {
                if(!enough) notification=L.T("Fewer than three samples. The previous recording was kept.");
                Render(true);
            }
            else Sidebar();
        }

        private void LabPage()
        {
            var tabs=Switch(new[]{L.T("Analysis"),L.T("Recording"),L.T("Hardware")},labTab,delegate(int tab)
            {
                labTab=tab;
                notification=null;
                if(tab==0) CaptureRecent();
                if(tab==2 && hardware==null && !hardwareBusy) { ReadHardware(); return; }
                Render(true);
            });
            tabs.HorizontalAlignment=HorizontalAlignment.Left;
            content.Children.Add(Ui.Space(tabs,0,0,0,15));
            if(labTab==2) { HardwarePage(); return; }
            if(labTab==0)
            {
                actions.Children.Add(Ui.Button(L.T("Refresh"),delegate { CaptureRecent(); Render(true); },"\uE72C",true));
                if(recent==null) CaptureRecent();
                ShowReport(recent.Summary(),null);
                return;
            }
            if(recording!=null) { ShowCapture(); return; }
            actions.Children.Add(Ui.Button(L.T("Start recording"),StartRecording,"\uE768",true));
            if(completed==null)
            {
                var body=Ui.Stack(Ui.Icon("\uE9D9",30,Ui.Mint),Ui.Space(Ui.Text(L.T("Record a game or task"),21,Ui.White,true),0,10),
                    Ui.Space(Ui.Paragraph(L.T("Record for up to one hour. Mark a stutter from the tray. Repeat the same task after one change to compare both runs.")),0,8),
                    Ui.Rule(),Ui.Paragraph(L.T("System readings every two seconds. No video, audio or FPS capture. Only the last two runs stay in memory."),13));
                content.Children.Add(Ui.Box(body));
                return;
            }
            if(completed.Interrupted) content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Recording stopped after a gap in readings."),13,Ui.Amber),0,0,0,10));
            if(completed.Marks.Count>0)
            {
                var choices=new ComboBox { MinWidth=220, MaxDropDownHeight=240, Padding=new Thickness(8,5,8,5), FontSize=14,
                    Foreground=Ui.Brush(Ui.White),Background=Ui.Brush("#10151D"),BorderBrush=Ui.Brush(Ui.Line) };
                choices.Items.Add(L.T("Full recording"));
                foreach(var mark in completed.Marks) choices.Items.Add(L.T("Stutter marked")+" · "+completed.Points[mark].Time.ToLocalTime().ToString("HH:mm:ss"));
                choices.SelectedIndex=selectedMark+1;
                choices.SelectionChanged+=delegate
                {
                    selectedMark=choices.SelectedIndex-1;
                    labMetric=Math.Max(0,completed.Summary(selectedMark).Concern);
                    Render(true);
                };
                content.Children.Add(Ui.Space(Ui.Pair(Ui.Paragraph(L.T("Select a marker to inspect the preceding 30 seconds."),13),choices),0,0,0,12));
            }
            ShowReport(completed.Summary(selectedMark),selectedMark<0 && previousRun!=null ? previousRun.Summary():null);
        }

        private void ShowCapture()
        {
            actions.Children.Add(Ui.Button(L.T("Stop recording"),FinishRecording,"\uE71A",true));
            var title=Ui.Text("",16,Ui.White,true);
            var graph=new RunGraph { Height=178, Metric=labMetric };
            var metricTabs=Switch(History.Names,labMetric,delegate(int i){ labMetric=i; Render(false); });
            metricTabs.HorizontalAlignment=HorizontalAlignment.Left;
            var mark=Ui.Button(L.T("Mark stutter"),Mark,"\uE7C1");
            var marks=Ui.Text("",13,Ui.Muted);
            var hint=Ui.Paragraph(L.T("System readings every two seconds. No video, audio or FPS capture. Only the last two runs stay in memory."),13);
            var row=Ui.Pair(Ui.Inline(Ui.Space(Ui.Text("●",16,Ui.Amber),0,0,9),title),marks);
            var bar=Ui.Pair(metricTabs,mark);
            content.Children.Add(Ui.Box(Ui.Stack(row,Ui.Space(graph,0,15,0,10),bar,Ui.Rule(),hint)));
            refresh+=delegate
            {
                if(recording==null) return;
                var s=recording.Summary();
                title.Text=s.Range;
                marks.Text=L.T("Mark stutter")+"  ·  "+s.Marks.Length;
                mark.IsEnabled=s.Points.Length>0;
                graph.Report=s;
                graph.InvalidateVisual();
            };
        }

        private void ShowReport(RunSummary report, RunSummary before)
        {
            if(report.Points.Length==0)
            {
                content.Children.Add(Ui.Box(Ui.Paragraph(L.T("Wait for three valid readings, then refresh."))));
                return;
            }
            var include=new CheckBox { Content=Ui.Text(L.T("Include app names in the report"),13,Ui.Muted),IsChecked=false };
            var export=Ui.Button(L.T("Save report"),delegate
            {
                SaveText(report.Export(before,include.IsChecked==true),"Nabiz-1.5-",L.T("Save report"),L.T("Report saved."));
            },"\uE74E");
            actions.Children.Insert(0,Ui.Space(export,0,0,9));
            string accent=report.Concern>=0 ? Ui.Amber:Ui.Mint;
            var label=Ui.Text(report.Title,20,Ui.White,true);
            label.TextWrapping=TextWrapping.Wrap;
            var details=Ui.Stack(Ui.Text(report.Range,13,accent,true), Ui.Space(label,0,6),Ui.Space(Ui.Paragraph(report.Tip,14),0,6));
            var banner=Ui.Box(details,"#153139",18,15,"#2E4857");
            banner.Background=new LinearGradientBrush(Ui.Brush("#153139").Color,Ui.Brush("#1A2A44").Color,10);
            content.Children.Add(Ui.Space(banner,0,0,0,14));
            var metrics=Ui.Columns(-1,9,-1,9,-1,9,-1);
            for(int i=0;i<4;i++)
            {
                int index=i;
                var stat=report.Stats[i];
                string color=Ui.Colors[i];
                var caption=Ui.Inline(Ui.Space(Ui.Icon(Symbols[i],15,color),0,0,7),Ui.Text(History.Names[i],13,Ui.White,true));
                var button=Ui.Button(History.Names[i],delegate { labMetric=index; Render(false); });
                button.Padding=new Thickness(12,9,12,10);
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                button.Content=Ui.Stack(caption,Ui.Space(Ui.Text(Format.Percent(report.Mean(i),"0.#"),21,color,true),0,4),
                    Ui.Space(Ui.Text(L.T("Peak")+"  "+Format.Percent(stat.Peak),12,Ui.Muted),0,3));
                button.Background=Ui.Brush(index==labMetric ? "#18"+color.Substring(1):Ui.Clear);
                button.BorderBrush=Ui.Brush(index==labMetric ? color : Ui.Line);
                Ui.Place(metrics,button,i*2);
            }
            var graph=new RunGraph { Height=135, Report=report, Metric=labMetric };
            var title=Ui.Pair(Ui.Text(L.T("Average"),15,Ui.White,true),
                Ui.Text(L.F("Limit {0} · longest run {1}",Format.Percent(History.Limits[labMetric]),report.Stats[labMetric].LongestRun),13,Ui.Muted));
            content.Children.Add(Ui.Box(Ui.Stack(title,Ui.Space(metrics,0,10),Ui.Space(graph,0,10)),Ui.CardColor,16));
            if(before!=null) ShowDifference(before,report);
            var leaders=Ui.Columns(-1,14,-1);
            for(int i=0;i<2;i++)
            {
                var peak=report.PeakAt(i);
                var rows=Ui.Stack(Ui.Text(History.Names[i],15,Ui.Colors[i],true));
                if(peak!=null) rows.Children.Add(Ui.Space(Ui.Text(L.F("At peak · {0}",peak.Time.ToLocalTime().ToString("HH:mm:ss")),13,Ui.Muted),0,3));
                foreach(var app in report.Top(i))
                {
                    var name=Ui.Text(app.Name,14,Ui.White,true);
                    name.ToolTip=app.Name;
                    rows.Children.Add(Ui.Space(Ui.Pair(Ui.Space(name,0,0,10),Ui.Text(i==0?Format.Percent(app.Cpu,"0.#"):Format.Size(app.Memory),14,Ui.Muted)),0,9));
                }
                if(!report.Top(i).Any()) rows.Children.Add(Ui.Space(Ui.Paragraph(L.T("Unavailable"),13),0,9));
                Ui.Place(leaders,Ui.Box(rows,Ui.CardColor,16),i*2);
            }
            content.Children.Add(Ui.Space(leaders,0,14));
            content.Children.Add(Ui.Space(Ui.Paragraph(L.T("Concurrent activity alone does not establish the cause. Check apps that repeatedly appear."),13),0,12));
            content.Children.Add(Ui.Space(include,0,10));
        }

        private void ShowDifference(RunSummary before,RunSummary after)
        {
            var body=Ui.Stack(Ui.Text(L.T("Compare averages"),17,Ui.White,true),
                Ui.Space(Ui.Paragraph(L.T("Before")+"   "+before.Range,13),0,6));
            for(int row=-1;row<4;row++)
            {
                var line=Ui.Columns(-1.2,-1,-1,-1);
                string[] cells=row<0 ? new[]{"",L.T("Before"),L.T("After"),L.T("Change")} :
                    new[]{History.Names[row], Format.Percent(before.Mean(row),"0.#"), Format.Percent(after.Mean(row),"0.#"),after.Delta(before,row)};
                for(int c=0;c<4;c++) Ui.Place(line,Ui.Text(cells[c],14,row<0?Ui.Muted:c==0?Ui.Colors[row]:Ui.White,c==0),c);
                body.Children.Add(Ui.Space(line,0,9));
            }
            body.Children.Add(Ui.Space(Ui.Paragraph(L.T("Changes are percentage points. Compare similar tasks and durations."),13),0,12));
            content.Children.Add(Ui.Space(Ui.Box(body),0,14));
        }
    }
}
