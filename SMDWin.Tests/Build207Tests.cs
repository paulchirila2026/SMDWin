using System;
using System.Linq;
using SMDWin.Services;
using Xunit;
using V = SMDWin.Services.BlackBoxVerdict;

namespace SMDWin.Tests
{
    public class Build207Tests
    {
        private static readonly DateTime T0 = new(2026, 12, 23, 11, 0, 0);

        private static BlackBox.Session Box(Action<BlackBox.Sample>? last = null, int n = 60, string path = "a")
        {
            var s = new BlackBox.Session { Path = path, Info = new BlackBox.Header { Started = T0 } };
            for (int i = 0; i < n; i++) s.Samples.Add(new BlackBox.Sample { Seq = i, Time = T0.AddMilliseconds(200 * i), Stage = "Storm", GpuAge = 20, ImageAge = 20, CpuAge = 90, CpuTemp = 80, GpuTemp = 70 });
            last?.Invoke(s.Samples[^1]);
            return s;
        }
        private static V.Windows Win(double nextAfterSeconds, bool un = true, string? code = null, int whea = 0) => new(T0.AddSeconds(12 + nextAfterSeconds), un, code, whea, false);

        [Fact]
        public void Record_IsOneSector_AndReadsBackTheSame()
        {
            var s = new BlackBox.Sample { Seq = 41235, Time = T0.AddMilliseconds(318), Stage = "Furtună | test", GpuAge = 3100, CpuAge = 200, CpuTemp = 81.5f, V12 = 11.97f, VramMB = 5100, ErrVram = 4 };
            byte[] b = BlackBox.Format(s);
            Assert.Equal(BlackBox.RecordSize, b.Length);
            var r = BlackBox.Parse(System.Text.Encoding.UTF8.GetString(b))!;
            Assert.Equal((s.Seq, s.Time, 3100, 200, -1, 4), (r.Seq, r.Time, r.GpuAge, r.CpuAge, r.RamAge, r.ErrVram));
            Assert.Equal("Furtună / test", r.Stage);
            Assert.Equal(81.5f, r.CpuTemp); Assert.Equal(11.97f, r.V12); Assert.Null(r.GpuHot);
            // half written: the number at the end is missing, so it is not used
            Assert.Null(BlackBox.Parse(System.Text.Encoding.UTF8.GetString(b, 0, 60)));
        }

        [Fact]
        public void GraphicsCardSilentFirst_IsTheSuspect()
        {
            var r = V.Judge(Box(x => { x.GpuAge = 3100; x.ImageAge = 2900; }), Win(400));
            Assert.Equal((V.How.Stopped, V.Suspect.GraphicsCard, V.Part.Gpu, V.Sure.Medium), (r.How, r.Suspect, r.First, r.Sure));
        }

        [Fact]
        public void ThreeTimesInTheSameStage_ShowsItRepeats_NotWhichPart()
        {
            var s = Box(x => x.GpuAge = 3100); s.Info.Started = T0.AddDays(1);
            var r = V.Judge(s, Win(400), new[] { Box(path: "b"), Box(path: "c") });
            Assert.Equal((V.Sure.Medium, 3, 3), (r.Sure, r.SameStage, r.Freezes));
        }

        [Fact]
        public void NothingBefore_IsNotBlamedOnAPart()
            => Assert.Equal((V.How.Stopped, V.Suspect.Unclear), (V.Judge(Box(), Win(400)).How, V.Judge(Box(), Win(400)).Suspect));

        [Fact]
        public void BackWithinSeconds_ProvesNothing_UntilThePersonSaysSo()
        {
            foreach (double after in new[] { 20.0, 90 }) Assert.Equal((V.How.Stopped, V.Suspect.Unclear), (V.Judge(Box(), Win(after)).How, V.Judge(Box(), Win(after)).Suspect));
            var r = V.Judge(Box(), Win(25), null, V.Seen.Restarted);
            Assert.Equal((V.How.Restart, V.Suspect.Unclear), (r.How, r.Suspect));   // 23.12: a restart alone names no part
            r = V.Judge(Box(x => x.Stage = "Power jumps"), Win(25), null, V.Seen.Restarted);
            Assert.Equal((V.How.Restart, V.Suspect.PowerSupply, V.Sure.Low), (r.How, r.Suspect, r.Sure));
        }

        [Fact]
        public void WindowsNeverStopped_OnlyTheProgramClosed()
            => Assert.Equal(V.How.ProgramClosed, V.Judge(Box(), new V.Windows(T0.AddHours(-5), false, null, 0, false)).How);

