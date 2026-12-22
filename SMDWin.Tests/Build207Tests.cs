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
            Assert.Equal((V.How.Freeze, V.Suspect.GraphicsCard, V.Part.Gpu, V.Sure.Medium), (r.How, r.Suspect, r.First, r.Sure));
        }

        [Fact]
        public void ThreeTimesInTheSameStage_IsFirmer()
        {
            var s = Box(x => x.GpuAge = 3100); s.Info.Started = T0.AddDays(1);
            var r = V.Judge(s, Win(400), new[] { Box(path: "b"), Box(path: "c") });
            Assert.Equal((V.Sure.High, 3, 3), (r.Sure, r.SameStage, r.Freezes));
        }

        [Fact]
        public void NothingBefore_IsNotBlamedOnAPart()
            => Assert.Equal((V.How.Freeze, V.Suspect.Unclear), (V.Judge(Box(), Win(400)).How, V.Judge(Box(), Win(400)).Suspect));

        [Fact]
        public void BackWithinSeconds_RestartedByItself()
        {
            var r = V.Judge(Box(), Win(25));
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
