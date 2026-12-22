using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Pen   = System.Windows.Media.Pen;
using Brush = System.Windows.Media.Brush;

namespace SMDWin.Views
{
    /// <summary>
    /// The one grid used by every chart in the app (Dashboard, Temp &amp; Stress, Storage, Network, Benchmark, Power…):
    /// the graticule of an oscilloscope — fine dotted lines in a neutral colour, one thin line at the top and at the bottom,
    /// and small marks along the middle line, five to a column. The lines are 1 physical pixel wide and sit on the pixel grid,
    /// so they stay sharp at any screen scaling.
    /// </summary>
    public static class ChartGrid
    {
        /// <summary>The number of columns for a plot of this width: about one every 70 px, between 3 and 12.</summary>
        public static int AutoColumns(double width) => Math.Clamp((int)Math.Round(width / 70.0), 3, 12);

        /// <summary>The grid colour for the current theme: the text colour at a low opacity (about 26 % on Dark, 30 % on Light: a dotted line has a quarter of the ink of a full one).</summary>
        public static Color LineColor(FrameworkElement? fe = null)
        {
            object? r = fe?.TryFindResource("TextPrimaryBrush") ?? System.Windows.Application.Current?.TryFindResource("TextPrimaryBrush");
            var c = (r as SolidColorBrush)?.Color ?? Color.FromRgb(0xE6, 0xEA, 0xF2);
            bool light = c.R + c.G + c.B < 3 * 128;
            return Color.FromArgb(light ? (byte)76 : (byte)66, c.R, c.G, c.B);
        }

        /// <summary>The device pixels per DIP of an element (1 when it is not on screen yet).</summary>
        public static double Scale(Visual? v)
        {
            try { return v == null ? 1 : VisualTreeHelper.GetDpi(v).DpiScaleX; } catch { return 1; }
        }

        // A dotted line is a 1-pixel rectangle filled with a repeating pattern (1 pixel on, 3 off): far cheaper to draw than a
        // dashed pen, which WPF cuts into hundreds of small pieces on every redraw.
        private static readonly Dictionary<(Color, double, bool), Brush> s_dots = new();
        private static readonly Dictionary<Color, Brush> s_edges = new();
        private static readonly Dictionary<(Rect, int, double), Geometry> s_marks = new();

        private static Brush Dots(Color c, double scale, bool horizontal)
        {
            var key = (c, scale, horizontal);
            if (s_dots.TryGetValue(key, out var b)) return b;
            if (s_dots.Count > 64) s_dots.Clear();
            double period = 4 / scale;
            var clear = Color.FromArgb(0, c.R, c.G, c.B);
            var g = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat,
                StartPoint = new Point(0, 0), EndPoint = horizontal ? new Point(period, 0) : new Point(0, period),
            };
            g.GradientStops.Add(new GradientStop(c, 0)); g.GradientStops.Add(new GradientStop(c, 0.25));
            g.GradientStops.Add(new GradientStop(clear, 0.25)); g.GradientStops.Add(new GradientStop(clear, 1));
            g.Freeze();
            s_dots[key] = g;
            return g;
        }

        /// <summary>The full lines and the marks: the same colour at half the strength (they have no gaps).</summary>
        private static Brush Edge(Color c)
        {
            if (s_edges.TryGetValue(c, out var b)) return b;
            if (s_edges.Count > 32) s_edges.Clear();
            var s = new SolidColorBrush(Color.FromArgb((byte)(c.A / 2), c.R, c.G, c.B)); s.Freeze();
            s_edges[c] = s;
            return s;
        }

        /// <summary>The marks along the middle line: five to a column, 5 px high.</summary>
        private static Geometry Marks(Rect r, int cols, double px)
        {
            var key = (r, cols, px);
            if (s_marks.TryGetValue(key, out var hit)) return hit;
            if (s_marks.Count > 64) s_marks.Clear();
            var g = new StreamGeometry();
            int n = cols * 5;
            double mid = Math.Round((r.Top + r.Height / 2) / px) * px;
            using (var s = g.Open())
                for (int i = 1; i < n; i++)
                {
                    double x = Math.Round((r.Left + r.Width * i / n) / px) * px;
                    s.BeginFigure(new Point(x, mid - 2), true, true);
                    s.LineTo(new Point(x + px, mid - 2), false, false);
                    s.LineTo(new Point(x + px, mid + 3), false, false);
                    s.LineTo(new Point(x, mid + 3), false, false);
                }
            g.Freeze();
            s_marks[key] = g;
            return g;
        }

        /// <summary>One horizontal line in the grid style (dotted), for charts that need a line at a given value.</summary>
        public static void HLine(DrawingContext dc, double x0, double x1, double y, Color c, double scale = 1)
        {
            if (x1 - x0 < 2) return;
            scale = scale > 0 ? scale : 1;
            double yy = Math.Round(y * scale) / scale;
            dc.DrawRectangle(Dots(c, scale, true), null, new Rect(x0, yy, x1 - x0, 1 / scale));
        }