        [Fact]
        public void MemoryErrors_WinOverSilence()
            => Assert.Equal((V.Suspect.VideoMemory, V.Sure.High), (V.Judge(Box(x => { x.ErrVram = 4; x.GpuAge = 3000; }), Win(400)).Suspect, V.Judge(Box(x => x.ErrVram = 4), Win(400)).Sure));

        [Fact]
        public void Heat_IsNamedBeforeTheParts()
            => Assert.Equal(V.Suspect.Heat, V.Judge(Box(x => { x.CpuTemp = 101; x.CpuAge = 2000; }), Win(400)).Suspect);
    }
}

namespace SMDWin.Tests
{
    using System.Collections.Generic;
    using System.IO;
    using System.Windows.Media.Imaging;
    using SharpDX.Direct3D;
    using SharpDX.Direct3D11;
    using SharpDX.DXGI;
    using SMDWin.Services.Scene;

    /// <summary>The scene of the game test drawn by Windows' own software renderer, with the card of data over it.</summary>
    public class GameSceneTests
    {
        [Fact]
        public void Scene_IsDrawn_WithTheClockAndTheCard()
        {
            const int w = 1600, h = 900; Exception? err = null; double bright = 0; string? dir = Environment.GetEnvironmentVariable("SMDWIN_VISUAL_DIR");
            var th = new System.Threading.Thread(() =>
            {
                try
                {
                    using var dev = new SharpDX.Direct3D11.Device(DriverType.Warp, DeviceCreationFlags.BgraSupport, FeatureLevel.Level_11_0); var level = SceneLevel.All[1]; KotorWorld world; using (var s = GameTest.Resource("SMDWinScene/kotor.pak")) world = KotorScene.Load(s, level);
                    using var scene = new KotorScene(dev, world, level, GameTest.ShaderText(), GameTest.Decode); scene.Resize(w, h);
                    var d = new Texture2DDescription { Width = w, Height = h, MipLevels = 1, ArraySize = 1, Format = Format.R8G8B8A8_UNorm, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget }; using var rt = new Texture2D(dev, d); using var rv = new RenderTargetView(dev, rt); d.BindFlags = 0; d.Usage = ResourceUsage.Staging; d.CpuAccessFlags = CpuAccessFlags.Read; using var st = new Texture2D(dev, d);
                    BlackBox.LastSensors = new TempSnapshot { CapturedUtc = DateTime.UtcNow, CpuTemp = 82, GpuTemp = 71, GpuHotSpot = 84, GpuFreqMHz = 1935, GpuPowerW = 118, CpuFreqMHz = 3980, CpuPowerW = 64, CpuLoadPct = 97, Rail12V = 12.04f, Rail5V = 5.02f, Rail3V3 = 3.31f };
                    var painter = new HudPainter(x => LiteralTexts.Translate(x)); using var ht = new HudTextures(dev); float S = .9f; ht.Update(dev.ImmediateContext, painter.Paint(new HudState { Scale = S, Ran = 496, Left = 704, Fps = 72, Stage = 2, StageNumber = 3, StageCount = 6, StageFrac = .4, Level = "High", Auto = true, Card = "NVIDIA GeForce GTX 1660 SUPER", VideoTestedMB = 92000, Ready = true }));
                    var q = new List<HudQuad>(); ht.Quads(q, w, S, 0, new DateTime(2026, 12, 23, 11, 23, 24, 318));
                    foreach (var (name, t, hour) in new[] { ("scena-dimineata.png", 0.0, 10.0), ("scena-perast.png", 330.0, 15.0), ("scena-apus.png", 60.0, 19.2) })
                    {
                        scene.Render(rv, t, hour, q); dev.ImmediateContext.CopyResource(rt, st); var m = dev.ImmediateContext.MapSubresource(st, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None); var px = new byte[w * h * 4]; for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(m.DataPointer + y * m.RowPitch, px, y * w * 4, w * 4); dev.ImmediateContext.UnmapSubresource(st, 0); for (int i = 0; i < px.Length; i += 4) { (px[i], px[i + 2]) = (px[i + 2], px[i]); bright += px[i + 1]; }
                        if (string.IsNullOrEmpty(dir)) continue; Directory.CreateDirectory(dir); var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgr32, null, px, w * 4))); using var f = File.Create(Path.Combine(dir, name)); enc.Save(f);
                    }
                    bright /= w * h * 3.0;
                    // the check of the video memory: right values pass
                    using var vm = new VideoMemory(dev, 700, 90, 0); for (int i = 0; i < 40 && vm.TestedMB < 128; i++) { vm.Step(dev.ImmediateContext, 1); dev.ImmediateContext.Flush(); System.Threading.Thread.Sleep(50); } Assert.True(vm.TestedMB >= 128); Assert.Equal(0, vm.Errors);
                }
                catch (Exception ex) { err = ex; }
            }); th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); th.Join(); if (err != null) throw new Exception(err.ToString()); Assert.InRange(bright, 50, 200);
        }

        [Theory]
        [InlineData("ro")] [InlineData("en")] [InlineData("de")] [InlineData("fr")]
        public void Card_TextsFitItsWidth(string lang)
        {
            double over = 0; string text = ""; Exception? err = null;
            var th = new System.Threading.Thread(() =>
            {
                try
                {
                    System.Globalization.CultureInfo.CurrentCulture = NumberCulture.For(lang, System.Globalization.CultureInfo.InvariantCulture);
                    BlackBox.LastSensors = new TempSnapshot { CapturedUtc = DateTime.UtcNow, CpuTemp = 102, GpuTemp = 101, GpuHotSpot = 104, GpuFreqMHz = 2935, GpuPowerW = 318, CpuFreqMHz = 5980, CpuPowerW = 264, CpuLoadPct = 100, Rail12V = 12.04f, Rail5V = 5.02f, Rail3V3 = 3.31f };
                    var words = new Dictionary<string, string>(); string? root = TranslationCoverageTests.FindRoot(); if (root == null) return;
                    using (var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Languages", lang + ".json")), new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true })) foreach (var e in doc.RootElement.GetProperty(LiteralTexts.Section).EnumerateObject()) words[e.Name] = e.Value.GetString() ?? "";
                    var p = new HudPainter(x => LiteralTexts.Translate(x, lang, k => words.TryGetValue(k, out var v) ? v : null)); p.Paint(new HudState { Scale = 1, Ran = 35996, Left = 35704, Fps = 720, Stage = 5, StageNumber = 6, StageCount = 6, StageFrac = .4, Level = "Medium", Auto = true, Card = "NVIDIA GeForce RTX 4090 Laptop GPU", VideoTestedMB = 92000000, Ready = true }); over = p.Tightest; text = p.TightestText;
                }
                catch (Exception ex) { err = ex; }
            }); th.SetApartmentState(System.Threading.ApartmentState.STA); th.Start(); th.Join(); Assert.Null(err); Assert.True(over <= 0, $"{lang}: {over:0} px over: {text}");
        }

        [Fact]
        public void Boats_StayOnTheWater_AndTheDayStartsAtNoon()
        {
            KotorWorld world; using (var s = GameTest.Resource("SMDWinScene/kotor.pak")) world = KotorScene.Load(s, SceneLevel.All[0]);
            for (int i = 0; i < 4; i++) for (int t = 0; t < 1200; t += 5)
            {
                var b = KotorWorld.BoatAt(i, t); Assert.True(world.HeightAt(b.X, b.Y) < -3, $"boat {i} on land at {t} s"); Assert.InRange(b.Z * b.Z + b.W * b.W, .99f, 1.01f);
                foreach (var isl in new[] { KotorWorld.Gospa, KotorWorld.Djordje }) Assert.True(Math.Sqrt((b.X - isl.X) * (b.X - isl.X) + (b.Y - isl.Y) * (b.Y - isl.Y)) > 90, $"boat {i} on an island at {t} s");
            }
            Assert.Equal(12, KotorScene.SlowDay(0), 3); Assert.InRange(KotorScene.SlowDay(2700), 19.3, 19.6); for (int t = 0; t < 5400; t++) Assert.True(Math.Abs(KotorScene.SlowDay(t + 1) - KotorScene.SlowDay(t)) < .005);
        }

        [Fact]
        public void Clock_IsReadable_AlmostAlways()
        {
            // whole digits for the first 870 ms of every second; the milliseconds never stand between two digits
            foreach (int ms in new[] { 0, 318, 869 }) foreach (var (_, _, v) in HudTextures.Layout(new DateTime(2026, 12, 23, 11, 23, 24, ms))) Assert.Equal(Math.Round(v), v);
            foreach (var t in new[] { new DateTime(2026, 1, 1, 23, 59, 59, 999), new DateTime(2026, 1, 1, 9, 59, 59, 950) }) foreach (var (_, _, v) in HudTextures.Layout(t)) Assert.InRange(v, 0, 10);
        }
    }
}
