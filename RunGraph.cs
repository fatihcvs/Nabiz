using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Nabiz
{
    internal sealed class RunGraph : FrameworkElement
    {
        internal RunSummary Report;
        internal int Metric;
        private double pointer=-1;
        protected override void OnMouseMove(MouseEventArgs e) { pointer=e.GetPosition(this).X; InvalidateVisual(); }
        protected override void OnMouseLeave(MouseEventArgs e) { pointer=-1; InvalidateVisual(); }

        private void Label(DrawingContext dc,string text,double x,double y,string color,bool alignEnd=false)
        {
            var run=new FormattedText(text,L.Culture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),12,
                Ui.Brush(color),VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(run,new Point(x-(alignEnd?run.Width:0),y));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w=ActualWidth,h=ActualHeight;
            if (w<160 || h<55 || Report==null || Report.Points.Length==0) return;
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
            var samples=Report.Points;
            var start=samples.First().Time;
            var interval=Math.Max(1,(samples.Last().Time-start).TotalSeconds);
            double left=44, right=w-9, top=10, bottom=h-26;
            var color=Ui.Brush(Ui.Colors[Metric]);
            Func<double,double> y=v=>bottom-(bottom-top)*v/100;
            Func<int,double> x=i=>left+(right-left)*(samples[i].Time-start).TotalSeconds/interval;
            for(int v=0;v<=100;v+=50)
            {
                Label(dc,Format.Percent(v),0,y(v)-8,Ui.Dim);
                dc.DrawLine(new Pen(Ui.Brush(Ui.Line),1),new Point(left,y(v)),new Point(right,y(v)));
            }
            double threshold=y(History.Limits[Metric]);
            dc.DrawLine(new Pen(Ui.Brush(Ui.Amber),1){DashStyle=DashStyles.Dash},new Point(left,threshold),new Point(right,threshold));
            foreach(int mark in Report.Marks)
            {
                var brush=Ui.Brush(Ui.Amber);
                dc.DrawLine(new Pen(brush,1),new Point(x(mark),top),new Point(x(mark),bottom));
                dc.DrawEllipse(brush,null,new Point(x(mark),top),3,3);
            }
            var pen=new Pen(color,2.2) {LineJoin=PenLineJoin.Round};
            var geometry=new StreamGeometry();
            int last=-1;
            using(var ctx=geometry.Open())
                for(int i=0;i<samples.Length;i++)
                {
                    double value=samples[i].Values[Metric];
                    if(!(value>=0 && value<=100)) continue;
                    var point=new Point(x(i),y(value));
                    if(i==0 || last!=i-1) ctx.BeginFigure(point,false,false);
                    else ctx.LineTo(point,true,true);
                    last=i;
                }
            dc.DrawGeometry(null,pen,geometry);
            if(last>=0) dc.DrawEllipse(color,null,new Point(x(last),y(samples[last].Values[Metric])),3,3);
            Label(dc,start.ToLocalTime().ToString("HH:mm:ss"),left,bottom+7,Ui.Muted);
            Label(dc,samples.Last().Time.ToLocalTime().ToString("HH:mm:ss"),right,bottom+7,Ui.Muted,true);
            if(pointer>=left && pointer<=right)
            {
                int i=Array.FindIndex(samples,p=>(p.Time-start).TotalSeconds/interval >= (pointer-left)/(right-left));
                if(i<0) i=samples.Length-1;
                if(i>0 && pointer-x(i-1)<x(i)-pointer) i--;
                var sample=samples[i];
                double pos=Math.Min(right-140,Math.Max(left,x(i)-70));
                dc.DrawLine(new Pen(Ui.Brush(Ui.Dim),1),new Point(x(i),top),new Point(x(i),bottom));
                dc.DrawRoundedRectangle(Ui.Brush("#101926"),new Pen(color,1),new Rect(pos,top+8,140,28),7,7);
                Label(dc,sample.Time.ToLocalTime().ToString("HH:mm:ss")+"    "+Format.Percent(sample.Values[Metric],"0.#"),pos+10,top+13,Ui.White);
            }
        }
    }
}