        /// <summary>One vertical line in the grid style (dotted).</summary>
        public static void VLine(DrawingContext dc, double x, double y0, double y1, Color c, double scale = 1)
        {
            if (y1 - y0 < 2) return;
            scale = scale > 0 ? scale : 1;
            double xx = Math.Round(x * scale) / scale;
            dc.DrawRectangle(Dots(c, scale, false), null, new Rect(xx, y0, 1 / scale, y1 - y0));
        }

        /// <summary>
        /// The grid over the plot area <paramref name="r"/>: <paramref name="rows"/> rows and <paramref name="cols"/> columns
        /// (0 = <see cref="AutoColumns"/>), the edges at the top and bottom, and the marks along the middle.
        /// </summary>
        public static void Draw(DrawingContext dc, Rect r, Color c, int rows = 4, int cols = 0, double scale = 1)
        {
            if (r.Width < 8 || r.Height < 8 || c.A == 0) return;
            if (cols <= 0) cols = AutoColumns(r.Width);
            rows = Math.Max(1, rows);
            for (int i = 1; i < rows; i++) HLine(dc, r.Left, r.Right, r.Top + r.Height * i / rows, c, scale);
            // the vertical lines follow the "Gridlines" switch in the chart menu (on by default)
            if (!SMDWin.Services.SettingsService.Current.ShowChartGridlines) return;
            for (int i = 1; i < cols; i++) VLine(dc, r.Left + r.Width * i / cols, r.Top, r.Bottom, c, scale);
            var edge = Edge(c);
            double px = 1 / (scale > 0 ? scale : 1);
            dc.DrawRectangle(edge, null, new Rect(r.Left, Math.Round(r.Top / px) * px, r.Width, px));
            dc.DrawRectangle(edge, null, new Rect(r.Left, Math.Round(r.Bottom / px) * px - px, r.Width, px));
            if (rows % 2 == 0 && r.Height >= 40) dc.DrawGeometry(edge, null, Marks(r, cols, px));
        }

        /// <summary>
        /// For charts built from shapes on a Canvas: adds the grid over the plot area as one rectangle at the bottom of the
        /// canvas (behind the lines), not hit-testable.
        /// </summary>
        public static void AddTo(System.Windows.Controls.Canvas cv, Rect plot, int rows = 4, int cols = 0)
        {
            if (Background(plot.Width, plot.Height, LineColor(cv), rows, cols, Scale(cv)) is not Brush b) return;
            var rect = new System.Windows.Shapes.Rectangle { Width = plot.Width, Height = plot.Height, Fill = b, IsHitTestVisible = false };
            System.Windows.Controls.Canvas.SetLeft(rect, plot.Left);
            System.Windows.Controls.Canvas.SetTop(rect, plot.Top);
            cv.Children.Insert(0, rect);
        }

        /// <summary>For Canvas charts: one horizontal grid-style line (dotted) at a labelled value.</summary>
        public static void AddHLine(System.Windows.Controls.Canvas cv, double x0, double x1, double y)
        {
            if (x1 - x0 < 2) return;
            double sc = Scale(cv) > 0 ? Scale(cv) : 1, yy = Math.Round(y * sc) / sc;
            var line = new System.Windows.Shapes.Rectangle { Width = x1 - x0, Height = 1 / sc, Fill = Dots(LineColor(cv), sc, true), IsHitTestVisible = false };
            System.Windows.Controls.Canvas.SetLeft(line, x0);
            System.Windows.Controls.Canvas.SetTop(line, yy);
            cv.Children.Insert(0, line);
        }

        /// <summary>The same grid as a background brush for a canvas of the given size (the Dashboard charts draw on canvases).</summary>
        public static Brush? Background(double w, double h, Color c, int rows = 4, int cols = 0, double scale = 1, string? note = null)
        {
            if (w < 8 || h < 8) return null;
            var dg = new DrawingGroup();
            using (var dc = dg.Open())
            {
                dc.DrawRectangle(System.Windows.Media.Brushes.Transparent, null, new Rect(0, 0, w, h));   // keeps the drawing at the full size
                Draw(dc, new Rect(0, 0, w, h), c, rows, cols, scale);
                if (note != null && SMDWin.Services.SettingsService.Current.ShowChartGridlines)
                {
                    // the time step ("10 s/div"), small, in the lower right corner, behind the line
                    var b2 = new SolidColorBrush(Color.FromArgb(0x96, c.R, c.G, c.B)); b2.Freeze();
                    var ft = new FormattedText(note, System.Globalization.CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                        new Typeface("Segoe UI"), 9.5, b2, scale > 0 ? scale : 1);
                    dc.DrawText(ft, new Point(Math.Max(0, w - ft.Width - 9), h - ft.Height - 1));
                }
            }
            dg.Freeze();
            var b = new DrawingBrush(dg)
            {
                Stretch = Stretch.None, TileMode = TileMode.None,
                ViewboxUnits = BrushMappingMode.Absolute, ViewportUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(0, 0, w, h), Viewport = new Rect(0, 0, w, h),
                AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
            };
            b.Freeze();
            return b;
        }
    }
}
