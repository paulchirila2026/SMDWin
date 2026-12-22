using System;
using System.Windows;
using System.Windows.Media;
using SMDWin.Services;
using Brush   = System.Windows.Media.Brush;
using Colors  = System.Windows.Media.Colors;
using Color   = System.Windows.Media.Color;
using Point   = System.Windows.Point;

namespace SMDWin.Views
{
    /// <summary>
    /// The "test in progress" lamp in the sidebar: a thin ring and a core that breathes, in the accent colour.
    /// The phase is advanced by whoever hosts it (<see cref="TaskBadgeAnim"/>).
    /// </summary>
    public sealed class TaskBadgeLamp : FrameworkElement
    {
        private double _phase;

        /// <summary>The position in the cycle, 0–1.</summary>
        public double Phase
        {
            get => _phase;
            set { if (_phase == value) return; _phase = value; InvalidateVisual(); }
        }

        protected override void OnRender(DrawingContext dc)
        {
            double s = Math.Min(ActualWidth, ActualHeight);
            if (s <= 0) return;
            var c = GaugeArc.ColorOf(TryFindResource("AccentBrush") as Brush, Colors.DodgerBlue);
            var centre = new Point(ActualWidth / 2, ActualHeight / 2);
            double glow = TaskBadgeAnim.Glow(_phase), k = s / 12;
            dc.DrawEllipse(null, GaugeArc.PenOf(Color.FromArgb(0x80, c.R, c.G, c.B), 1.2 * k), centre, 5.2 * k, 5.2 * k);
            dc.PushOpacity(glow);
            dc.DrawEllipse(GaugeArc.PenOf(c, 1).Brush, null, centre, 3 * k, 3 * k);
            dc.Pop();
        }
    }
}
