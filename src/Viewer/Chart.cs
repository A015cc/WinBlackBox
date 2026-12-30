using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WinBlackBox
{
    sealed partial class Dashboard
    {
        void Line(double x, double y, double x2, double y2, string hex, double width = 1)
        {
            plot.Children.Add(new Line { X1 = x, Y1 = y, X2 = x2, Y2 = y2, Stroke = B(hex), StrokeThickness = width, IsHitTestVisible = false });
        }

        void Label(double x, double y, string txt, bool center = false)
        {
            var label = new TextBlock
            {
                Text = txt,
                FontSize = 11,
                Foreground = B("#91A8C2"),
                IsHitTestVisible = false
            };
            label.Measure(new Size(double.PositiveInfinity, 40));
            Canvas.SetLeft(label, Math.Max(0, Math.Min(plot.ActualWidth - label.DesiredSize.Width, x - (center ? label.DesiredSize.Width / 2 : 0))));
            Canvas.SetTop(label, y);
            plot.Children.Add(label);
        }

        void Draw()
        {
            double width = plot.ActualWidth - 58, h = plot.Height - 36;
            if (width <= 20 || right <= left)
                return;
            plot.Children.Clear();
            Highlight("Charts", chart);
            var legend = C<WrapPanel>("Legend");
            legend.Children.Clear();
            var ids = indices[chart];
            double limit = chart <= 1 ? 100 : 0;
            var point = Sample.Nearest(samples, focus);
            if (point != null && Math.Abs(point.T - focus) > Env.GapMs)
                point = null;
            for (int k = 0; k < ids.Length; k++)
            {
                int id = ids[k];
                foreach (var sample in samples)
                    if (sample.V[id] > limit) limit = sample.V[id];
                string val = point != null && point.V[id] >= 0 ? point.F(id, units[chart], chart >= 2 ? "0.##" : "0.#") : "—";
                legend.Children.Add(new TextBlock { Text = "●  " + names[chart][k] + "   " + val, Foreground = B(colors[k]), Margin = new Thickness(0, 0, 19, 3), FontSize = 12 });
            }

            if (chart > 1)
                limit = limit <= 1 ? 1 : limit < 10 ? Math.Ceiling(limit) : Math.Ceiling(limit / 10) * 10;
            Func<long, double> X = t => 44.0 + width * (t - left) / (right - left);
            Func<double, double> Y = v => 8 + h * (1 - v / limit);
            for (int n = 0; n <= 4; n++)
            {
                double val = n * limit / 4, yy = Y(val);
                Line(44, yy, width + 44, yy, "#28384E");
                Label(0, yy - 7, Env.F(val, "", limit <= 10 ? "0.##" : "0.#"));
                long time = left + (right - left) * n / 4;
                Label(X(time), h + 16, Env.Local(time).ToString(minutes < 60 ? "HH:mm:ss" : "HH:mm"), true);
            }

            foreach (var ev in all.Where(x => x.T >= left && x.T <= right && (x.Kind == "Marker" || x.Kind == "System" || x.Kind == "Load")).Take(50))
            {
                double x = X(ev.T);
                Line(x, 8, x, h + 8, "#75624D");
                Line(x, 8, x, 14, "#F9C680", 3);
            }

            int count = 0;
            for (int k = ids.Length - 1; k >= 0; k--)
            {
                int id = ids[k];
                long prev = 0;
                Point? last = null;
                var geometry = new StreamGeometry();
                using (var ctx = geometry.Open())
                {
                    foreach (var p in samples)
                    {
                        double val = p.V[id];
                        if (!(val >= 0))
                        {
                            prev = 0;
                            continue;
                        }

                        var pt = new Point(X(p.T), Y(val));
                        count++;
                        if (prev == 0 || p.T - prev > Env.GapMs)
                        {
                            ctx.BeginFigure(pt, false, false);
                            ctx.LineTo(new Point(pt.X + .6, pt.Y), true, false);
                        }
                        else
                            ctx.LineTo(pt, true, false);
                        last = pt;
                        prev = p.T;
                    }
                }

                geometry.Freeze();
                plot.Children.Add(new System.Windows.Shapes.Path { Data = geometry, Stroke = B(colors[k]), StrokeThickness = 1.8, IsHitTestVisible = false });
                if (last.HasValue)
                {
                    var dot = new Ellipse
                    {
                        Width = 6,
                        Height = 6,
                        Fill = B(colors[k])
                    };
                    Canvas.SetLeft(dot, last.Value.X - 3);
                    Canvas.SetTop(dot, last.Value.Y - 3);
                    plot.Children.Add(dot);
                }
            }

            if (count == 0)
            {
                plot.Children.Clear();
                Label(width / 2 + 44, 75, Env.L("No performance samples in this range", "此时间段没有可用的性能读数"), true);
                return;
            }

            if (!live && focus >= left && focus <= right)
                Line(X(focus), 8, X(focus), h + 8, "#DEDDE6");
        }
    }
}
