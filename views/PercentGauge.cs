using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Brush      = System.Windows.Media.Brush;
using Brushes    = System.Windows.Media.Brushes;
using Color      = System.Windows.Media.Color;
using Point      = System.Windows.Point;
using Pen        = System.Windows.Media.Pen;
using FontFamily = System.Windows.Media.FontFamily;

namespace SMDWin.Views
{
    /// <summary>
    /// The percentage dial (0–100 %), drawn like the face of a measuring instrument by <see cref="GaugeArc"/>:
    ///   • the lit arc is in the data colour with a tinted tip; past WarnAt / CritAt it takes the colour of the zone;
    ///   • the zones are lightly coloured even when the value is below them, so it shows where they begin;
    ///   • with <see cref="ShowPeak"/>, a short mark on the scale holds the highest value of the last minute;
    ///   • the base colours come from the theme → works in Light and Dark.
    /// Drawn directly (OnRender) — a single visual element.
    /// </summary>
    public sealed class PercentGauge : FrameworkElement
    {
        private double _value;     // the received value
        private double _shown;     // the drawn value: slides towards _value (animations on), so the arc does not jump

        // The opening sweep: in the first seconds after the app starts, each dial fills from 0 to its value the first time it is
        // shown — once, a slower glide than the usual one. Later (other pages opened afterwards) the value appears normally.
        private const double IntroSec = 1.1;
        private bool _introDone;

        // each dial sweeps from 0 the first time it is shown, whenever that is (pages are built when first opened)
        private bool IntroAllowed =>
            !_introDone && SMDWin.Views.Fx.Motion;

        /// <summary>Starts the opening sweep if it is still due: from 0 to the current value.</summary>
        private bool TryIntro()
        {
            if (!IntroAllowed || !HasValue || !IsVisible || _value < 0.5) return false;
            _introDone = true;
            _shown = 0;
            StartGlide(IntroSec);
            return true;
        }

        public PercentGauge()
        {
            MinWidth = 36; MinHeight = 32;
            IsVisibleChanged += (_, _) => { if (IsVisible && TryIntro()) InvalidateVisual(); };
            // the colours come from the theme → redraw on a theme change (only while loaded)
            Loaded   += (_, _) => { SMDWin.Services.ThemeManager.ThemeChanged -= OnThemeChanged; SMDWin.Services.ThemeManager.ThemeChanged += OnThemeChanged; };
            Unloaded += (_, _) => { SMDWin.Services.ThemeManager.ThemeChanged -= OnThemeChanged; _busyTimer?.Stop(); StopGlide(); _shown = _value; };
        }

        private void OnThemeChanged() => Dispatcher.BeginInvoke(new Action(InvalidateVisual));

        /// <summary>The threshold from which the arc takes the warning colour (%).</summary>
        public double WarnAt { get; set; } = 75;
        /// <summary>The threshold from which the arc takes the critical colour (%).</summary>
        public double CritAt { get; set; } = 90;

        /// <summary>The colour of the normal zone. Null = AccentBrush from the theme.</summary>
        public Brush? NormalBrush { get; set; }

