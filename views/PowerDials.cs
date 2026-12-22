using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Brush      = System.Windows.Media.Brush;
using Brushes    = System.Windows.Media.Brushes;
using Color      = System.Windows.Media.Color;
using Point      = System.Windows.Point;
using Pen        = System.Windows.Media.Pen;
using FontFamily = System.Windows.Media.FontFamily;
using Size       = System.Windows.Size;

namespace SMDWin.Views
{
    /// <summary>
    /// The power plan dial (Power page): a half-circle instrument scale with a needle. The scale has 14 steps: the first ten
    /// are the data colour, the last four go to orange and red — the plans that save no energy at all.
    /// Power Saver points at 4, Balanced at 7, High Performance at 10, Ultimate at 14.
    /// </summary>
    public sealed class PlanDial : FrameworkElement
    {
        public const int Steps = 14;

        public static readonly DependencyProperty LitProperty = DependencyProperty.Register(
            nameof(Lit), typeof(double), typeof(PlanDial), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>Where the needle points, 0–14.</summary>
        public double Lit { get => (double)GetValue(LitProperty); set => SetValue(LitProperty, value); }

        public string LeftLabel { get; set; } = "Saver";
        public string RightLabel { get; set; } = "Max";

        public PlanDial()
        {
            MinWidth = 120; MinHeight = 70;
            Loaded   += (_, _) => { SMDWin.Services.ThemeManager.ThemeChanged -= OnTheme; SMDWin.Services.ThemeManager.ThemeChanged += OnTheme; };
            Unloaded += (_, _) => SMDWin.Services.ThemeManager.ThemeChanged -= OnTheme;
        }

        private void OnTheme() => Dispatcher.BeginInvoke(new Action(InvalidateVisual));

        /// <summary>Moves the needle to step <paramref name="lit"/> (a short glide when animations are on).</summary>
        public void MoveTo(double lit)
        {
            lit = Math.Clamp(lit, 0, Steps);
            if (SMDWin.Services.SettingsService.Current?.EnableAnimations == true && IsLoaded)
                BeginAnimation(LitProperty, new DoubleAnimation(lit, TimeSpan.FromMilliseconds(520)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { BeginAnimation(LitProperty, null); Lit = lit; }
        }

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsInfinity(available.Width) ? 280 : available.Width;
            double h = double.IsInfinity(available.Height) ? w * 0.6 : Math.Min(available.Height, w * 0.6);
            return new Size(Math.Min(w, 420), Math.Max(MinHeight, Math.Min(h, 250)));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, W, H));
            const double labelPad = 16;
            double R = Math.Min((W - 8) / 2, H - labelPad - 6);
            if (R < 30) return;
            double cx = W / 2, cy = R + 4;
            double rIn = GaugeArc.Inner(R);
            double lit = Math.Clamp(Lit, 0, Steps);
            var data = DataInk.Base(this);
            var tipColor = DataInk.Tip(this);
            Color warn = GaugeArc.ColorOf(TryFindResource("StatusCheckBrush") as Brush, Colors.Orange);
            Color crit = GaugeArc.ColorOf(TryFindResource("StatusProblemBrush") as Brush, Colors.Red);
            const double warnFrom = 10.0 / Steps, critFrom = 12.0 / Steps;
            double plainEnd = Math.Min(lit / Steps, warnFrom);
            Color At(double x) => x >= critFrom ? crit : x >= warnFrom ? warn : DataInk.At(data, tipColor, plainEnd > 0.001 ? x / plainEnd : 0);
            GaugeArc.Draw(dc, this, cx, cy, R, lit / Steps, At, start: 180, sweep: 180, index: false,
                          zones: new[] { (warnFrom, critFrom, warn), (critFrom, 1.0, crit) });

            // the needle: from the hub to just inside the arc
            var ink = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.Black;
            double ang = (180 + 180 * lit / Steps) * Math.PI / 180;
            double len = rIn * 0.92;
            var tip = new Point(cx + len * Math.Cos(ang), cy + len * Math.Sin(ang));
            var pen = new Pen(ink, Math.Max(2.5, R * 0.03)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            pen.Freeze();
            dc.DrawLine(pen, new Point(cx, cy), tip);
            var hubFill = TryFindResource("BgCardBrush") as Brush ?? Brushes.White;
            var hubPen = new Pen(ink, Math.Max(2.5, R * 0.028)); hubPen.Freeze();
            dc.DrawEllipse(hubFill, hubPen, new Point(cx, cy), Math.Max(5, R * 0.06), Math.Max(5, R * 0.06));

            // the two ends of the scale
            var text2 = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var ui = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double fs = Math.Max(9, Math.Min(12, R * 0.085));
            var fl = new FormattedText(LeftLabel, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight, ui, fs, text2, dpi);
            var fr = new FormattedText(RightLabel, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight, ui, fs, text2, dpi);
            double midL = cx - GaugeArc.ArcRadius(R), midR = cx + GaugeArc.ArcRadius(R);
            dc.DrawText(fl, new Point(midL - fl.Width / 2, cy + 4));
            dc.DrawText(fr, new Point(midR - fr.Width / 2, cy + 4));
        }

    }

