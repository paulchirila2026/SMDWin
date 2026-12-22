using System;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;
using Pen   = System.Windows.Media.Pen;
using Brushes = System.Windows.Media.Brushes;

namespace SMDWin.Views
{
    /// <summary>
    /// The state of something, shown as the pilot lamp of an instrument panel: a thin ring and a lit core in the state colour
    /// (green, blue, amber, red). Grey — not checked, no data — is a lamp that is off: only the ring. The colour comes from
    /// <see cref="Fill"/>, usually bound to the Foreground of the state text next to it. An information line
    /// (<see cref="IsInfo"/>) keeps the "i" in a circle.
    /// </summary>
    public sealed class StatusMark : FrameworkElement
    {
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            nameof(Fill), typeof(Brush), typeof(StatusMark),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

        /// <summary>S173: always the "i" mark, whatever the colour — the accent of a theme can be copper or green (Metal: an
        /// information line on an NVMe drive showed "!").</summary>
        public bool IsInfo { get; set; }

        public StatusMark() { Width = 14; Height = 14; SnapsToDevicePixels = true; }

        private static bool IsGrey(Color c) => Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) < 46;

        protected override void OnRender(DrawingContext dc)
        {
            var fill = Fill as SolidColorBrush;
            if (fill == null) return;
            double d = Math.Min(ActualWidth, ActualHeight), r = d / 2;
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            if (!IsInfo)
            {
                bool off = IsGrey(fill.Color);
                double w = Math.Max(1.1, d * 0.1), k = r * 0.9;
                var col = GaugeArc.ColorOf(fill, fill.Color);
                dc.DrawEllipse(null, GaugeArc.PenOf(Color.FromArgb((byte)(col.A * (off ? 0.75 : 0.5)), col.R, col.G, col.B), w), c, k - w / 2, k - w / 2);
                if (!off) dc.DrawEllipse(fill, null, c, r * 0.5, r * 0.5);
                return;
            }
            dc.DrawEllipse(fill, null, c, r, r);

            // the mark is cut out of the circle: drawn in the card colour behind it (dark on Dark, white on Light)
            var under = TryFindResource("CardSolidBrush") as Brush
                     ?? (IsLight() ? Brushes.White : new SolidColorBrush(Color.FromRgb(0x1A, 0x22, 0x38)));
            var pen = new Pen(under, Math.Max(1.4, d * 0.115)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawLine(pen, new Point(c.X, c.Y - r * 0.05), new Point(c.X, c.Y + r * 0.45));
            dc.DrawEllipse(under, null, new Point(c.X, c.Y - r * 0.42), pen.Thickness * 0.62, pen.Thickness * 0.62);
        }

        private bool IsLight()
        {
            if (TryFindResource("TextPrimaryBrush") is SolidColorBrush t)
                return t.Color.R + t.Color.G + t.Color.B < 3 * 128;
            return false;
        }
    }
}
