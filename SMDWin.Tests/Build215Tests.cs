using System;
using System.Linq;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Build 215: what the ASUS X541UAK of 23.12 (4 GB, hard disk, run from a stick) showed.</summary>
    public class Build215Tests
    {
        [Fact]
        public void HardDiskAnsweringFromACache_GetsTheTimeOfTheWholeDisk()
        {
            var r = new BenchmarkResult { ReadIOPS = 8928, WriteIOPS = 7966, LatencyP50Us = 91, LatencyP95Us = 183 };
            DiskBenchmarkService.ApplyRealAccessTime(r, new DriveTests.AccessResult(true, 17.2, 16.8, 26, 0, 145, ""));
            Assert.Equal((58L, 0L, 16800.0), (r.ReadIOPS, r.WriteIOPS, r.LatencyP50Us));
            Assert.False(string.IsNullOrEmpty(r.CacheWarning)); Assert.False(r.IsSsd);
        }

        [Fact]
        public void WithoutThatMeasurement_ThereIsNoResult()
        {
            var r = new BenchmarkResult { ReadIOPS = 8928, WriteIOPS = 7966, LatencyP50Us = 91 };
            DiskBenchmarkService.ApplyRealAccessTime(r, null);
            Assert.Equal((0L, 0L, 0.0), (r.ReadIOPS, r.WriteIOPS, r.LatencyP50Us));
        }

        [Fact]
        public void DeviceStatistics_ReallocatedSectorsAreRead()
        {
            var rep = new SmartctlReport();
            SmartctlService.ParseDeviceStatistics("""{"ata_device_statistics":{"pages":[{"number":3,"table":[{"name":"Number of Reallocated Logical Sectors","value":8,"flags":{"valid":true}},{"name":"Read Recovery Attempts","value":2,"flags":{"valid":true}},{"name":"Number of Mechanical Start Failures","value":0,"flags":{"valid":true}}]}]}}""", rep);
            Assert.Equal((8L, 2L, 0L), (rep.DevStatReallocated!.Value, rep.DevStatReadRecovery!.Value, rep.DevStatStartFailures!.Value));
        }

        [Fact]
        public void ADisagreementIsMentioned_ButTheDiskStaysHealthy()
        {
            var d = new DiskHealthEntry { Model = "TOSHIBA MQ01ABF050", HealthPercent = 100, StatReallocatedSectors = 8 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0x05, Name = "Reallocated Sectors Count", CurrentValue = 100, WorstValue = 100, ThresholdValue = 50, RawValue = 0 });
            var v = DriveVerdict.Of(d);
            Assert.Equal(DriveVerdict.State.Good, v.Level); Assert.Contains(v.Notes, n => n.Contains('8'));
            d.StatReallocatedSectors = 0; Assert.Empty(DriveVerdict.Of(d).Notes);
        }

        private const string Event17 = """
            <Event xmlns='http://schemas.microsoft.com/win/2004/08/events/event'><System><EventID>17</EventID></System><EventData>
            <Data Name='ErrorSource'>4</Data><Data Name='Bus'>0x0</Data><Data Name='Device'>0x1c</Data><Data Name='Function'>0x5</Data>
            <Data Name='VendorID'>0x8086</Data><Data Name='DeviceID'>0x9d15</Data></EventData></Event>
            """;

        [Fact]
        public void HardwareErrorEvents_AreGroupedByDevice()
        {
            var now = new DateTime(2026, 12, 23, 18, 0, 0);
            var e = WheaDetails.Parse(17, now.AddHours(-2), Event17)!;
            Assert.Equal(("PCI Express", 0, 28, 5, "VEN_8086&DEV_9D15"), (e.Part, e.Bus, e.Device, e.Function, e.Hardware));
            var g = WheaDetails.GroupUp(new[] { e, e with { Time = now.AddDays(-3) }, new WheaDetails.Entry(19, now, "Processor", -1, -1, -1, "") }, now);
            Assert.Equal((2, 2, 1, "0:28:5"), (g.Count, g[0].Count, g[0].LastDay, g[0].Address));
            Assert.Null(WheaDetails.Parse(17, now, "not xml"));
        }

        [Fact]
        public void BenchmarkFiles_OfAnotherPc_AreRecognised()
        {
            const string old = "SMD Win benchmark — x\r\nLENOVO IdeaPad 1 · AMD Ryzen 3 7320U · 8 threads\r\nGeneral mark: 3";
            Assert.False(BenchmarkRecord.IsFrom(old, "A|1", "ASUSTeK COMPUTER INC. X541UAK", "Intel(R) Core(TM) i3-6006U CPU @ 2.00GHz"));
            Assert.True(BenchmarkRecord.IsFrom(old, "A|1", "LENOVO IdeaPad 1", "AMD Ryzen 3 7320U"));
            string mine = new BenchmarkRecord { Pc = "LENOVO IdeaPad 1 · AMD Ryzen 3 7320U", Machine = "A|1" }.ToText();
            Assert.True(BenchmarkRecord.IsFrom(mine, "A|1", "", "")); Assert.False(BenchmarkRecord.IsFrom(mine, "B|2", "LENOVO IdeaPad 1", "AMD Ryzen 3 7320U"));
            Assert.DoesNotContain("A|1", mine);
        }

        [Fact]
        public void LightMode_FollowsTheComputer_NotTheStick()
        {
            var s = new AppSettings { UseMica = true, EnableAnimations = true, UpdateSpeed = "Normal" };
            Assert.False(LightMode.Apply(s, "strong", weak: false, onStick: true));
            Assert.True(LightMode.Apply(s, "asus", weak: true, onStick: true));
            Assert.Equal((false, false, "Saver"), (s.UseMica, s.EnableAnimations, s.UpdateSpeed));
            s.EnableAnimations = true;   // changed in Settings on that PC: stays
            Assert.False(LightMode.Apply(s, "asus", weak: true, onStick: true)); Assert.True(s.EnableAnimations);
            Assert.False(LightMode.Apply(s, "strong", weak: false, onStick: true));
            Assert.Equal((true, true, "Normal"), (s.UseMica, s.EnableAnimations, s.UpdateSpeed));
        }

        [Fact]
        public void LightMode_OldSettings_OnAnInstalledCopy_AreNotTouched()
        {
            var s = new AppSettings { WeakPcDefaultsApplied = true, UseMica = true, EnableAnimations = true };
            Assert.False(LightMode.Apply(s, "home", weak: true, onStick: false)); Assert.True(s.UseMica);
        }
    }
}