    /// <summary>
    /// A full ring with a fine scale and the percentage in the middle (Power page: the battery charge and the battery health) — the
    /// same drawing as the other dials of the app. The colour is given by the page (charge / health zone).
    /// </summary>
    public sealed class LevelRing : FrameworkElement
    {
        public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
            nameof(Value), typeof(double), typeof(LevelRing), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

        /// <summary>The theme key of the lit arc (e.g. StatusGoodBrush).</summary>
        public string FillKey { get; set; } = "DataBrush";
        public bool HasValue { get; set; } = true;

        public LevelRing()
        {
            MinWidth = 60; MinHeight = 60;
            Loaded   += (_, _) => { SMDWin.Services.ThemeManager.ThemeChanged -= OnTheme; SMDWin.Services.ThemeManager.ThemeChanged += OnTheme; };
            Unloaded += (_, _) => SMDWin.Services.ThemeManager.ThemeChanged -= OnTheme;
        }

        private void OnTheme() => Dispatcher.BeginInvoke(new Action(InvalidateVisual));

        public void Show(double value, string fillKey)
        {
            FillKey = fillKey;
            HasValue = true;
            value = Math.Clamp(value, 0, 100);
            if (SMDWin.Services.SettingsService.Current?.EnableAnimations == true && IsLoaded && Math.Abs(value - Value) > 0.5)
                BeginAnimation(ValueProperty, new DoubleAnimation(value, TimeSpan.FromMilliseconds(600)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            else { BeginAnimation(ValueProperty, null); Value = value; }
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, W, H));
            double R = Math.Min(W, H) / 2 - 2;
            if (R < 20) return;
            double cx = W / 2, cy = H / 2;
            double rIn = GaugeArc.Inner(R);
            double f = HasValue ? Math.Clamp(Value, 0, 100) / 100.0 : 0;
            var on = GaugeArc.ColorOf(TryFindResource(FillKey) as Brush, DataInk.Base(this));
            Color? tip = FillKey == "DataBrush" ? DataInk.Tip(this) : null;   // a status colour stays plain
            GaugeArc.Draw(dc, this, cx, cy, R, f, x => DataInk.At(on, tip, f > 0.001 ? x / f : 0), start: -90, sweep: 360, index: f < 0.995);

            // the percentage in the middle
            var ink = TryFindResource("TextPrimaryBrush") as Brush ?? Brushes.Black;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var mono = new Typeface(GaugeArc.NumFont(this), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            string txt = HasValue ? Math.Round(Value).ToString("F0", CultureInfo.InvariantCulture) + "%" : "—";
            double size = Math.Max(12, rIn * 0.62);
            var ft = new FormattedText(txt, CultureInfo.InvariantCulture, System.Windows.FlowDirection.LeftToRight, mono, size, ink, dpi);
            double caps = GaugeArc.CapsHeight(mono, size);
            dc.DrawText(ft, new Point(cx - ft.Width / 2, cy - ft.Baseline + caps / 2));
        }
    }
}
