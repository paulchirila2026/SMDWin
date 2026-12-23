using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Device = SharpDX.Direct3D11.Device;
using Point = System.Windows.Point;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using FontFamily = System.Windows.Media.FontFamily;
using FlowDirection = System.Windows.FlowDirection;

namespace SMDWin.Services.Scene
{
    public sealed class HudState
    {
        public float Scale, Fps; public int Info, Stage, StageNumber, StageCount, FrameAt; public double Ran, Left, StageFrac; public string Level = "", Card = "", Note = ""; public bool Auto, Ready; public long VideoTestedMB, VideoHeldMB, VramMB; public float[] FrameMs = Array.Empty<float>();
    }

    /// <summary>The finished pictures of the card and of the digits, as bytes ready for the graphics card.</summary>
    public sealed class HudPicture { public long Version; public int W, H, DW, DH; public byte[] Card = Array.Empty<byte>(); public byte[]? Digits; public float Scale; }

    /// <summary>
    /// Writes the card in the top right corner of the game test: the hour, the test time and what every part does. Drawn a few times a
    /// second on its own thread; only the rolling digits of the clock are placed every frame, by the graphics card.
    /// </summary>
    public sealed class HudPainter : IDisposable
    {
        // sizes at 1080 lines
        public const double Width = 372, Big = 46, BigW = 27.5, Small = 26, SmallW = 15.5, ClockX = 18, ClockY = 14, SepW = 13, CommaW = 9;
        private readonly Func<string, string> _tr; private readonly AutoResetEvent _go = new(false); private volatile bool _stop; private volatile HudState? _ask; private long _ver; private float _digitsFor;
        public volatile HudPicture? Latest;
        /// <summary>How far the tightest line goes over the width of the card (below zero = it fits); read by the tests.</summary>
        internal double Tightest = double.MinValue; internal string TightestText = "";
        private static readonly FontFamily Num = new("Segoe UI Variable Display, Segoe UI"), Txt = new("Segoe UI Variable Text, Segoe UI");
        private static Brush B(byte r, byte g, byte b, double a = 1) { var x = new SolidColorBrush(Color.FromArgb((byte)(a * 255), r, g, b)); x.Freeze(); return x; }
        internal static readonly Brush White = B(240, 242, 245), Grey = B(168, 176, 187), Blue = B(139, 184, 255), Green = B(82, 201, 126), Orange = B(255, 170, 70), Red = B(255, 110, 100), Back = B(11, 15, 22, .62), Line = B(255, 255, 255, .13);
        public HudPainter(Func<string, string> tr) { _tr = tr; }
        public void Start() { var t = new Thread(Loop) { IsBackground = true, Name = "SMDWin-GameHud" }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        public void Ask(HudState s) { _ask = s; }
        public void Dispose() { _stop = true; _go.Set(); }
        private void Loop()
        {
            while (!_stop) { _go.WaitOne(300); var s = _ask; if (s == null || _stop) continue; try { Latest = Paint(s); } catch (Exception ex) { AppLogger.Debug($"HudPainter: {ex.Message}"); } }
        }

        private static FormattedText T(string t, double size, Brush b, bool bold = false, FontFamily? f = null) { var x = new FormattedText(t, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(f ?? Txt, FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b, 1.0); return x; }

        public HudPicture Paint(HudState s)
        {
            var dv = new DrawingVisual(); double h; using (var d = dv.RenderOpen()) h = Draw(d, s, false); dv = new DrawingVisual(); int W = (int)Math.Ceiling(Width * s.Scale), H = (int)Math.Ceiling(h * s.Scale);
            using (var d = dv.RenderOpen()) { d.PushTransform(new ScaleTransform(s.Scale, s.Scale)); d.DrawRoundedRectangle(Back, new Pen(Line, 1), new Rect(.5, .5, Width - 1, h - 1), 8, 8); Draw(d, s, true); d.Pop(); }
            var p = new HudPicture { W = W, H = H, Card = Pixels(dv, W, H), Version = ++_ver, Scale = s.Scale }; if (Math.Abs(_digitsFor - s.Scale) > .001f || _digits == null) { _digits = Digits(s.Scale, out _dw, out _dh); _digitsFor = s.Scale; } p.Digits = _digits; p.DW = _dw; p.DH = _dh; return p;
        }
        private byte[]? _digits; private int _dw, _dh;
        internal static byte[] Pixels(DrawingVisual v, int w, int h) { var b = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); b.Render(v); var p = new byte[w * h * 4]; b.CopyPixels(p, w * 4, 0); return p; }

        /// <summary>Two columns: the large digits 0…9,0 under each other, and the small ones beside them.</summary>
        private static byte[] Digits(float sc, out int w, out int h)
        {
            w = (int)Math.Ceiling((BigW + SmallW) * sc); h = (int)Math.Ceiling(11 * Big * 1.12 * sc); var dv = new DrawingVisual();
            using (var d = dv.RenderOpen()) { d.PushTransform(new ScaleTransform(sc, sc)); for (int i = 0; i <= 10; i++) { var a = T((i % 10).ToString(), Big, White, true, Num); a.SetFontWeight(FontWeights.SemiBold); d.DrawText(a, new Point((BigW - a.Width) / 2, i * Big * 1.12 + (Big * 1.12 - a.Height) / 2)); var b = T((i % 10).ToString(), Small, Blue, true, Num); d.DrawText(b, new Point(BigW + (SmallW - b.Width) / 2, i * Small * 1.2 + (Small * 1.2 - b.Height) / 2)); } d.Pop(); }
            return Pixels(dv, w, h);
        }

        private static string Clock(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, s)); return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}"; }

