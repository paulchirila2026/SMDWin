using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

using Brush  = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color  = System.Windows.Media.Color;
using Pen    = System.Windows.Media.Pen;
using Point  = System.Windows.Point;
using Size   = System.Windows.Size;

namespace SMDWin.Views
{
    /// <summary>
    /// The SMD Win logo — a dial with a pulse line inside — drawn as vectors, so it is sharp at any size and every part can be
    /// animated. A blue arc, one gap, then a short hot end (orange → red), like the red zone of a measuring instrument.
    /// The same drawing as Assets/smdwin.ico.
    ///  • <see cref="Level"/>: how far the dial is lit (0…14; the units are kept from the first, segmented logo).
    ///  • <see cref="PulseProgress"/>: how much of the pulse line is drawn (0…1).
    ///  • <see cref="PulseDot"/>: a light dot running along the pulse (0…1; negative = hidden).
    ///  • <see cref="PulseScale"/>: a short "beat" of the pulse (1 = normal).
    ///  • <see cref="PulseGlow"/>: a soft halo around the pulse line (0…1), used with the scale for the heartbeat.
    ///  • <see cref="PulseStart"/>: where the drawn part of the pulse begins (0…1) — with PulseProgress it draws and erases
    ///    the line like a monitor trace.
    ///  • <see cref="Glint"/>: a light passing over the arc (position 0…14; negative = none).
    ///  • <see cref="ThickRing"/>: a slightly thicker ring (taskbar / tray look).
    ///  • <see cref="ShowScale"/>: the fine scale of the app's dials outside the ring (the splash, where the logo is the progress).
    ///  • <see cref="Spin"/>: loading mode — two opposite lights run around the arc (negative = off).
    /// Smaller sizes have a thicker ring and a shorter, bolder pulse, so the logo still reads at 16 px.
    /// Geometry in a 256 × 256 box: centre (128, 143), arc of 270° starting at the lower left, clockwise.
    /// </summary>
    public class SmdLogo : FrameworkElement
    {
        /// <summary>One drawing of the logo: ring thickness and radius, pulse thickness and line, and the half-gap before the hot end.</summary>
        private sealed record Spec(double RingW, double R, double PulseW, Point[] Pulse, double HotFrom);

        private const double Cx = 128, Cy = 143, Start = 135, Span = 270, ColdTo = 0.74;

        private static Point[] Line(params double[] xy)
        {
            var p = new Point[xy.Length / 2];
            for (int i = 0; i < p.Length; i++) p[i] = new Point(xy[2 * i], Cy + xy[2 * i + 1]);
            return p;
        }
        private static readonly Point[] LongPulse  = Line(58, 0, 96, 0, 115, -46, 140, 48, 159, -8, 170, 0, 198, 0);
        private static readonly Point[] MidPulse   = Line(64, 0, 97, 0, 115, -44, 140, 46, 158, 0, 192, 0);
        private static readonly Point[] ShortPulse = Line(72, 0, 100, 0, 117, -42, 139, 44, 156, 0, 184, 0);

        private static readonly Spec Full   = new(19, 112.5, 12, LongPulse, 0.81);
        private static readonly Spec Thick  = new(22, 111, 14, LongPulse, 0.815);
        private static readonly Spec Scaled = new(14, 100, 11, LongPulse, 0.80);   // room for the scale outside the ring
        private static readonly Spec Mid    = new(27, 108.5, 19, MidPulse, 0.85);     // 28–40 px
        private static readonly Spec Small  = new(33, 105.5, 24, MidPulse, 0.85);     // 20–27 px
        private static readonly Spec Tiny   = new(38, 103, 29, ShortPulse, 0.86);     // under 20 px

        // the colours along the two arcs
        private static readonly (double At, Color C)[] Cold = { (0, Rgb(0x22, 0xC8, 0xFF)), (0.55, Rgb(0x2B, 0x8C, 0xFF)), (1, Rgb(0x3F, 0x6B, 0xFF)) };
        private static readonly (double At, Color C)[] Hot  = { (0, Rgb(0xFF, 0xAB, 0x2E)), (1, Rgb(0xFF, 0x3B, 0x4A)) };
        private static readonly Color PulseColor = Rgb(0x2F, 0x86, 0xFF);
        private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);

        private static Color Ramp((double At, Color C)[] ramp, double t)
        {
            t = Math.Clamp(t, 0, 1);
            for (int i = 1; i < ramp.Length; i++)
                if (t <= ramp[i].At) return DataInk.Mix(ramp[i - 1].C, ramp[i].C, (t - ramp[i - 1].At) / (ramp[i].At - ramp[i - 1].At));
            return ramp[^1].C;
        }

