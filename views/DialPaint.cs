using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using SMDWin.Services;
using Brush      = System.Windows.Media.Brush;
using Brushes    = System.Windows.Media.Brushes;
using Color      = System.Windows.Media.Color;
using Pen        = System.Windows.Media.Pen;
using Point      = System.Windows.Point;
using Size       = System.Windows.Size;
using FontFamily = System.Windows.Media.FontFamily;

namespace SMDWin.Views
{
    /// <summary>
    /// The data colour and its tip: dials, bars, the battery and the chart lines are drawn in the data colour and their far end
    /// leans towards a neighbouring colour (theme resource DataTipColor).
    /// </summary>
    internal static class DataInk
    {
        public static Color Base(FrameworkElement? fe = null) =>
            ((fe?.TryFindResource("DataBrush") ?? System.Windows.Application.Current?.TryFindResource("DataBrush")) as SolidColorBrush)?.Color ?? Colors.DodgerBlue;

        public static Color? Tip(FrameworkElement? fe = null) =>
            (fe?.TryFindResource("DataTipColor") ?? System.Windows.Application.Current?.TryFindResource("DataTipColor")) as Color?;

        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            byte L(byte x, byte y) => (byte)Math.Round(x + (y - x) * t);
            return Color.FromArgb(L(a.A, b.A), L(a.R, b.R), L(a.G, b.G), L(a.B, b.B));
        }

        /// <summary>The colour at a position of the filled part (0–1).</summary>
        public static Color At(Color data, Color? tip, double position) =>
            tip is Color t ? Mix(data, t, DialMath.TipAmount(position)) : data;

        public static GradientStopCollection Stops(Color data, Color tip)
        {
            var s = new GradientStopCollection();
            foreach (double o in new[] { 0, 0.4, 0.6, 0.75, 0.88, 1.0 }) s.Add(new GradientStop(At(data, tip, o), o));
            return s;
        }

        private static readonly Dictionary<(Color, Color, double, PenLineJoin, int, int), Pen> LinePens = new();