        private double Draw(DrawingContext d, HudState s, bool on)
        {
            double y = ClockY, x0 = ClockX, x1 = Width - ClockX; void Text(FormattedText t, double x, double yy) { if (on) d.DrawText(t, new Point(x, yy)); }
            // the hour: only the separators here, the digits are placed by the graphics card
            double cx = x0 + 2 * BigW; foreach (int _ in new[] { 0, 1 }) { var c = T(":", Big * .82, Grey, false, Num); Text(c, cx + (SepW - c.Width) / 2, y - 1); cx += SepW + 2 * BigW; } Text(T(",", Small, Blue, true, Num), cx + 1, y + Big * 1.12 - Small * 1.42); y += Big * 1.12 + 6;
            var run = T(s.Ready ? _tr("Running for") + "  " + Clock(s.Ran) + (s.Left >= 0 ? "  ·  " + _tr("left") + "  " + Clock(s.Left) : "") : _tr("Measuring the graphics card…"), 13.5, White); Fit(run, T("999 fps", 13.5, White, true), 0); Text(run, x0, y); var fp = T(s.Fps > 0 ? s.Fps.ToString("0") + " fps" : "", 13.5, White, true); Text(fp, x1 - fp.Width, y); y += 24;
            if (s.Note.Length > 0) { var nt = T(s.Note, 13, Blue, true); nt.MaxTextWidth = x1 - x0; nt.MaxLineCount = 2; Text(nt, x0, y); y += nt.Height + 5; }
            if (s.Info != 0) return y + 4;
            if (on) d.DrawLine(new Pen(Line, 1), new Point(x0, y + .5), new Point(x1, y + .5)); y += 11;
            if (s.Stage >= 0)
            {
                Text(T(string.Format(_tr("Stage {0} of {1}"), s.StageNumber, s.StageCount), 12.5, Grey), x0, y); var n = T(_tr(GameTest.StageNames[s.Stage]), 13.5, White, true); Text(n, x1 - n.Width, y - 1); y += 22;
                if (on) { double sw = (x1 - x0 - (s.StageCount - 1) * 4) / s.StageCount; for (int i = 0; i < s.StageCount; i++) { double fr = i < s.StageNumber - 1 ? 1 : i > s.StageNumber - 1 ? 0 : s.StageFrac, x = x0 + i * (sw + 4); d.DrawRectangle(Line, null, new Rect(x, y, sw, 3)); if (fr > 0) d.DrawRectangle(Blue, null, new Rect(x, y, sw * fr, 3)); } } y += 15;
            }
            void Fit(FormattedText a, FormattedText b, double extra) { double over = a.Width + extra + 10 + Math.Min(b.Width, 210) - (x1 - x0); if (over > Tightest) { Tightest = over; TightestText = a.Text + " | " + b.Text; } }
            void Head(string a, string b, Brush dot) { if (on) d.DrawEllipse(dot, null, new Point(x0 + 4, y + 9), 3.5, 3.5); Text(T(a, 13, White, true), x0 + 14, y); var r = T(b, 12, Grey); r.MaxTextWidth = 210; r.MaxLineCount = 1; r.Trimming = TextTrimming.CharacterEllipsis; r.TextAlignment = TextAlignment.Right; Text(r, x1 - 210, y + 1); y += 21; }
            void Row(string a, string b, Brush? c = null) { if (b.Length == 0) return; Text(T(a, 12.5, Grey), x0, y); var v = T(b, 12.5, c ?? White, true); Fit(T(a, 12.5, Grey), v, 0); Text(v, x1 - v.Width, y); y += 19.5; }
            var t = BlackBox.LastSensors; bool fresh = t != null && t.IsFresh(TimeSpan.FromSeconds(8)); string V(float? v, string f, string u) => fresh && v is float q && q > 0 ? q.ToString(f) + " " + u : ""; string J(params string[] p) => string.Join("  ·  ", p.Where(z => z.Length > 0)); var bx = BlackBox.Current;
            float? gt = t?.GpuTempIsCpu == true ? null : t?.GpuTemp; Brush HotG = gt >= 85 ? Orange : White, HotC = t?.CpuTemp >= 90 ? Orange : White;
            Head(_tr("Graphics card"), s.Card, BlackBox.VideoMemoryErrors > 0 ? Red : gt >= 85 ? Orange : Green); Row(_tr("Temperature · hottest spot"), J(V(gt, "0", "°C"), V(t?.GpuHotSpot, "0", "°C")), HotG); Row(_tr("Clock · power"), J(V(t?.GpuFreqMHz, "0", "MHz"), V(t?.GpuPowerW, "0", "W")));
            Row(_tr("Video memory checked"), s.VideoTestedMB > 0 ? (s.VideoTestedMB / 1024.0).ToString("0") + " GB  ·  " + BlackBox.VideoMemoryErrors + " " + _tr("errors") : "", BlackBox.VideoMemoryErrors > 0 ? Red : null); Row(_tr("Graphics"), s.Level.Length > 0 ? GameTest.LevelText(s.Level, _tr) + (s.Auto ? " (" + _tr("automatic") + ")" : "") : ""); Row(_tr("Driver"), J(bx?.GpuDriver ?? "", Date(bx?.GpuDriverDate)));
            y += 7; Head(_tr("Processor"), Short(bx?.Cpu ?? ""), BlackBox.CpuErrors > 0 ? Red : t?.CpuTemp >= 90 ? Orange : Green); Row(_tr("Temperature · load"), J(V(t?.CpuTemp, "0", "°C"), V(t?.CpuLoadPct, "0", "%")), HotC); Row(_tr("Clock · power"), J(V(t?.CpuFreqMHz / 1000f, "0.00", "GHz"), V(t?.CpuPowerW, "0", "W"))); if (CpuStressor.LastWorkers > 0) Row(_tr("Calculation errors"), BlackBox.CpuErrors.ToString(), BlackBox.CpuErrors > 0 ? Red : null);
            y += 7; Head(_tr("Memory, disk, power supply"), bx != null && bx.RamGB > 0 ? bx.RamGB.ToString("0.#") + " GB" : "", BlackBox.RamErrors > 0 ? Red : Green); Row(_tr("Memory errors"), BlackBox.RamErrors.ToString(), BlackBox.RamErrors > 0 ? Red : null); Row("12 V · 5 V · 3,3 V", J(V(t?.Rail12V, "0.00", "V"), V(t?.Rail5V, "0.00", "V"), V(t?.Rail3V3, "0.00", "V")));
            y += 7; Head(_tr("Windows"), bx?.Windows ?? "", Green); Row(_tr("On for"), Clock(PowerOnClock.SinceOn.TotalSeconds)); Row(_tr("Services running"), bx?.Services > 0 ? bx.Services.ToString() : ""); Row(_tr("Last update"), J(bx?.LastUpdate ?? "", Date(bx?.LastUpdateDate)));
            y += 7; bool w = BlackBox.LastWrite is DateTime lw && (DateTime.Now - lw).TotalSeconds < 3; Head(_tr("Black box"), w ? _tr("writes to the disk") : BlackBox.Failed.Length > 0 ? _tr("cannot write") : BlackBox.Running ? _tr("starting") : "", w ? Green : Orange);
            Text(T(_tr("Esc stops · F11 window · M marks · H hides"), 11.5, Grey), x0, y + 2); return y + 26;
        }
        private static string Date(string? iso) => DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("dd.MM.yyyy") : "";
        private static string Short(string cpu) => cpu.Replace("(R)", "").Replace("(TM)", "").Replace(" CPU", "").Split('@')[0].Trim();
    }

    /// <summary>The two pictures on the graphics card and where they go on the screen.</summary>
    internal sealed class HudTextures : IDisposable
    {
        private readonly Device _d; private Texture2D? _card, _digits; private ShaderResourceView? _cardS, _digitsS; private HudPicture? _p; private byte[]? _have;
        public HudTextures(Device d) { _d = d; }
        private static void Make(Device d, DeviceContext c, ref Texture2D? t, ref ShaderResourceView? s, int w, int h, byte[] px)
        {
            if (t == null || t.Description.Width != w || t.Description.Height != h) { s?.Dispose(); t?.Dispose(); t = new Texture2D(d, new Texture2DDescription { Width = w, Height = h, MipLevels = 1, ArraySize = 1, Format = Format.B8G8R8A8_UNorm, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource }); s = new ShaderResourceView(d, t); }
            var g = System.Runtime.InteropServices.GCHandle.Alloc(px, System.Runtime.InteropServices.GCHandleType.Pinned); try { c.UpdateSubresource(new SharpDX.DataBox(g.AddrOfPinnedObject(), w * 4, 0), t, 0); } finally { g.Free(); }
        }
        public void Update(DeviceContext c, HudPicture p) { Make(_d, c, ref _card, ref _cardS, p.W, p.H, p.Card); if (p.Digits != null && !ReferenceEquals(_have, p.Digits)) { Make(_d, c, ref _digits, ref _digitsS, p.DW, p.DH, p.Digits); _have = p.Digits; } _p = p; }

        public void Quads(List<HudQuad> q, int screenW, float scale, int info, DateTime now)
        {
            q.Clear(); var p = _p; if (p == null || info == 2 || _cardS == null || _digitsS == null) return; float S = p.Scale; float x0 = (float)Math.Round(screenW - p.W - 24 * S), y0 = (float)Math.Round(24 * S); q.Add(new HudQuad { Picture = _cardS, Place = new SharpDX.Vector4(x0, y0, p.W, p.H), Part = new SharpDX.Vector4(0, 0, 1, 1) });
            foreach (var (big, x, v) in Layout(now))
            {
                double cw = big ? HudPainter.BigW : HudPainter.SmallW, ch = big ? HudPainter.Big * 1.12 : HudPainter.Small * 1.2, top = big ? HudPainter.ClockY : HudPainter.ClockY + HudPainter.Big * 1.12 - HudPainter.Small * 1.42; float u0 = (float)((big ? 0 : HudPainter.BigW) * S / p.DW), u1 = (float)((big ? HudPainter.BigW : HudPainter.BigW + HudPainter.SmallW) * S / p.DW), v0 = (float)(v * ch * S / p.DH), v1 = (float)((v + 1) * ch * S / p.DH);
                q.Add(new HudQuad { Picture = _digitsS, Place = new SharpDX.Vector4((float)(x0 + (HudPainter.ClockX + x) * S), (float)(y0 + top * S), (float)(cw * S), (float)(ch * S)), Part = new SharpDX.Vector4(u0, v0, u1, v1) });
            }
        }

        /// <summary>
        /// Where every digit stands: position and value; between 3.0 and 4.0 the digit rolls. It rolls only in the last 130 ms of a second and the
        /// milliseconds always sit on whole digits, so a frozen screen can be read.
        /// </summary>
        internal static IEnumerable<(bool Big, double X, double Value)> Layout(DateTime t)
        {
            int h = t.Hour, m = t.Minute, s = t.Second, ms = t.Millisecond; double r = Math.Max(0, (ms - 870) / 130.0); r = 1 - Math.Pow(1 - r, 3); bool a = s % 10 == 9, b = a && s >= 50, c = b && m % 10 == 9, d = c && m >= 50, e = d && (h % 10 == 9 || h == 23);
            double R(int v, bool roll, int limit = 9) => !roll ? v : v == limit ? (limit == 9 ? v + r : r < .5 ? v : 0) : v + r;   // 5 → 0 and 23 → 00 are not neighbours on the strip
            double x = 0; yield return (true, x, R(h / 10, e, 2)); x += HudPainter.BigW; yield return (true, x, h == 23 && d ? (r < .5 ? 3 : 0) : R(h % 10, d)); x += HudPainter.BigW + HudPainter.SepW; yield return (true, x, R(m / 10, c, 5)); x += HudPainter.BigW; yield return (true, x, R(m % 10, b)); x += HudPainter.BigW + HudPainter.SepW; yield return (true, x, R(s / 10, a, 5)); x += HudPainter.BigW; yield return (true, x, R(s % 10, true)); x += HudPainter.BigW + HudPainter.CommaW;
            yield return (false, x, ms / 100); x += HudPainter.SmallW; yield return (false, x, ms / 10 % 10); x += HudPainter.SmallW; yield return (false, x, ms % 10);
        }
        public void Dispose() { _cardS?.Dispose(); _card?.Dispose(); _digitsS?.Dispose(); _digits?.Dispose(); }
    }
}
