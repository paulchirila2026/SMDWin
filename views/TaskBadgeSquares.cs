using System;
using System.Windows;
using System.Windows.Media;
using SMDWin.Services;
using Brush   = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Pen     = System.Windows.Media.Pen;
using Point   = System.Windows.Point;
using Color   = System.Windows.Media.Color;
using Size    = System.Windows.Size;

namespace SMDWin.Views
{
    /// <summary>
    /// The "test in progress" indicator made of squares (sidebar + the preview in Developer › Design experiments).
    /// Draws the frame given by <see cref="SquareBadgeAnim.Cells"/> for <see cref="Variant"/> and <see cref="Phase"/>, in the
    /// accent colour, at the element size. The phase is advanced by whoever hosts it.
    /// </summary>
    public sealed class TaskBadgeSquares : FrameworkElement
    {
        private string _variant = SquareBadgeAnim.Default;
        private double _phase;

        public string Variant
        {
            get => _variant;
            set { if (_variant == value) return; _variant = value; InvalidateVisual(); }
        }

        /// <summary>Pozitia in ciclu, 0–1.</summary>
        public double Phase
        {
            get => _phase;
            set { if (_phase == value) return; _phase = value; InvalidateVisual(); }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;
            double k = Math.Min(w, h) / SquareBadgeAnim.Box;
            double ox = (w - k * SquareBadgeAnim.Box) / 2, oy = (h - k * SquareBadgeAnim.Box) / 2;
            var accent = TryFindResource("AccentBrush") as Brush ?? Brushes.Gray;
            if (_variant == SquareBadgeAnim.Gauge) { DrawGauge(dc, w, h); return; }

            foreach (var cell in SquareBadgeAnim.Cells(_variant, _phase))
            {
                if (cell.W <= 0.05 || cell.H <= 0.05 || cell.Opacity <= 0.01) continue;
                var rect = new Rect(ox + cell.X * k, oy + cell.Y * k, cell.W * k, cell.H * k);
                dc.PushOpacity(Math.Clamp(cell.Opacity, 0, 1));
                if (cell.Outline)
                {
                    var pen = new Pen(accent, 1.3 * k);
                    dc.DrawRoundedRectangle(null, pen, rect, 2.2 * k, 2.2 * k);
                }
                else
                {
                    double r = Math.Min(cell.W, cell.H) * 0.22 * k;   // corners only slightly rounded: they must stay squares
                    dc.DrawRoundedRectangle(accent, null, rect, r, r);
                }
                dc.Pop();
            }
        }

        // the logo's dial: 7 coloured segments on a 240° arc (blue → violet → amber → red) and a needle that sweeps up and back
        private static readonly Color[] GaugeColors =
        {
            Color.FromRgb(0x3B, 0x82, 0xF6), Color.FromRgb(0x0E, 0xA5, 0xE9), Color.FromRgb(0x22, 0xD3, 0xEE), Color.FromRgb(0x8B, 0x5C, 0xF6),
            Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xF9, 0x73, 0x16), Color.FromRgb(0xEF, 0x44, 0x44),
        };
        private static readonly Brush[] GaugeBrushes = Array.ConvertAll(GaugeColors, c => { var b = new SolidColorBrush(c); b.Freeze(); return (Brush)b; });

        private void DrawGauge(DrawingContext dc, double w, double h)
        {
            double s = Math.Min(w, h);
            var c = new Point(w / 2, h / 2 + s * 0.08);
            double r = s * 0.42, thick = Math.Max(1.4, s * 0.16);
            const double start = 150, sweep = 240;
            int n = GaugeColors.Length;
            double gap = 6;   // degrees between segments
            double seg = (sweep - gap * (n - 1)) / n;
            // the needle: up to the top and back, eased, so it "breathes" like a reading that rises and falls
            double t = 0.5 - 0.5 * Math.Cos(_phase * 2 * Math.PI);
            double needleDeg = start + sweep * (0.08 + 0.84 * t);
            for (int i = 0; i < n; i++)
            {
                double a0 = start + i * (seg + gap), a1 = a0 + seg;
                bool lit = a0 <= needleDeg;
                var pen = new Pen(GaugeBrushes[i], thick) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
                var g = new StreamGeometry();
                using (var ctx = g.Open())
                {
                    ctx.BeginFigure(Pt(c, r, a0), false, false);
                    ctx.ArcTo(Pt(c, r, a1), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                }
                g.Freeze();
                dc.PushOpacity(lit ? 1 : 0.28);
                dc.DrawGeometry(null, pen, g);
                dc.Pop();
            }
            var ink = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.Gray;
            var np = new Pen(ink, Math.Max(1, s * 0.11)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(np, c, Pt(c, r * 0.78, needleDeg));
            dc.DrawEllipse(ink, null, c, s * 0.08, s * 0.08);
        }

        private static Point Pt(Point c, double r, double deg)
        {
            double a = deg * Math.PI / 180;
            return new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        }
    }
}