        /// <summary>
        /// The pen of a chart line: a line in the data colour gets the tinted tip towards the newest reading; any other line keeps
        /// its pen. The gradient is tied to the drawing area, not to the line itself, so a perfectly flat line is drawn too.
        /// </summary>
        public static Pen Line(Pen pen, double x0, double x1)
        {
            if (pen.Brush is not SolidColorBrush b || x1 - x0 < 8 || b.Color != Base() || Tip() is not Color tip) return pen;
            var key = (b.Color, tip, pen.Thickness, pen.LineJoin, (int)Math.Round(x0), (int)Math.Round(x1));
            if (LinePens.TryGetValue(key, out var hit)) return hit;
            if (LinePens.Count > 200) LinePens.Clear();
            var g = new LinearGradientBrush(Stops(b.Color, tip), new Point(x0, 0), new Point(x1, 0)) { MappingMode = BrushMappingMode.Absolute };
            g.Freeze();
            var p = new Pen(g, pen.Thickness) { LineJoin = pen.LineJoin };
            p.Freeze();
            return LinePens[key] = p;
        }
    }

    /// <summary>
    /// The Spectrum style: charts, dials and bars take the colour of the VALUE (<see cref="ValueScale"/>); everything around them
    /// stays neutral. The gradient is tied to the axis of the chart, so 90 °C has the same colour on every chart.
    /// </summary>
    internal static class ValueInk
    {
        public static bool On => ThemeManager.StyleName == "Sections";

        private static bool Light(FrameworkElement? fe)
        {
            var t = ((fe?.TryFindResource("TextPrimaryBrush") ?? System.Windows.Application.Current?.TryFindResource("TextPrimaryBrush")) as SolidColorBrush)?.Color;
            return t is Color c && c.R + c.G + c.B < 384;
        }

        private static Color C(uint rgb, byte a = 255) => Color.FromArgb(a, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

        public static Color At(ScaleKind kind, double value, FrameworkElement? fe = null) => C(ValueScale.ColorAt(kind, value, Light(fe)));

        private static readonly Dictionary<(ScaleKind, bool, bool, int, int, int, int, bool), Brush> Cache = new();

        /// <summary>
        /// The gradient of a scale between two positions: value <paramref name="lo"/> at <paramref name="p0"/>, <paramref name="hi"/>
        /// at <paramref name="p1"/> (vertical for charts, horizontal for bars). <paramref name="fade"/> = the soft fill under a line.
        /// </summary>
        public static Brush Along(ScaleKind kind, double p0, double p1, double lo, double hi, FrameworkElement? fe, bool fade = false, bool horizontal = false)
        {
            bool light = Light(fe);
            var key = (kind, light, fade, (int)Math.Round(p0), (int)Math.Round(p1), (int)Math.Round(lo * 2), (int)Math.Round(hi * 2), horizontal);
            if (Cache.TryGetValue(key, out var hit)) return hit;
            if (Cache.Count > 300) Cache.Clear();
            var g = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = horizontal ? new Point(p0, 0) : new Point(0, p0), EndPoint = horizontal ? new Point(p1, 0) : new Point(0, p1),
            };
            if (hi - lo < 0.001) hi = lo + 1;
            byte A(double t) => fade ? (byte)(t * (light ? 0x3A : 0x34)) : (byte)255;
            void Add(double v) { double t = (v - lo) / (hi - lo); g.GradientStops.Add(new GradientStop(C(ValueScale.ColorAt(kind, v, light), A(t)), t)); }
            Add(lo);
            foreach (var (at, _) in ValueScale.Stops(kind, light)) if (at > lo && at < hi) Add(at);
            Add(hi);
            g.Freeze();
            Cache[key] = g;
            return g;
        }
    }

    /// <summary>
    /// The one drawing used by every dial of the app, made like the face of a measuring instrument: a thin arc, a fine scale
    /// outside it whose marks light up softly along the value, a bright index at the value and a short mark at the recent maximum.
    /// </summary>
    internal static class GaugeArc
    {
        public const double StartDeg = 135, SweepDeg = 270;

        private static bool HasScale(double r) => DialMath.Divisions(r).Count > 0;

        /// <summary>The thickness of the arc for a dial of radius <paramref name="r"/> (the radius includes the scale).</summary>
        public static double Thickness(double r) => HasScale(r) ? Math.Max(3, r * 0.068) : Math.Max(2.5, r * 0.14);
        /// <summary>The middle line of the arc.</summary>
        public static double ArcRadius(double r) => HasScale(r) ? r * 0.832 : r - Thickness(r) / 2;
        /// <summary>The free radius inside the arc (texts).</summary>
        public static double Inner(double r) => ArcRadius(r) - Thickness(r) / 2;

        public static Brush Track(FrameworkElement fe) =>
            fe.TryFindResource("GaugeTrackBrush") as Brush ?? fe.TryFindResource("BorderBrush2") as Brush ?? Brushes.LightGray;

        public static FontFamily NumFont(FrameworkElement fe) =>
            fe.TryFindResource("NumFont") as FontFamily ?? new FontFamily("Bahnschrift, Segoe UI");

        /// <summary>The height of a font's figures (capitals) at the given size — what is actually visible of the text line.</summary>
        public static double CapsHeight(Typeface font, double fontSize)
            => (font.CapsHeight > 0.3 && font.CapsHeight < 1 ? font.CapsHeight : 0.7) * fontSize;

        public static Point Pt(double cx, double cy, double r, double deg)
        {
            double a = deg * Math.PI / 180.0;
            return new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
        }

        public static Geometry Arc(double cx, double cy, double r, double a0, double a1)
        {
            if (a1 - a0 >= 359.9)
            {
                var full = new EllipseGeometry(new Point(cx, cy), r, r);
                full.Freeze();
                return full;
            }
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(Pt(cx, cy, r, a0), false, false);
                c.ArcTo(Pt(cx, cy, r, a1), new Size(r, r), 0, a1 - a0 > 180, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            return g;
        }

        // Pens by colour and width: a gliding dial redraws many times a second and would otherwise create dozens of them each time.
        private static readonly ConcurrentDictionary<(Color, int), Pen> Pens = new();
        public static Pen PenOf(Color c, double width)
        {
            var key = (c, (int)Math.Round(width * 20));
            if (Pens.TryGetValue(key, out var p)) return p;
            if (Pens.Count > 3000) Pens.Clear();
            var b = new SolidColorBrush(c); b.Freeze();
            p = new Pen(b, key.Item2 / 20.0); p.Freeze();
            Pens[key] = p;
            return p;
        }

        public static Color ColorOf(Brush? b, Color fallback) =>
            b is SolidColorBrush s ? Color.FromArgb((byte)(s.Color.A * s.Opacity), s.Color.R, s.Color.G, s.Color.B) : fallback;

        private static Color Alpha(Color c, double a) => Color.FromArgb((byte)(c.A * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);

        /// <summary>
        /// Draws the arc, the scale, the index and the maximum mark.
        /// <paramref name="fill"/>: the lit part, 0–1; <paramref name="colorAt"/>: the colour at a position of the whole scale (0–1);
        /// <paramref name="hold"/>: the recent maximum (NaN or below the value = none); <paramref name="zones"/>: parts of the unlit
        /// arc that are lightly coloured (where the attention zones begin).
        /// </summary>
        public static void Draw(DrawingContext dc, FrameworkElement fe, double cx, double cy, double r, double fill, Func<double, Color> colorAt,
                                double hold = double.NaN, double start = StartDeg, double sweep = SweepDeg, bool index = true,
                                IReadOnlyList<(double From, double To, Color Color)>? zones = null)
        {
            fill = double.IsFinite(fill) ? Math.Clamp(fill, 0, 1) : 0;
            double w = Thickness(r), rc = ArcRadius(r);
            double Deg(double x) => start + sweep * x;
            var track = Track(fe);
            var trackPen = new Pen(track, w); trackPen.Freeze();
            dc.DrawGeometry(null, trackPen, Arc(cx, cy, rc, start, start + sweep));
            if (zones != null)
                foreach (var z in zones)
                    if (z.To > fill && z.To > z.From)
                        dc.DrawGeometry(null, PenOf(Alpha(z.Color, 0.28), w), Arc(cx, cy, rc, Deg(Math.Max(z.From, fill)), Deg(Math.Min(1, z.To))));

            // the lit part, in short pieces only where the colour changes
            if (fill > 0.002)
            {
                int n = Math.Clamp((int)Math.Round(fill * 44), 1, 44);
                int from = 0;
                var current = colorAt(fill * 0.5 / n);
                for (int i = 1; i <= n; i++)
                {
                    var next = i < n ? colorAt(fill * (i + 0.5) / n) : default;
                    if (i < n && next == current) continue;
                    double a0 = fill * from / n, a1 = i < n ? Math.Min(fill, fill * i / n + 0.004) : fill;   // a hair of overlap hides the joints
                    dc.DrawGeometry(null, PenOf(current, w), Arc(cx, cy, rc, Deg(a0), Deg(a1)));
                    from = i; current = next;
                }
            }

            // the scale
            var ink  = ColorOf(fe.TryFindResource("TextPrimaryBrush") as Brush, Colors.Black);
            var ink2 = ColorOf(fe.TryFindResource("TextSecondaryBrush") as Brush, Colors.Gray);
            var (count, major) = DialMath.Divisions(r);
            double t0 = r * 0.927, thin = Math.Max(0.8, r * 0.0125), thick = Math.Max(1.0, r * 0.0165);
            bool ring = sweep >= 359.9;
            for (int i = 0; i <= count && count > 0; i++)
            {
                if (ring && i == count) break;
                double x = i / (double)count;
                bool m = i % major == 0, on = fill > 0.002 && x <= fill + 0.001;
                var c = on ? Alpha(colorAt(x), m ? 0.88 : 0.56) : Alpha(ink2, m ? 0.5 : 0.26);
                dc.DrawLine(PenOf(c, m ? thick : thin), Pt(cx, cy, t0, Deg(x)), Pt(cx, cy, m ? r : r * 0.971, Deg(x)));
            }

            // the index at the value, across the arc
            if (index && fill > 0.004)
                dc.DrawLine(PenOf(ink, Math.Max(1.6, r * 0.029)), Pt(cx, cy, rc - w * 0.9, Deg(fill)), Pt(cx, cy, rc + w * 0.9, Deg(fill)));

            // the recent maximum, a short mark on the scale
            if (count > 0 && double.IsFinite(hold) && hold > fill + 0.012 && hold <= 1.0001)
                dc.DrawLine(PenOf(Alpha(ink, 0.82), Math.Max(1.4, r * 0.026)), Pt(cx, cy, r * 0.92, Deg(hold)), Pt(cx, cy, r * 1.02, Deg(hold)));
        }

        /// <summary>The "working" light: a bright arc that runs round the dial and fades behind itself.
        /// <paramref name="turn"/> = the position of its head in full turns; it passes the gap at the bottom unseen.</summary>
        public static void DrawComet(DrawingContext dc, FrameworkElement fe, double cx, double cy, double r, double turn, Color color)
        {
            Draw(dc, fe, cx, cy, r, 0, _ => color, index: false);
            double w = Thickness(r), rc = ArcRadius(r);
            double head = (turn - Math.Floor(turn)) * 360.0;   // degrees from the start of the arc
            const int pieces = 18; const double piece = 5.5;
            for (int i = 0; i < pieces; i++)
            {
                double b = head - i * piece, a = b - piece - 0.4;
                if (b < 0) { a += 360; b += 360; }
                a = Math.Max(0, a); b = Math.Min(SweepDeg, b);
                if (b - a < 0.2) continue;
                dc.DrawGeometry(null, PenOf(Alpha(color, 1.0 - i / (double)pieces), w), Arc(cx, cy, rc, StartDeg + a, StartDeg + b));
            }
        }
    }
}
