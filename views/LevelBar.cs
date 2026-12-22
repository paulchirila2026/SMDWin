using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Services;
using Brush   = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Size    = System.Windows.Size;

namespace SMDWin.Views
{
    /// <summary>
    /// The level bar of the app: a thin solid bar with rounded ends, filled up to <see cref="Percent"/>. The fill is a theme
    /// brush (<see cref="FillKey"/>); the default one, DataBarBrush, has the tinted tip of the dials.
    /// </summary>
    public sealed class LevelBar : FrameworkElement
    {
        private double _percent;
        private string _fillKey = "DataBarBrush";

        public double Percent { get => _percent; set { _percent = value; InvalidateVisual(); } }
        public string FillKey { get => _fillKey; set { _fillKey = value ?? "DataBarBrush"; InvalidateVisual(); } }
        /// <summary>A fixed fill, when the colour is computed and is not in the theme (the marks of the benchmark). Null = FillKey.</summary>
        public Brush? Fill { get => _fill; set { _fill = value; InvalidateVisual(); } }
        private Brush? _fill;

        public LevelBar()
        {
            Height = 6;
            VerticalAlignment = VerticalAlignment.Center;
            Loaded   += (_, _) => { ThemeManager.ThemeChanged -= OnTheme; ThemeManager.ThemeChanged += OnTheme; };
            Unloaded += (_, _) => ThemeManager.ThemeChanged -= OnTheme;
        }

        private void OnTheme() => Dispatcher.BeginInvoke(new Action(InvalidateVisual));

        protected override Size MeasureOverride(Size available)
            => new(double.IsInfinity(available.Width) ? 120 : available.Width, double.IsNaN(Height) ? 6 : Height);

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            if (W < 4 || H < 2) return;
            double r = H / 2;
            var track = TryFindResource("GaugeTrackBrush") as Brush ?? TryFindResource("BorderBrush2") as Brush ?? Brushes.LightGray;
            dc.DrawRoundedRectangle(track, null, new Rect(0, 0, W, H), r, r);
            double f = double.IsFinite(_percent) ? Math.Clamp(_percent / 100.0, 0, 1) : 0;
            if (f <= 0) return;
            var fill = _fill ?? (_fillKey == "DataBarBrush" && ValueInk.On ? ValueInk.Along(ScaleKind.Load, 0, W, 0, 100, this, horizontal: true) : null)
                       ?? TryFindResource(_fillKey) as Brush ?? TryFindResource("DataBrush") as Brush ?? Brushes.SteelBlue;
            dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, Math.Max(H, W * f), H), r, r);
        }
    }
}
