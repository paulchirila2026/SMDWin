using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using SMDWin.Services;
using SMDWin.Services.Scene;
using SMDWin.Views;
using Xunit;
using V = SMDWin.Services.BlackBoxVerdict;

namespace SMDWin.Tests
{
    /// <summary>Build 209: the result of the game test must be one that can be trusted.</summary>
    public class Build209Tests
    {
        private static readonly DateTime T0 = new(2026, 12, 23, 11, 0, 0);
        private static BlackBox.Session Box(Action<int, BlackBox.Sample> each)
        {
            var s = new BlackBox.Session { Path = "a", Info = new BlackBox.Header { Started = T0 } };
            for (int i = 0; i < 60; i++) { var x = new BlackBox.Sample { Seq = i, Time = T0.AddMilliseconds(200 * i), Stage = "Disk", GpuAge = 20, ImageAge = 20 }; each(i, x); s.Samples.Add(x); }
            return s;
        }
        private static readonly V.Windows Later = new(T0.AddMinutes(9), true, null, 0, false);

        [Fact]
        public void AnErrorOfAnEarlierStage_IsNotLost()
        {
            var r = V.Judge(Box((i, x) => x.ErrRam = i is > 10 and < 20 ? 1 : 0), Later);   // the counter went back to zero with the next stage (recordings before build 209)
            Assert.Equal((V.Suspect.Memory, V.Sure.High), (r.Suspect, r.Sure));
        }

        [Fact]
        public void AShortSilence_IsAWeakSign()
        {
            Assert.Equal(V.Sure.Low, V.Judge(Box((i, x) => { if (i == 59) x.GpuAge = 1800; }), Later).Sure);
            var r = V.Judge(Box((i, x) => { x.Step = "checking the video memory"; if (i == 59) x.GpuAge = 4000; }), Later);
            Assert.Equal((V.Sure.Medium, "checking the video memory"), (r.Sure, r.Step));
        }

        [Fact]
        public void Record_KeepsTheNewFields_AndOldRecordsAreStillRead()
        {
            var s = new BlackBox.Sample { Seq = 7, Time = T0, Stage = "Memory", Step = "drawing the scene", Flight = 412.5, Mark = 2, ErrDisk = 3, ErrRam = 1 };
            string line = Encoding.UTF8.GetString(BlackBox.Format(s)); var r = BlackBox.Parse(line)!;
            Assert.Equal(("drawing the scene", 412.5, 2, 3, 1), (r.Step, r.Flight, r.Mark, r.ErrDisk, r.ErrRam));
            var p = line.TrimEnd().Split('|').ToList(); p.RemoveRange(33, 4); var old = BlackBox.Parse(string.Join("|", p))!;
            Assert.Equal((7L, "Memory", 1, ""), (old.Seq, old.Stage, old.ErrRam, old.Step));
        }

        [Fact]
        public void MemoryPattern_EveryValueIsChecked()
        {
            var b = new int[4099]; foreach (int seed in new[] { 0x5A5A5A5A, ~0x5A5A5A5A, 0x33CC33CC }) foreach (int first in new[] { 0, 1 << 20 })
            {
                PsuStressService.FillPattern(b, first, seed); Assert.Equal(0, PsuStressService.CountWrong(b, first, seed));
                foreach (int at in new[] { 0, 1, 63, 2050, 4098 }) { b[at] ^= 1 << (at % 31); Assert.Equal(1, PsuStressService.CountWrong(b, first, seed)); b[at] ^= 1 << (at % 31); }
            }
        }

        [Fact]
        public void TwoRecordingsInARow_DoNotMix()
        {
            if (BlackBox.Running) return; var files = new string[2];
            for (int k = 0; k < 2; k++)
            {
                BlackBox.Stage = "Memory"; BlackBox.Start("Game test"); if (k == 0) BlackBox.RamError(5); else Assert.Equal(0, BlackBox.RamErrors);
                for (int i = 0; i < 100 && BlackBox.LastWrite == null; i++) Thread.Sleep(50); Thread.Sleep(700); files[k] = BlackBox.CurrentFile; BlackBox.Stop("finished " + k);
            }
            Thread.Sleep(300); Assert.NotEqual(files[0], files[1]);
            for (int k = 0; k < 2; k++) { var s = BlackBox.Load(files[k])!; Assert.Equal("finished " + k, s.End); Assert.True(s.Samples.Count >= 1); Assert.Equal(k == 0 ? 5 : 0, s.Errors(x => x.ErrRam)); }
            foreach (var f in files) try { File.Delete(f); } catch (IOException) { }
        }

        [Fact]
        public void Sunset_ComesBeforeTheEndOfTheTest()
        {
            foreach (int min in new[] { 15, 20, 60 }) { Assert.Equal(12, KotorScene.DayAt(0, min), 3); Assert.InRange(KotorScene.DayAt(min * 60 * .93, min), 19.4, 19.5); Assert.InRange(KotorScene.DayAt(min * 60, min), 19.4, 19.5); }
        }

        [Fact]
        public void AnIncompleteTest_IsNotCalledClean()
        {
            string all = GameTestWindow.Summary(new GameTestResult { Reason = "finished", Ran = TimeSpan.FromMinutes(20), Level = "High", Card = "X", NotDone = { "Memory" }, NoRecording = true, Detail = GameTest.DriverError(unchecked((int)0x887A0006)) });
            Assert.Contains("DEVICE_HUNG (0x887A0006)", all); Assert.True(all.Split('\n').Length >= 7);
        }
    }
}