        /// <summary>The colour at a position of the whole dial (0–1).</summary>
        internal static Color ColorAt(double x) => x <= ColdTo + 0.03 ? Ramp(Cold, x / ColdTo) : Ramp(Hot, (x - 0.8) / 0.2);

        /// <summary>The logo as plain strokes in its 256 box, for places that do not draw with WPF (the PDF reports):
        /// arc pieces (start angle and sweep in degrees, clockwise) and the pulse line.</summary>
        internal static (double Cx, double Cy, double R, double RingW, double PulseW, Point[] Pulse, List<(double StartDeg, double SweepDeg, Color C, bool RoundEnd)> Arcs) Strokes(double size)
        {
            var s = SpecFor(size, false, false);
            var arcs = new List<(double, double, Color, bool)>();
            void Band(double a, double b, (double, Color)[] ramp, int n)
            {
                for (int i = 0; i < n; i++)
                    arcs.Add((Start + Span * (a + (b - a) * i / n), Span * (b - a) / n + (i < n - 1 ? 0.6 : 0), Ramp(ramp, (i + 0.5) / n), i == 0 || i == n - 1));
            }
            Band(0, ColdTo, Cold, 24); Band(s.HotFrom, 1, Hot, 8);
            return (Cx, Cy, s.R, s.RingW, s.PulseW, s.Pulse, arcs);
        }

        private static Spec SpecFor(double size, bool thick, bool scale)
            => scale && size >= 40 ? Scaled : size < 20 ? Tiny : size < 27.5 ? Small : size < 40 ? Mid : thick ? Thick : Full;

