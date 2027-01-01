using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nabiz
{
    // Record only chart data and the largest CPU and RAM users at each reading.
    internal sealed class PerformanceRun
    {
        public readonly List<Sample> Points = new List<Sample>();
        public readonly List<int> Marks = new List<int>();
        public readonly DateTime Start;
        public bool Interrupted;
        public PerformanceRun(DateTime start) { Start = start; }
        public bool Add(Sample input)
        {
            if(input.Time < Start) return true;
            if(Points.Count > 0)
            {
                double gap = (input.Time - Points.Last().Time).TotalSeconds;
                if(gap <= 0 || gap > 6) { Interrupted = true; return false; }
            }
            if (input.Time - Start > TimeSpan.FromHours(1) || Points.Count >= 1800) return false;
            var point = new Sample { Time=input.Time, Values=(double[])input.Values.Clone(), Temperature=input.Temperature };
            var leaders = input.Apps.Where(a=>a.Timed && a.Cpu>0).OrderByDescending(a=>a.Cpu).Take(3)
                .Union(input.Apps.Where(a=>a.Memory>0).OrderByDescending(a=>a.Memory).Take(3));
            foreach(var a in leaders)
                point.Apps.Add(new AppUsage { Name=a.Name, Cpu=a.Cpu, Memory=a.Memory, Timed=a.Timed });
            Points.Add(point);
            return Points.Count < 1800;
        }

        public bool Mark()
        {
            int pos=Points.Count-1;
            if(pos<0 || (Marks.Count>0 && Marks.Last()==pos)) return false;
            if(Marks.Count==100) Marks.RemoveAt(0);
            Marks.Add(pos);
            return true;
        }

        public static PerformanceRun Recent(History history, DateTime now)
        {
            var run = new PerformanceRun(now.AddMinutes(-1));
            if(history.Latest != null && now-history.Latest.Time <= TimeSpan.FromSeconds(8))
                foreach(var s in history.Samples.Where(p=>p.Time>=run.Start && p.Time<=now)) run.Add(s);
            return run;
        }

        public RunSummary Summary(int mark=-1)
        {
            if(mark < 0 || mark >= Marks.Count) return new RunSummary(Points.ToArray(),Marks.ToArray());
            int end=Marks[mark];
            DateTime limit=Points[end].Time.AddSeconds(-30);
            int start=end;
            while(start>0 && Points[start-1].Time>=limit) start--;
            return new RunSummary(Points.GetRange(start,end-start+1).ToArray(),new[]{end-start});
        }
    }

    internal sealed class RunSummary
    {
        public readonly Sample[] Points;
        public readonly int[] Marks;
        public readonly CareSnapshot.Load[] Stats = { new CareSnapshot.Load(),new CareSnapshot.Load(),new CareSnapshot.Load(),new CareSnapshot.Load() };
        public readonly int Concern;
        public RunSummary(Sample[] points, int[] marks)
        {
            Points=points;
            Marks=marks;
            for(int i=0;i<4;i++) Stats[i].Measure(points,i);
            Concern=Enumerable.Range(0,4).Where(i=>Stats[i].High).OrderByDescending(i=>Stats[i].LongestRun)
                .ThenByDescending(i=>Stats[i].Peak/History.Limits[i]).DefaultIfEmpty(-1).First();
        }

        public double Mean(int i) { return Stats[i].Valid>0 ? Stats[i].Sum/Stats[i].Valid : -1; }
        public string Range
        {
            get { return Points.Length==0 ? L.T("Waiting for data") :
                Points.First().Time.ToLocalTime().ToString("HH:mm:ss")+" – "+Points.Last().Time.ToLocalTime().ToString("HH:mm:ss")+
                "    ·    "+L.F("{0} samples",Points.Length); }
        }
        public string Title
        {
            get
            {
                if(Concern>=0) return L.F("{0}  ·  {1} consecutive high readings",History.Names[Concern],Stats[Concern].LongestRun);
                if(Stats.Any(s=>!s.Ready)) return L.T("Not enough readings for all resources");
                return L.T("No sustained high load in recent readings");
            }
        }
        public string Tip
        {
            get { return Concern<0 && Stats.All(s=>!s.Ready) ? L.T("Wait for three valid readings, then refresh.") : History.Advice(Concern); }
        }
        public string Delta(RunSummary before,int i)
        {
            if(before==null || !before.Stats[i].Ready || !Stats[i].Ready) return "—";
            double difference=Math.Round(Mean(i)-before.Mean(i),1);
            return L.F("{0} pp",(difference>0 ? "+" : "")+Format.Number(difference));
        }
        public Sample PeakAt(int i)
        {
            if(Stats[i].Valid==0) return null;
            return Points.First(p=>p.Values[i]==Stats[i].Peak);
        }
        public IEnumerable<AppUsage> Top(int i)
        {
            var peak=PeakAt(i);
            if(peak==null || i>1) return Enumerable.Empty<AppUsage>();
            return i==0 ? peak.Apps.Where(a=>a.Timed && a.Cpu>=0.1).OrderByDescending(a=>a.Cpu).Take(3) :
                peak.Apps.Where(a=>a.Memory>0).OrderByDescending(a=>a.Memory).Take(3);
        }
        public string Export(RunSummary before, bool names)
        {
            var text=new StringBuilder("Nabız 1.5   ·   "+L.T("Diagnostics")).AppendLine();
            text.AppendLine(Range).AppendLine(Title).AppendLine(Tip);
            if(before!=null) text.AppendLine(L.T("Before")+"    "+before.Range);
            for(int i=0;i<4;i++)
            {
                string change = before==null ? "" : "    "+L.T("Before")+" "+Format.Percent(before.Mean(i),"0.#")+
                    "    "+L.T("Change")+" "+Delta(before,i);
                text.AppendLine(History.Names[i]+"    "+L.T("Average")+" "+Format.Percent(Mean(i),"0.#")+"    "+
                    L.T("Peak")+" "+Format.Percent(Stats[i].Peak,"0.#")+change);
                if(names && i<2 && PeakAt(i)!=null)
                {
                    text.AppendLine(L.F("At peak · {0}",PeakAt(i).Time.ToLocalTime().ToString("HH:mm:ss")));
                    foreach(var app in Top(i)) text.AppendLine("  "+app.Name+"    "+(i==0 ? Format.Percent(app.Cpu,"0.#") : Format.Size(app.Memory)));
                }
            }
            text.AppendLine().AppendLine(L.T("Time")+"    "+string.Join("    ",History.Names)+"    GPU °C");
            for(int p=0;p<Points.Length;p++)
            {
                var point=Points[p];
                text.AppendLine(point.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")+"    "+
                    string.Join("    ",point.Values.Select(x=>Format.Percent(x,"0.#")))+"    "+
                    (point.Temperature>0 ? point.Temperature.ToString() : "—")+(Marks.Contains(p) ? "    "+L.T("Stutter marked") : ""));
            }
            return text.ToString();
        }
    }
}
