using System;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Build 216: what the Acer Nitro of 24.12 showed (no drivers, battery at 0 V, SSD behind a RAID driver) — the program says when it does not know.</summary>
    public class Build216Tests
    {
        private static readonly DateTime T0 = new(2026, 12, 24, 13, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void ALowClockAtHighPower_IsNotABoardLimit()
        {
            var d = new ThrottleDetector(2400f);
            d.BoardLimitHasEvidence(false, 100f, 44f, T0);
            for (int s = 1; s <= 20; s++) Assert.False(d.BoardLimitHasEvidence(true, 75f, 26f, T0.AddSeconds(s)));
        }

        [Fact]
        public void ALowClockAtLowPower_IsNamedAfterFiveSeconds()
        {
            var d = new ThrottleDetector(2400f);
            d.BoardLimitHasEvidence(false, 100f, 44f, T0);
            Assert.False(d.BoardLimitHasEvidence(true, 90f, 8f, T0.AddSeconds(1)));
            Assert.False(d.BoardLimitHasEvidence(true, 90f, 8f, T0.AddSeconds(4)));
            Assert.True(d.BoardLimitHasEvidence(true, 90f, 8f, T0.AddSeconds(6)));
        }

        [Fact]
        public void WithoutPowerReading_ShortDipsDoNotCount_LongOnesDo()
        {
            var d = new ThrottleDetector(2400f);
            for (int s = 0; s < 40; s += 4)   // two seconds low, two seconds normal
            {
                Assert.False(d.BoardLimitHasEvidence(true, 75f, float.NaN, T0.AddSeconds(s)));
                Assert.False(d.BoardLimitHasEvidence(true, 75f, float.NaN, T0.AddSeconds(s + 1)));
                Assert.True(d.BoardLimitHasEvidence(false, 75f, float.NaN, T0.AddSeconds(s + 2)));
            }
            d.BoardLimitHasEvidence(true, 75f, float.NaN, T0.AddSeconds(100));
            Assert.True(d.BoardLimitHasEvidence(true, 75f, float.NaN, T0.AddSeconds(106)));
        }

        [Theory]
        [InlineData(1000f, 2600f, true, true)]
        [InlineData(1000f, 2600f, false, false)]   // a Windows counter that stands still proves nothing
        [InlineData(1000f, 1050f, true, false)]    // both low: a real limit
        [InlineData(float.NaN, 2600f, true, false)]
        public void TheAverageOfWindows_WinsOverAPauseSeenByTheSensor(float sensor, float windows, bool moves, bool expected)
            => Assert.Equal(expected, ThrottleDetector.SensorCaughtAPause(sensor, windows, moves));

        private static BatteryInfo Bat(int pct, bool charging = false, bool ac = true) => new() { Present = true, ChargePercent = pct, IsAC = ac, IsCharging = charging, DesignCapacityMWh = 57500, FullCapacityMWh = 57500, WearPct = 0 };

        [Fact]
        public void ABatteryStuckAtZero_HasNoHealthFigure()
        {
            Assert.Equal("nocharge", Bat(0).ReadIssue); Assert.Null(Bat(0).HealthPercent);
            Assert.Equal(100, Bat(0, charging: true).HealthPercent); Assert.Equal(100, Bat(0, ac: false).HealthPercent); Assert.Equal(100, Bat(60).HealthPercent);
        }

        private static DiskHealthEntry Ssd(string smartctlName)
        {
            var d = new DiskHealthEntry { Model = "NVMe KBG40ZNV1T02 KIO", Kind = "NVMe SSD", HealthPercent = 100 };
            d.SmartAttributes.Add(new SmartAttributeEntry { Id = 0x09, Name = "Power-On Hours", SmartctlName = smartctlName, CurrentValue = 100, WorstValue = 100, RawValue = 361 });
            return d;
        }

        [Fact]
        public void AnSsdReadOnlyThroughWindows_GetsNoPercentage()
        {
            var v = DriveVerdict.Of(Ssd(""));
            Assert.True(v.Partial); Assert.Equal(DriveVerdict.State.Good, v.Level); Assert.Equal("—", v.PercentText);
            Assert.False(DriveVerdict.Of(Ssd("Power_On_Hours")).Partial);
            var hdd = Ssd(""); hdd.Kind = "HDD"; hdd.RotationRpm = 5400; Assert.False(DriveVerdict.Of(hdd).Partial);
            var bad = Ssd(""); bad.SmartAttributes.Add(new SmartAttributeEntry { Id = 0x05, Name = "Reallocated Sectors Count", CurrentValue = 100, RawValue = 3 });
            Assert.False(DriveVerdict.Of(bad).Partial);
        }

        [Fact]
        public void LightMode_EndsWhenTheVideoDriverIsInstalled()
        {
            var s = new AppSettings { UseMica = true, EnableAnimations = true, UpdateSpeed = "Normal", LightModeMachine = "acer", WeakPcDefaultsApplied = true };
            Assert.True(LightMode.Apply(s, "acer|no video driver", weak: true, onStick: true)); Assert.False(s.UseMica);
            Assert.False(LightMode.Apply(s, "acer", weak: false, onStick: false));
            Assert.Equal((true, true, "Normal"), (s.UseMica, s.EnableAnimations, s.UpdateSpeed));
        }

        [Fact]
        public void TheNewParts_AreInTheDatabase()
        {
            Assert.NotNull(HardwareDatabaseService.LookupStorage("NVMe KBG40ZNV1T02 KIO")); Assert.NotNull(HardwareDatabaseService.LookupRam("ACR26D4S9S1KA-4"));
        }
    }
}
