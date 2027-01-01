using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Nabiz
{
    internal static class Ui
    {
        public const string White = "#F2F5FB", Muted = "#A2AEC2", Dim = "#8796AD", Mint = "#5FEAC3",
            Line = "#2A3140", CardColor = "#181D28", Clear = "Transparent", Amber = "#FFC16E", Ink = "#092921";
        public static readonly string[] Colors = { Mint, "#9E91FF", "#62BDFF", "#FFB86B" };
        private static readonly Dictionary<string, SolidColorBrush> brushes = new Dictionary<string, SolidColorBrush>();
        public static SolidColorBrush Brush(string color)
        {
            color = Palette.Resolve(color);
            SolidColorBrush brush;
            if (brushes.TryGetValue(color, out brush)) return brush;
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            brushes[color] = brush;
            return brush;
        }
        public static TextBlock Text(string content, double size = 14, string color = White, bool bold = false)
        {
            return new TextBlock { Text = content, Foreground = Brush(color), FontSize = size,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis };
        }
        public static TextBlock Paragraph(string content, double size = 14, string color = Muted)
        {
            var text = Text(content, size, color);
            text.TextWrapping = TextWrapping.Wrap;
            text.LineHeight = size + 7;
            return text;
        }
        public static TextBlock Icon(string code, double size, string color)
        {
            var text = Text(code, size, color);
            text.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            text.TextTrimming = TextTrimming.None;
            return text;
        }
        public static Border Box(UIElement child, string background = CardColor, int padding = 20, int radius = 16, string stroke = Line)
        {
            return new Border { Child = child, Background = Brush(background), BorderBrush = Brush(stroke), BorderThickness = new Thickness(1),
                Padding = new Thickness(padding), CornerRadius = new CornerRadius(radius) };
        }
        public static StackPanel Stack(params UIElement[] children)
        {
            var panel = new StackPanel();
            foreach (var child in children) panel.Children.Add(child);
            return panel;
        }
        public static StackPanel Inline(params UIElement[] children)
        {
            var panel = Stack(children);
            panel.Orientation = Orientation.Horizontal;
            panel.VerticalAlignment = VerticalAlignment.Center;
            return panel;
        }
        public static T Space<T>(T control, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement
        {
            control.Margin = new Thickness(left, top, right, bottom);
            return control;
        }
        public static Grid Columns(params double[] sizes)
        {
            var grid = new Grid();
            foreach (double size in sizes)
            {
                var width = size == 0 ? GridLength.Auto : size < 0 ? new GridLength(-size, GridUnitType.Star) : new GridLength(size);
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            }
            return grid;
        }
        public static void Place(Grid grid, UIElement control, int column)
        {
            Grid.SetColumn(control, column);
            grid.Children.Add(control);
        }
        public static Grid Pair(UIElement left, UIElement right)
        {
            var grid = Columns(-1, 0);
            Place(grid, left, 0);
            Place(grid, right, 1);
            return grid;
        }
        public static Border Rule()
        {
            return new Border { Height = 1, Background = Brush(Line), Margin = new Thickness(0, 12, 0, 12) };
        }
        public static Button Button(string label, Action click, string icon = "", bool primary = false, bool plain = false)
        {
            string color = primary ? Ink : plain ? Mint : White;
            var text = Text(label, 14, color, true);
            var content = icon == "" ? Inline(text) : Inline(Space(Icon(icon, 16, color), 0, 0, label == "" ? 0 : 9), text);
            var button = new Button { Content = content, Background = Brush(primary ? Mint : plain ? Clear : "#272F3E"),
                Padding = plain ? new Thickness(5, 5, 5, 5) : new Thickness(15, 9, 15, 9), VerticalAlignment = VerticalAlignment.Center };
            button.Click += delegate { click(); };
            System.Windows.Automation.AutomationProperties.SetName(button, label);
            return button;
        }
        public static Border Bar(double value, string color)
        {
            value = Format.Clamp(value);
            var grid = Columns(-Math.Max(0.00001, value), -Math.Max(0.00001, 100 - value));
            if (value > 0) Place(grid, new Border { Background = Brush(color), CornerRadius = new CornerRadius(5) }, 0);
            var box = Box(grid, "#303949", 0, 5, Clear);
            box.BorderThickness = new Thickness(0);
            box.Height = 7;
            return box;
        }
        public static Border Badge(string label, string color)
        {
            var b = Box(Text(label, 12, color, true), "#18" + color.Substring(1), 0, 7, Clear);
            b.Padding = new Thickness(9, 4, 9, 4);
            b.VerticalAlignment = VerticalAlignment.Center;
            return b;
        }
    }

    // A decorative wave for the summary card, visually separate from measured charts.
    internal sealed class Ribbon : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 16, 16));
            var glow = new RadialGradientBrush(Ui.Brush("#3037EFC9").Color, Ui.Brush("#00182C39").Color);
            dc.DrawEllipse(glow, null, new Point(w * .71, h * .48), w * .43, h * .73);
            for (double x = w * .2; x < w; x += 18)
                for (double y = 15; y < h; y += 18)
                    dc.DrawEllipse(Ui.Brush("#241FE4C8"), null, new Point(x,y), .8, .8);
            var gradient = new LinearGradientBrush();
            gradient.StartPoint = new Point(0, 0);
            gradient.EndPoint = new Point(1, .25);
            gradient.GradientStops.Add(new GradientStop(Ui.Brush("#005EE4CD").Color, .02));
            gradient.GradientStops.Add(new GradientStop(Ui.Brush("#619B97FF").Color, .3));
            gradient.GradientStops.Add(new GradientStop(Ui.Brush("#D561B7FF").Color, .49));
            gradient.GradientStops.Add(new GradientStop(Ui.Brush("#ED56FBD0").Color, .78));
            gradient.GradientStops.Add(new GradientStop(Ui.Brush("#5826BDA4").Color, 1));
            for (int index = 0; index <= 38; index++)
            {
                double t = index / 38.0;
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open())
                {
                    ctx.BeginFigure(new Point(0, h * (.49 + t * .36)), false, false);
                    ctx.BezierTo(new Point(w*.2, h*(1.12-t*.76)), new Point(w*.26, h*(-.23+t*.9)), new Point(w*.48, h*(.64-t*.17)), true, false);
                    ctx.BezierTo(new Point(w*.65, h*(1.23-t*.4)), new Point(w*.65, h*(-.66+t*1.32)), new Point(w*.87, h*(.35+t*.4)), true, false);
                    ctx.BezierTo(new Point(w*.96, h*(.78-t*.13)), new Point(w, h*(.39-t*.35)), new Point(w*1.12, h*(.13+t*.12)), true, false);
                }
                dc.PushOpacity(.31 + .53 * Math.Pow(Math.Cos(t * 3.14), 2));
                dc.DrawGeometry(null, new Pen(gradient, index % 6 == 0 ? 1.25 : .8), geometry);
                dc.Pop();
            }
            dc.Pop();
        }
    }

    internal sealed class Gauge : FrameworkElement
    {
        private double value = -1;
        private string label = "", tint = Ui.Mint;
        public void Set(double next, string caption, string color)
        {
            if (value == next && label == caption && tint == color) return;
            value = next;
            label = caption;
            tint = color;
            InvalidateVisual();
        }

        private Point Polar(double degrees, double radius)
        {
            double angle = degrees * Math.PI / 180;
            return new Point(ActualWidth / 2 + Math.Cos(angle) * radius, ActualHeight / 2 + Math.Sin(angle) * radius);
        }

        protected override void OnRender(DrawingContext dc)
        {
            var center = Polar(0, 0);
            var accent = Ui.Brush(tint);
            var halo = new RadialGradientBrush(Color.FromArgb(92, accent.Color.R, accent.Color.G, accent.Color.B), Colors.Transparent);
            dc.DrawEllipse(halo, null, center, 103, 90);
            dc.DrawEllipse(Ui.Brush("#112033"), new Pen(Ui.Brush("#456476"), 1), center, 65, 65);
            var track = new Pen(Ui.Brush("#31455A"), 7);
            dc.DrawEllipse(null, track, center, 57, 57);
            for (int i = 0; i < 60; i++)
            {
                var major = i % 5 == 0;
                var pen = new Pen(major ? Ui.Brush("#A7C0CE") : Ui.Brush("#637E95"), major ? 1.8 : 1);
                dc.DrawLine(pen, Polar(i*6, 69), Polar(i*6, major ? 77 : 73));
            }
            if (value >= 0)
            {
                double end = -90 + Math.Min(359.98, 3.6 * value);
                var arc = new StreamGeometry();
                using (var ctx = arc.Open())
                {
                    ctx.BeginFigure(Polar(-90,57), false, false);
                    ctx.ArcTo(Polar(end,57), new Size(57,57), 0, value > 50, SweepDirection.Clockwise, true, true);
                }
                dc.DrawGeometry(null, new Pen(accent, 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
                dc.DrawEllipse(Ui.Brush(Ui.White), new Pen(accent, 2.2), Polar(end,57), 4.3, 4.3);
            }
            Write(dc, Format.Percent(value, "0.#"), -10, 24, Ui.White);
            Write(dc, label, 16, 12, tint);
        }

        private void Write(DrawingContext dc, string text, int offset, double size, string color)
        {
            var font = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var run = new FormattedText(text, L.Culture, FlowDirection.LeftToRight, font, size, Ui.Brush(color), VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(run, new Point((ActualWidth - run.Width) / 2, (ActualHeight - run.Height) / 2 + offset));
        }
    }

    internal sealed class Chart : FrameworkElement
    {
        public int Metric;
        public int Minutes = 1;
        public bool Detailed;
        public History History;
        private double pointer = -1;
        protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!Detailed) return;
            pointer = e.GetPosition(this).X;
            InvalidateVisual();
        }
        protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            pointer = -1;
            InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 40 || h < 14) return;
            double left = Detailed ? 44 : 0, top = Detailed ? 12 : 4;
            double right = w - (Detailed ? 12 : 5), bottom = h - (Detailed ? 29 : 4);
            if (Detailed)
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0,0,w,h));
                for (int i = 0; i <= 4; i++)
                {
                    double y = top + (bottom - top) * i / 4;
                    dc.DrawLine(new Pen(Ui.Brush("#313A48"), 1), new Point(left,y), new Point(right,y));
                    Label(dc, Format.Percent(100 - i * 25), 0, y - 8);
                }
                Label(dc, "−" + Minutes + (" " + L.T("min")), left, h - 18);
                Label(dc, L.T("Now"), right - (L.Index == 4 ? 68 : 36), h - 18);
            }
            if (History == null || History.Latest == null) return;
            var end = History.Latest.Time;
            var points = new List<Point>();
            var color = Ui.Brush(Ui.Colors[Metric]);
            var range = History.Samples.Where(s => s.Time >= end.AddMinutes(-Minutes)).ToList();
            double interval = Detailed ? 60 * Minutes : Math.Max(1, (end - range[0].Time).TotalSeconds);
            double ceiling = Detailed ? 100 : Math.Max(10, range.Max(s => s.Values[Metric]) * 1.15);
            foreach (var sample in range)
            {
                double offset = (end - sample.Time).TotalSeconds / interval;
                if (sample.Values[Metric] < 0)
                {
                    DrawSeries(dc, points, color, bottom);
                    points.Clear();
                    continue;
                }
                double y = bottom - sample.Values[Metric] * (bottom - top) / ceiling;
                points.Add(new Point(right - offset * (right - left), y));
            }
            DrawSeries(dc, points, color, bottom);
            if (points.Count > 0)
            {
                var last = points.Last();
                dc.DrawEllipse(color, null, last, Detailed ? 4 : 2.8, Detailed ? 4 : 2.8);
            }
            if (Detailed && pointer >= left && pointer <= right)
            {
                double seconds = (right - pointer) * interval / (right - left);
                var nearest = range.OrderBy(s => Math.Abs((end - s.Time).TotalSeconds - seconds)).First();
                double age = (end - nearest.Time).TotalSeconds;
                if (Math.Abs(age - seconds) > 2.5 || nearest.Values[Metric] < 0) return;
                double x = right - age * (right - left) / interval;
                double y = bottom - nearest.Values[Metric] * (bottom - top) / 100;
                dc.DrawLine(new Pen(Ui.Brush("#7992A9"),1),new Point(x,top),new Point(x,bottom));
                dc.DrawEllipse(color,new Pen(Brushes.White,1),new Point(x,y),4,4);
                double pos = Math.Max(left, Math.Min(x - 70, right - 140));
                dc.DrawRoundedRectangle(Ui.Brush("#101926"),new Pen(color,1),new Rect(pos,top+3,140,28),7,7);
                Label(dc, nearest.Time.ToLocalTime().ToString("HH:mm:ss") + "    " + Format.Percent(nearest.Values[Metric],"0.0"), pos + 12, top + 9);
            }
        }
        private void DrawSeries(DrawingContext dc, List<Point> points, SolidColorBrush color, double bottom)
        {
            if (points.Count < 2) return;
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(new Point(points[0].X, bottom), true, true);
                ctx.LineTo(points[0], false, false);
                ctx.PolyLineTo(points.Skip(1).ToArray(), true, true);
                ctx.LineTo(new Point(points.Last().X, bottom), false, false);
            }
            var fill = new LinearGradientBrush(Color.FromArgb(64, color.Color.R, color.Color.G, color.Color.B), Colors.Transparent, 90);
            dc.DrawGeometry(fill, null, geometry);
            var stroke = new StreamGeometry();
            using (var ctx = stroke.Open())
            {
                ctx.BeginFigure(points[0], false, false);
                ctx.PolyLineTo(points.Skip(1).ToArray(), true, true);
            }
            dc.DrawGeometry(null, new Pen(color, Detailed ? 2.4 : 1.9) { LineJoin = PenLineJoin.Round }, stroke);
        }
        private void Label(DrawingContext dc, string text, double x, double y)
        {
            dc.DrawText(new FormattedText(text, Format.Tr, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Ui.Brush(Ui.Dim), VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));
        }
    }
}