        // ── properties ───────────────────────────────────────────────────
        public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty PulseProgressProperty = DependencyProperty.Register(nameof(PulseProgress), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty PulseDotProperty = DependencyProperty.Register(nameof(PulseDot), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(-1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty PulseScaleProperty = DependencyProperty.Register(nameof(PulseScale), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty PulseGlowProperty = DependencyProperty.Register(nameof(PulseGlow), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty PulseStartProperty = DependencyProperty.Register(nameof(PulseStart), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty GlintProperty = DependencyProperty.Register(nameof(Glint), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(-10.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty SpinProperty = DependencyProperty.Register(nameof(Spin), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(-1.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty DimOpacityProperty = DependencyProperty.Register(nameof(DimOpacity), typeof(double), typeof(SmdLogo),
            new FrameworkPropertyMetadata(0.18, FrameworkPropertyMetadataOptions.AffectsRender));

        public double Level         { get => (double)GetValue(LevelProperty);         set => SetValue(LevelProperty, value); }
        public double PulseProgress { get => (double)GetValue(PulseProgressProperty); set => SetValue(PulseProgressProperty, value); }
        public double PulseDot      { get => (double)GetValue(PulseDotProperty);      set => SetValue(PulseDotProperty, value); }
        public double PulseScale    { get => (double)GetValue(PulseScaleProperty);    set => SetValue(PulseScaleProperty, value); }
        public double PulseGlow     { get => (double)GetValue(PulseGlowProperty);     set => SetValue(PulseGlowProperty, value); }
        public double PulseStart    { get => (double)GetValue(PulseStartProperty);    set => SetValue(PulseStartProperty, value); }
        public double Glint         { get => (double)GetValue(GlintProperty);         set => SetValue(GlintProperty, value); }
        /// <summary>The fine scale outside the ring. Plain property: set before the first render.</summary>
        public bool ShowScale { get; set; }
        /// <summary>The thicker ring (taskbar / tray look). Plain property: set before the first render.</summary>
        public bool ThickRing { get; set; }
        public double Spin          { get => (double)GetValue(SpinProperty);          set => SetValue(SpinProperty, value); }
        /// <summary>
        /// The colour of the unlit arc, when it must not follow the app's theme — the tray icon sits on the Windows taskbar,
        /// whose light/dark setting is separate from SMD Win's (null = the theme's secondary text colour).
        /// </summary>
        public Color? DimColor { get; set; }
        /// <summary>Opacity of the unlit arc.</summary>
        public double DimOpacity    { get => (double)GetValue(DimOpacityProperty);    set => SetValue(DimOpacityProperty, value); }

        /// <summary>The top of the Level range (kept from the first, segmented logo).</summary>
        public const int SegmentCount = 14;

        public SmdLogo()
        {
            SnapsToDevicePixels = true;
            // the unlit colour follows the theme
            SMDWin.Services.ThemeManager.ThemeChanged += OnTheme;
            Unloaded += (_, _) => SMDWin.Services.ThemeManager.ThemeChanged -= OnTheme;
            Loaded += (_, _) => { SMDWin.Services.ThemeManager.ThemeChanged -= OnTheme; SMDWin.Services.ThemeManager.ThemeChanged += OnTheme; };
        }

        private void OnTheme() => Dispatcher.InvokeAsync(InvalidateVisual);

        protected override Size MeasureOverride(Size available)
        {
            double w = double.IsNaN(Width) ? 24 : Width, h = double.IsNaN(Height) ? w : Height;
            return new Size(w, h);
        }

        // ── drawing ──────────────────────────────────────────────────────
        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 0) return;
            var spec = SpecFor(size, ThickRing, ShowScale);

            dc.PushTransform(new TranslateTransform((ActualWidth - size) / 2, (ActualHeight - size) / 2));
            dc.PushTransform(new ScaleTransform(size / 256, size / 256));

            // the unlit dial: each arc in its own colour, faint — or one neutral colour on the Windows taskbar
            double dim = DimColor.HasValue ? DimOpacity : Math.Min(1, DimOpacity + 0.06);
            var coldDim = Faint(DimColor ?? Ramp(Cold, 0.6), dim);
            var hotDim  = Faint(DimColor ?? Ramp(Hot, 0.4), dim);
            double lit = Math.Clamp(Level / SegmentCount, 0, 1), spin = Spin;
            if (spin >= 0) lit = 0;
            if (lit < ColdTo) dc.DrawGeometry(null, RoundPen(coldDim, spec.RingW), Arc(spec.R, 0, ColdTo));
            if (lit < 1) dc.DrawGeometry(null, RoundPen(hotDim, spec.RingW), Arc(spec.R, spec.HotFrom, 1));

            if (spin >= 0)
            {
                // two opposite heads, each with a fading tail
                for (int h = 0; h < 2; h++)
                    for (int k = 0; k < 8; k++)
                    {
                        double b = ((spin / SegmentCount + h * 0.5 - k * 0.02) % 1 + 1) % 1, a = Math.Max(0, b - 0.022);
                        if (b - a < 0.004) continue;
                        dc.DrawGeometry(null, FlatPen(Faint(ColorAt(b), 1 - k / 8.0), spec.RingW), Arc(spec.R, a, b));
                    }
            }
            else
            {
                Band(dc, spec, 0, ColdTo, lit, Cold, 40);
                Band(dc, spec, spec.HotFrom, 1, lit, Hot, 12);
            }

            // the glint: a white sheen that passes over the lit part
            double g0 = Glint / SegmentCount;
            if (g0 > -0.12 && g0 < 1.12)
                for (int k = -5; k <= 5; k++)
                {
                    double a = g0 + k * 0.02, b = Math.Min(lit, a + 0.021);
                    if (a < 0 || b <= a || (b > ColdTo && a < spec.HotFrom)) continue;
                    dc.DrawGeometry(null, FlatPen(Color.FromArgb((byte)(150 * (1 - Math.Abs(k) / 6.0)), 255, 255, 255), spec.RingW), Arc(spec.R, a, b));
                }

            if (ShowScale && size >= 40) DrawScale(dc, spec, lit);
            DrawPulse(dc, spec, spin >= 0 ? 0.35 : 1.0);   // S132: the small ring keeps its pulse too (it looked empty without)
            dc.Pop(); dc.Pop();
        }

        /// <summary>One arc of the dial, lit up to <paramref name="lit"/> (a position of the whole dial), with round ends.</summary>
        private static void Band(DrawingContext dc, Spec spec, double from, double to, double lit, (double At, Color C)[] ramp, int pieces)
        {
            double end = Math.Min(to, lit);
            if (end <= from + 0.001) return;
            Color At(double x) => Ramp(ramp, (x - from) / (to - from));
            double step = (to - from) / pieces;
            for (int i = 0; i < pieces; i++)
            {
                double a = from + i * step, b = Math.Min(end, a + step + 0.003);   // a hair of overlap hides the joints
                if (a >= end) break;
                dc.DrawGeometry(null, FlatPen(At(a + step / 2), spec.RingW), Arc(spec.R, a, b));
            }
            dc.DrawEllipse(FlatPen(At(from), 1).Brush, null, OnArc(spec.R, from), spec.RingW / 2, spec.RingW / 2);
            dc.DrawEllipse(FlatPen(At(end), 1).Brush, null, OnArc(spec.R, end), spec.RingW / 2, spec.RingW / 2);
        }

        /// <summary>The scale of the app's dials: short marks every 2 %, longer ones every 10 %; they light up with the arc.</summary>
        private static void DrawScale(DrawingContext dc, Spec spec, double lit)
        {
            for (int i = 0; i <= 50; i++)
            {
                double x = i / 50.0;
                bool major = i % 5 == 0, on = x <= lit + 0.001 && lit > 0.002;
                var c = on ? Faint(ColorAt(x), major ? 0.95 : 0.6) : Color.FromArgb(major ? (byte)0x70 : (byte)0x3C, 0x9A, 0xA6, 0xB8);
                dc.DrawLine(FlatPen(c, major ? 2.6 : 2.0), OnArc(113, x), OnArc(major ? 124 : 119, x));
            }
        }

        private static Color Faint(Color c, double opacity) => Color.FromArgb((byte)(255 * Math.Clamp(opacity, 0, 1)), c.R, c.G, c.B);
        private static Pen FlatPen(Color c, double w) => GaugeArc.PenOf(c, w);
        private static Pen RoundPen(Color c, double w)
        {
            var p = new Pen(FlatPen(c, 1).Brush, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            return p;
        }
        private static Point OnArc(double r, double x) => GaugeArc.Pt(Cx, Cy, r, Start + Span * x);
        private static Geometry Arc(double r, double a, double b) => GaugeArc.Arc(Cx, Cy, r, Start + Span * a, Start + Span * b);

        private void DrawPulse(DrawingContext dc, Spec spec, double opacity)
        {
            double progress = Math.Clamp(PulseProgress, 0, 1);
            double from = Math.Clamp(PulseStart, 0, 1);
            if (progress <= from + 0.001) return;
            var PulsePts = spec.Pulse;
            var grad = FlatPen(PulseColor, 1).Brush;
            var pen = new Pen(grad, spec.PulseW) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();

            double scale = PulseScale;
            if (Math.Abs(scale - 1) > 0.001) dc.PushTransform(new ScaleTransform(scale, scale, Cx, Cy));
            if (opacity < 1) dc.PushOpacity(opacity);

            // the drawn part of the polyline, by length
            double total = 0;
            for (int i = 1; i < PulsePts.Length; i++) total += (PulsePts[i] - PulsePts[i - 1]).Length;
            double want = total * progress, skip = total * from, acc = 0;
            Point At(double l)
            {
                double a = 0;
                for (int i = 1; i < PulsePts.Length; i++)
                {
                    double len = (PulsePts[i] - PulsePts[i - 1]).Length;
                    if (a + len >= l) return PulsePts[i - 1] + (PulsePts[i] - PulsePts[i - 1]) * ((l - a) / len);
                    a += len;
                }
                return PulsePts[^1];
            }
            var g = new StreamGeometry();
            using (var ctx = g.Open())
            {
                // from PulseStart to PulseProgress along the polyline (the corners in between kept)
                ctx.BeginFigure(At(skip), false, false);
                for (int i = 1; i < PulsePts.Length; i++)
                {
                    double len = (PulsePts[i] - PulsePts[i - 1]).Length;
                    if (acc + len > skip && acc + len < want) ctx.LineTo(PulsePts[i], true, true);
                    acc += len;
                }
                ctx.LineTo(At(want), true, true);
            }
            g.Freeze();
            double glow = Math.Clamp(PulseGlow, 0, 1);
            if (glow > 0.01)
            {
                // the heartbeat's halo: the same line, wider and faint, under the real one
                var halo = new Pen(grad, spec.PulseW + 26 * glow) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                halo.Freeze();
                dc.PushOpacity(0.28 * glow);
                dc.DrawGeometry(null, halo, g);
                dc.Pop();
            }
            dc.DrawGeometry(null, pen, g);

            // the travelling dot
            double dot = PulseDot;
            if (dot >= 0 && dot <= 1)
            {
                double at = total * dot; acc = 0;
                for (int i = 1; i < PulsePts.Length; i++)
                {
                    double len = (PulsePts[i] - PulsePts[i - 1]).Length;
                    if (acc + len >= at)
                    {
                        var p = PulsePts[i - 1] + (PulsePts[i] - PulsePts[i - 1]) * ((at - acc) / len);
                        // fades in at the start and out at the end of its run
                        double a = Math.Min(1, Math.Min(dot / 0.12, (1 - dot) / 0.12));
                        var dotGlow = new RadialGradientBrush(Color.FromArgb((byte)(150 * a), 255, 255, 255), Color.FromArgb(0, 255, 255, 255));
                        dotGlow.Freeze();
                        dc.DrawEllipse(dotGlow, null, p, 22, 22);
                        var core = new SolidColorBrush(Color.FromArgb((byte)(240 * a), 255, 255, 255)); core.Freeze();
                        dc.DrawEllipse(core, null, p, 7.5, 7.5);
                        break;
                    }
                    acc += len;
                }
            }

            if (opacity < 1) dc.Pop();
            if (Math.Abs(scale - 1) > 0.001) dc.Pop();
        }

        // ── ready-made animations ────────────────────────────────────────
        private static bool AnimationsOn => SMDWin.Services.SettingsService.Current.EnableAnimations;

        /// <summary>Moves the lit level smoothly to <paramref name="to"/> (segments) over <paramref name="ms"/>.</summary>
        public void AnimateLevel(double to, double ms, IEasingFunction? ease = null)
        {
            if (!AnimationsOn || ms <= 0) { BeginAnimation(LevelProperty, null); Level = to; return; }
            BeginAnimation(LevelProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms))
                { EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut } }, HandoffBehavior.SnapshotAndReplace);
        }

        /// <summary>One short "beat" of the pulse line.</summary>
        public void Beat(double speed = 1.0)
        {
            if (!AnimationsOn) return;
            BeginAnimation(PulseScaleProperty, new DoubleAnimation(1.0, 1.14, TimeSpan.FromMilliseconds(180))
                { AutoReverse = true, SpeedRatio = speed, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }

        /// <summary>
        /// A heartbeat for the pulse line: a strong beat and a smaller one right after it ("lub-dub"), each with a soft halo,
        /// then a rest — about 70 beats a minute, so it reads as calm. Runs until <see cref="StopHeartbeat"/>.
        /// </summary>
        public void StartHeartbeat(TimeSpan? begin = null, double speed = 1.0) => Heartbeat(begin, forever: true, speed);

        /// <summary>One "lub-dub" (used when a live reading peaks).</summary>
        public void StartHeartbeatOnce(double speed = 1.0) => Heartbeat(null, forever: false, speed);

        /// <param name="speed">1 = normal; 2 = twice as fast. <paramref name="begin"/> is already in real time.</param>
        private void Heartbeat(TimeSpan? begin, bool forever, double speed = 1.0)
        {
            if (!AnimationsOn) return;
            var cycle = TimeSpan.FromMilliseconds(forever ? 2600 : 720);
            var repeat = forever ? RepeatBehavior.Forever : new RepeatBehavior(1);
            var fill = forever ? FillBehavior.HoldEnd : FillBehavior.Stop;
            var scale = new DoubleAnimationUsingKeyFrames { Duration = cycle, RepeatBehavior = repeat, BeginTime = begin, FillBehavior = fill, SpeedRatio = speed };
            var glow  = new DoubleAnimationUsingKeyFrames { Duration = cycle, RepeatBehavior = repeat, BeginTime = begin, FillBehavior = fill, SpeedRatio = speed };
            var up   = new CubicEase { EasingMode = EasingMode.EaseOut };
            var down = new CubicEase { EasingMode = EasingMode.EaseInOut };
            void K(DoubleAnimationUsingKeyFrames a, double ms, double v, IEasingFunction e) =>
                a.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), e));
            K(scale, 0, 1.00, up);   K(scale, 110, 1.11, up);  K(scale, 250, 1.00, down);
            K(scale, 330, 1.05, up); K(scale, 480, 1.00, down); K(scale, cycle.TotalMilliseconds, 1.00, down);
            K(glow, 0, 0.0, up);     K(glow, 110, 1.0, up);    K(glow, 280, 0.25, down);
            K(glow, 350, 0.6, up);   K(glow, 700, 0.0, down);  K(glow, cycle.TotalMilliseconds, 0.0, down);
            BeginAnimation(PulseScaleProperty, scale);
            BeginAnimation(PulseGlowProperty, glow);
        }

        public void StopHeartbeat()
        {
            BeginAnimation(PulseScaleProperty, null);
            BeginAnimation(PulseGlowProperty, null);
        }

        /// <summary>Loading mode on/off: two opposite lights run around the arc (about one turn per 1.6 s).</summary>
        public void SetSpinning(bool on, double speed = 1.0)
        {
            if (!on || !AnimationsOn) { BeginAnimation(SpinProperty, null); Spin = on ? 0 : -1; return; }
            BeginAnimation(SpinProperty, new DoubleAnimation(0, SegmentCount, TimeSpan.FromMilliseconds(1600 / speed)) { RepeatBehavior = RepeatBehavior.Forever });
        }
    }
}