        /// <summary>true = the normal zone in the text colour (TextPrimaryBrush); the accent stays only for navigation and links.
        /// Taken from the theme on every draw.</summary>
        public bool UseInk { get; set; }
        public Brush WarnBrush { get; set; } = Freeze(new SolidColorBrush(Color.FromRgb(0xF9, 0x73, 0x16)));
        public Brush CritBrush { get; set; } = Freeze(new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)));

        /// <summary>Text mic sub valoare (ex. „used”).</summary>
        public string Caption { get; set; } = "";

        /// <summary>A small line under the arc (e.g. "6.2 / 8 GB"). Empty = not drawn.</summary>
        public string Footer { get; set; } = "";

        /// <summary>false = only the arc, without the value in the centre (the small variant, e.g. the Dashboard rows).</summary>
        public bool ShowValue { get; set; } = true;

        /// <summary>No data (empty arc, "—" in the centre).</summary>
        public bool HasValue { get; set; } = true;

        public double Value
        {
            get => _value;
            set
            {
                double v = double.IsFinite(value) ? Math.Clamp(value, 0, 100) : 0;
                if (ShowPeak && HasValue) _recent.Add(v, Environment.TickCount64);
                if (Math.Abs(v - _value) < 0.05 && HasValue) return;
                _value = v;
                bool animate = (SMDWin.Services.SettingsService.Current?.EnableAnimations ?? false) && IsVisible && HasValue;
                if (TryIntro()) { InvalidateVisual(); return; }
                if (animate && Math.Abs(_value - _shown) >= 0.3) StartGlide(GlideSec);
                else { StopGlide(); _shown = _value; }
                InvalidateVisual();
            }
        }

        // ── Smooth motion: the drawn value moves from where it is to the new value in a fixed time, starting and ending gently
        //    (ease in-out), so a jump from 50 to 70 % is seen as a steady sweep, not a leap followed by a crawl. A new value that
        //    arrives mid-way restarts the sweep from the current position. ──
        private const double GlideSec = 0.7;
        private bool _gliding;
        private double _glideFrom, _glideDur = GlideSec;
        private TimeSpan _glideStart = TimeSpan.MinValue;

        private void StartGlide(double durationSec)
        {
            _glideFrom = _shown;
            _glideDur = durationSec;
            _glideStart = TimeSpan.MinValue;   // taken from the next frame
            if (_gliding) return;
            _gliding = true;
            CompositionTarget.Rendering += OnGlideFrame;
        }

        private void StopGlide()
        {
            if (!_gliding) return;
            _gliding = false;
            CompositionTarget.Rendering -= OnGlideFrame;
        }

        private void OnGlideFrame(object? sender, EventArgs e)
        {
            var now = e is RenderingEventArgs re ? re.RenderingTime : TimeSpan.Zero;
            if (_glideStart == TimeSpan.MinValue) _glideStart = now;
            double p = _glideDur <= 0 ? 1 : Math.Clamp((now - _glideStart).TotalSeconds / _glideDur, 0, 1);
            double k = p < 0.5 ? 4 * p * p * p : 1 - Math.Pow(-2 * p + 2, 3) / 2;   // ease in-out (cubic)
            _shown = _glideFrom + (_value - _glideFrom) * k;
            if (p >= 1 || !IsVisible) { _shown = _value; StopGlide(); }
            InvalidateVisual();
        }

        // ── "Working" animation: a bright arc (comet) goes around the dial while Busy = true ──
        private bool _busy;
        private double _phase;
        private System.Windows.Threading.DispatcherTimer? _busyTimer;

        public bool Busy
        {
            get => _busy;
            set
            {
                if (_busy == value) return;
                _busy = value;
                if (value)
                {
                    _busyTimer ??= new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) };
                    _busyTimer.Tick -= BusyTick; _busyTimer.Tick += BusyTick;
                    _busyTimer.Start();
                }
                else _busyTimer?.Stop();
                InvalidateVisual();
            }
        }

        private void BusyTick(object? s, EventArgs e) { _phase += 0.45; InvalidateVisual(); }

        private static Brush Freeze(SolidColorBrush b) { b.Freeze(); return b; }

        /// <summary>The zone colour for a given percentage value.</summary>
        public Brush ZoneBrush(double pct)
        {
            if (pct >= CritAt) return CritBrush;
            if (pct >= WarnAt) return WarnBrush;
            if (NormalBrush != null) return NormalBrush;
            if (UseInk && TryFindResource("TextPrimaryBrush") is Brush ink) return ink;
            return (TryFindResource("DataBrush") as Brush) ?? (TryFindResource("AccentBrush") as Brush) ?? Brushes.DodgerBlue;
        }

        /// <summary>true = the highest value of the last minute stays marked on the scale (loads and temperatures).</summary>
        public bool ShowPeak { get; set; }
        private readonly SMDWin.Services.RecentPeak _recent = new();
        /// <summary>true = the dial shows a load, a use or a rate: with Spectrum it takes the colours of the load scale. Dials where more is
        /// better (health, life left) leave it off.</summary>
        public bool IsLoad { get; set; }
        internal bool ByValue => IsLoad && ValueInk.On;

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, W, H));
            if (W < 30 || H < 26) return;

            var text1 = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.Black;
            var text2 = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var mono = new Typeface(GaugeArc.NumFont(this), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var ui = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

            // The 270° arc takes ~1.71R vertically; leave room at the bottom for the Footer if there is one
            double footerPad = string.IsNullOrEmpty(Footer) ? 0 : 14;
            double R = Math.Min((W - 8) / 2, (H - 6 - footerPad) / 1.71);
            if (R < 12) return;
            double cx = W / 2, cy = R + 4;
            double fill = HasValue ? _shown / 100.0 : 0;
            var data = GaugeArc.ColorOf(NormalBrush ?? (UseInk ? text1 : null), DataInk.Base(this));
            Color? tip = NormalBrush == null && !UseInk ? DataInk.Tip(this) : null;
            Color warn = GaugeArc.ColorOf(WarnBrush, data), crit = GaugeArc.ColorOf(CritBrush, data);

            if (_busy)
                GaugeArc.DrawComet(dc, this, cx, cy, R, _phase / 40.0, DataInk.Base(this));   // _phase grows by 0.45 every 40 ms: a turn in 3.6 s
            else
            {
                // the plain part ends where the first zone begins; its tip is the end of the lit part inside it
                double plainEnd = Math.Min(fill, Math.Min(WarnAt, CritAt) / 100.0);
                Color At(double x) => ByValue ? ValueInk.At(SMDWin.Services.ScaleKind.Load, x * 100, this)
                                    : x * 100 >= CritAt ? crit : x * 100 >= WarnAt ? warn
                                    : DataInk.At(data, tip, plainEnd > 0.001 ? x / plainEnd : 0);
                var zones = new System.Collections.Generic.List<(double, double, Color)>();
                if (WarnAt < 100 && !ByValue) zones.Add((WarnAt / 100.0, Math.Min(1, CritAt / 100.0), warn));
                if (CritAt < 100 && !ByValue) zones.Add((CritAt / 100.0, 1, crit));
                double hold = ShowPeak && HasValue ? _recent.Max(Environment.TickCount64) / 100.0 : double.NaN;
                GaugeArc.Draw(dc, this, cx, cy, R, fill, At, hold, zones: zones);
            }

            if (!ShowValue) return;

            // The value in the centre (the colour of the current zone) + a small legend
            string valTxt = HasValue ? _shown.ToString("F0", CultureInfo.InvariantCulture) + "%" : "—";
            double valueSize = Math.Max(14, R * 0.42);
            var fv = new FormattedText(valTxt, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                                       mono, valueSize, HasValue ? ZoneBrush(_shown) : text1, dpi);
            FormattedText? fc = string.IsNullOrEmpty(Caption) ? null
                : new FormattedText(Caption, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                                    ui, Math.Max(9, R * 0.15), text2, dpi);
            // the figures sit exactly on the centre of the arc (as in the card dials), the legend under them
            var (valueTop, captionTop) = SMDWin.Services.GaugeTextLayout.Center(cy, fv.Baseline, GaugeArc.CapsHeight(mono, valueSize));
            dc.DrawText(fv, new Point(cx - fv.Width / 2, valueTop));
            if (fc != null) dc.DrawText(fc, new Point(cx - fc.Width / 2, captionTop));
            if (!string.IsNullOrEmpty(Footer))
            {
                var ff = new FormattedText(Footer, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight,
                                           ui, Math.Max(9, R * 0.14), text2, dpi);
                dc.DrawText(ff, new Point(cx - ff.Width / 2, cy + R * 0.72));
            }
        }
    }
}
