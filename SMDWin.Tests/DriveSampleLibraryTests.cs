using System.IO;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>
    /// S171 — the drive library: the real "smartctl -x -j" of every disk met in the self-tests (serial numbers removed), read
    /// the way SMDWin reads a live disk. A rule changed for one disk is checked here against all the others, so one fix does
    /// not break the disk before it. New self-test → its JSON goes into DriveSamples with what the disk really is.
    /// </summary>
    public class DriveSampleLibraryTests
    {
        private static string SampleDir => Path.Combine(AppContext.BaseDirectory, "DriveSamples");

        private static (DiskHealthEntry Disk, DriveVerdict Verdict, SmartctlReport Report) Load(string name)
        {
            string json = File.ReadAllText(Path.Combine(SampleDir, name + ".json"));
            var r = SmartctlService.ParseSaved(json);
            long cap = 0;
            using (var doc = System.Text.Json.JsonDocument.Parse(r.RawJson))
                if (doc.RootElement.TryGetProperty("user_capacity", out var uc) && uc.TryGetProperty("bytes", out var b)) b.TryGetInt64(out cap);
            var d = new DiskHealthEntry
            {
                Model = r.ModelName,
                Kind = r.IsNvme ? "NVMe SSD" : r.RotationRate > 0 ? "HDD" : "SATA SSD",
                RotationRpm = r.RotationRate > 0 ? r.RotationRate : 0,
                SizeBytes = (ulong)System.Math.Max(0, cap),
                HealthPercent = 100,
            };
            HardwareService.ApplySmartctlAttributes(d, r);
            if (!r.OverallHealthPassed) d.HealthPercent = 30;
            HardwareService.ComputeSmartHealthScores(new List<DiskHealthEntry> { d });
            return (d, DriveVerdict.Of(d), r);
        }

        public static IEnumerable<object[]> All() =>
            Directory.Exists(SampleDir)
                ? Directory.GetFiles(SampleDir, "*.json").Select(f => new object[] { Path.GetFileNameWithoutExtension(f) })
                : Enumerable.Empty<object[]>();

        [Theory]
        [MemberData(nameof(All))]
        public void EverySample_IsRead_AndHasAVerdict(string name)
        {
            var (d, v, r) = Load(name);
            Assert.False(string.IsNullOrEmpty(r.ModelName), $"{name}: no model");
            Assert.True(v.HasData, $"{name}: no verdict");
            // the data written, when shown, is never absurd: at most 20,000 full writes
            var w = d.SmartAttributes.FirstOrDefault(a => a.Id == 0xF1);
            if (w != null && d.SizeBytes > 0)
            {
                double b = SsdLifeDetector.AttributeToBytes(w);
                Assert.True(b <= 0 || b <= d.SizeBytes * 20_000.0, $"{name}: {b / 1e12:0.0} TB written is impossible");
            }
        }

        [Fact]
        public void SamsungPm871b_IsHealthy_AndTheDataWrittenComesFromTheDeviceStatistics()
        {
            // HP 15-da0xxx, 14.12: 15 command timeouts with 57 power losses; End-to-End 100 against a threshold of 97 by design
            var (d, v, r) = Load("samsung-pm871b-128");
            Assert.Equal(DriveVerdict.State.Good, v.Level);
            Assert.True(v.Percent >= 85, $"figure {v.Percent}");
            Assert.NotNull(r.DevStatSectorsWritten);
            double written = SsdLifeDetector.AttributeToBytes(d.SmartAttributes.First(a => a.Id == 0xF1));
            Assert.InRange(written / 1e12, 16.0, 17.5);
            double read = SsdLifeDetector.AttributeToBytes(d.SmartAttributes.First(a => a.Id == 0xF2));
            Assert.InRange(read / 1e12, 40.0, 43.0);
            // S172: 0xF3 "SATA_Downshift_Ct" repeats 0xF1 on this model — shown as a copy of the written counter
            var f3 = d.SmartAttributes.FirstOrDefault(a => a.Id == 0xF3);
            if (f3 != null) Assert.DoesNotContain("Downshift", f3.Name ?? "");
        }

        [Fact]
        public void Bc501_ImplausibleMediaErrorCounter_IsSuspect_NotErrors()
        {
            // audit ST-017 (HP Ryzen, 22.12): media_errors = 14812735491188769947648 (over 64 bits) with SMART PASSED,
            // no critical warning, spare 100 %, 82 % used — the counter is "to be checked", never "Int64.MaxValue errors",
            // and the figure is the endurance left (18 %), not a failing drive
            var (_, v, r) = Load("skhynix-bc501-256-suspect-counter");
            Assert.True(r.NvmeMediaErrorsSuspect);
            Assert.Null(r.NvmeMediaErrors);
            Assert.Equal("14812735491188769947648", r.NvmeMediaErrorsRaw);
            Assert.NotEqual(DriveVerdict.State.Failing, v.Level);
            Assert.True(v.IsLifeLeft);
            Assert.Equal(18, v.Percent);
        }

        [Fact]
        public void Bc501_RealFailure_StaysFailing()
        {
            // the genuine failing BC501 (critical warning 4, 107 % used) is not softened by the suspect-counter rule
            var (_, v, r) = Load("skhynix-bc501-256-failing");
            Assert.False(r.NvmeMediaErrorsSuspect);
            Assert.Equal(DriveVerdict.State.Failing, v.Level);
        }

        [Fact]
        public void KingstonA400_Dell_IsNotThreePercent()
        {
            var (_, v, _) = Load("kingston-a400-240-dell");
            Assert.Equal(DriveVerdict.State.Good, v.Level);
            Assert.True(v.Percent >= 90, $"figure {v.Percent}");
        }

        [Theory]
        [InlineData("wd-sn5000s-512")]
        [InlineData("wd-sn520-256")]
        [InlineData("wd-green-250")]
        [InlineData("kingston-a400-480")]
        [InlineData("kingmax-120")]
        public void HealthyDisks_AreGood(string name)
        {
            var (_, v, _) = Load(name);
            Assert.Equal(DriveVerdict.State.Good, v.Level);
        }

        [Fact]
        public void SanDiskU100_WornPastItsRating_IsNotGood()
        {
            // the device statistics say 117 % of the rated endurance is used
            var (_, v, _) = Load("sandisk-u100-24");
            Assert.NotEqual(DriveVerdict.State.Good, v.Level);
        }
    }
}
