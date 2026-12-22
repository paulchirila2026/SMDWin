using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using SMDWin.Services;
using Brush   = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Pen     = System.Windows.Media.Pen;
using Size    = System.Windows.Size;

namespace SMDWin.Views
{
    /// <summary>
    /// The battery drawing (Power page, System Info): the outline with its terminal and, inside, a solid level in the colour of
    /// the charge (green / orange / red) whose end is a little lighter. While the battery charges, the part about to fill
    /// breathes; with animations off it stays faintly lit. Colours come from the theme.
    /// </summary>
    public sealed class BatteryPicture : FrameworkElement
    {
        private const double Stroke = 2;      // the outline thickness
        private const double Nub = 5;         // how far the terminal stands out of the body
        private const double Corner = 7;      // the body rounding
        private const double Inset = 5;       // from the edge of the body to the level

        private readonly DispatcherTimer _pulse;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _percent;
        private bool _charging;
        private bool _hasReading = true;

        /// <summary>The charge, 0–100.</summary>
        public double Percent
        {
            get => _percent;
            set { if (Math.Abs(_percent - value) < 0.01) return; _percent = value; UpdatePulse(); InvalidateVisual(); }
        }

        public bool Charging
        {
            get => _charging;
            set { if (_charging == value) return; _charging = value; UpdatePulse(); InvalidateVisual(); }
        }

        /// <summary>false = the charge could not be read: an empty battery.</summary>
        public bool HasReading
        {
            get => _hasReading;
            set { if (_hasReading == value) return; _hasReading = value; UpdatePulse(); InvalidateVisual(); }
        }

        public BatteryPicture()
        {
            _pulse = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(80) };
            _pulse.Tick += (_, _) => InvalidateVisual();
            Loaded   += (_, _) => { ThemeManager.ThemeChanged -= OnTheme; ThemeManager.ThemeChanged += OnTheme; UpdatePulse(); };
            Unloaded += (_, _) => { ThemeManager.ThemeChanged -= OnTheme; _pulse.Stop(); };
            IsVisibleChanged += (_, _) => UpdatePulse();
        }

        private void OnTheme() => Dispatcher.BeginInvoke(new Action(InvalidateVisual));

        /// <summary>The pulse runs only while there is something to show: charging, not full, the drawing is on screen, animations are on.</summary>
        private void UpdatePulse()
        {
            bool run = _charging && _hasReading && _percent < 100 && IsLoaded && IsVisible
                       && SettingsService.Current.EnableAnimations;
            if (run == _pulse.IsEnabled) return;
            if (run) _pulse.Start(); else _pulse.Stop();
        }

        protected override Size MeasureOverride(Size available)
        {
            var n = new Size(132, 58);
            return new Size(Math.Min(n.Width, available.Width), Math.Min(n.Height, available.Height));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            if (W < 24 || H < 24) return;

            Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;
            var outline = Res("TextPrimaryBrush", Brushes.Black);
            var off     = Res("TextSecondaryBrush", Brushes.Gray);
            Brush ZoneBrush(BatteryZone z) => z switch
            {
                BatteryZone.Crit => Res("StatusCritBrush", Brushes.Red),
                BatteryZone.Warn => Res("StatusWarnBrush", Brushes.Orange),
                _                => Res("StatusOkBrush", Brushes.Green),
            };

            double nubH = Math.Round(H * 0.34);
            var body = new Rect(Stroke / 2, Stroke / 2, W - Nub - Stroke, H - Stroke);
            var nub  = new Rect(W - Nub - Stroke, (H - nubH) / 2, Nub + Stroke, nubH);

            // the outline and the terminal together (the terminal goes slightly under the outline, so the joint does not show)
            dc.PushOpacity(0.85);
            dc.DrawRoundedRectangle(outline, null, nub, 2.5, 2.5);
            dc.DrawRoundedRectangle(null, new Pen(outline, Stroke), body, Corner, Corner);
            dc.Pop();

            var inner = new Rect(body.X - Stroke / 2 + Inset, body.Y - Stroke / 2 + Inset, body.Width + Stroke - 2 * Inset, body.Height + Stroke - 2 * Inset);
            if (inner.Width < 4 || inner.Height < 4) return;
            const double radius = 2.5;
            dc.PushOpacity(0.14);
            dc.DrawRoundedRectangle(off, null, inner, radius, radius);
            dc.Pop();
            if (!_hasReading) return;

            var (fill, chargeTo) = BatteryLevel.Parts(_percent, _charging);
            var level = GaugeArc.ColorOf(ZoneBrush(BatteryLevel.ZoneOf(_percent)), Colors.Green);
            // both parts are cut to the rounded shape of the inside, so their inner edges stay straight
            dc.PushClip(new RectangleGeometry(inner, radius, radius));
            if (chargeTo > fill)
            {
                dc.PushOpacity(_pulse.IsEnabled ? BatteryLevel.PulseOpacity(_clock.Elapsed.TotalSeconds / BatteryLevel.PulseSeconds) : 0.35);
                dc.DrawRectangle(GaugeArc.PenOf(level, 1).Brush, null, new Rect(inner.X, inner.Y, inner.Width * chargeTo, inner.Height));
                dc.Pop();
            }
            if (fill > 0)
            {
                var brush = new LinearGradientBrush(DataInk.Stops(level, DataInk.Mix(level, Colors.White, 0.5)), new System.Windows.Point(0, 0), new System.Windows.Point(1, 0));
                brush.Freeze();
                dc.DrawRectangle(brush, null, new Rect(inner.X, inner.Y, Math.Max(2, inner.Width * fill), inner.Height));
            }
            dc.Pop();
        }
    }
}
