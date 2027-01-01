using System;
using System.Linq;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>b227: the diagnosis of disks, battery, processor and parts, from the self-tests of 29 and 30 December.</summary>
    public class Build227Tests
    {
        [Theory]
        [InlineData("KINGSTON SKC3000S1024G", 1024209543168UL, "KC3000")]
        [InlineData("Vi3000 Internal PCIe NVMe M.2 SSD 2TB", 0UL, "Vi3000")]
        [InlineData("KINGSTON SA400S37240G", 240057409536UL, "A400")]
        [InlineData("SK hynix BC501 HFM256GDJTNG-8310A", 0UL, "BC501")]
        [InlineData("HGST HTS721010A9E630", 0UL, "Travelstar 7K1000")]
        [InlineData("NVMe WDC PC SN530 SDBPNPZ-512G-1114", 0UL, "PC SN530")]
        [InlineData("ADATA SU650", 240057409536UL, "SU650")]
        public void TheDisksOfTheTestedPcs_AreKnown(string model, ulong size, string series)
            => Assert.Equal(series, HardwareDatabaseService.LookupStorage(model, size)?.Series);

        [Fact]
        public void AnotherSizeOrAnUnknownDisk_IsNotGuessed()
        {
            Assert.Null(HardwareDatabaseService.LookupStorage("KINGSTON SKC3000S1024G", 77_000_000_000UL));
            Assert.Null(HardwareDatabaseService.LookupStorage("SPCC Solid State Disk", 256060514304UL));
        }

        [Theory]
        [InlineData("SDBPNPZ-512G-1114", 512)]
        [InlineData("Lexar SSD NM620 1TB", 1000)]
        [InlineData("SPCC Solid State Disk", 0)]
        public void TheSizeInAName(string model, double gb) => Assert.Equal(gb, HardwareDatabaseService.CapacityIn(model));

        [Fact]
        public void EventsBeforeTheDiskWasPutIn_AreNotItsOwn()
        {
            var first = new DateTime(2026, 12, 20, 10, 0, 0);
            Assert.Equal(first.AddMinutes(-5), StorageChecks.EventsCountFrom(first, new DateTime(2025, 1, 1)));
            Assert.Null(StorageChecks.EventsCountFrom(first, first.AddHours(-2)));   // Windows itself was installed then
            Assert.Equal(first.AddMinutes(-5), StorageChecks.EventsCountFrom(first, null));
        }

        [Fact]
        public void TwoShutdownsTwoMinutesApart_AreTwo()
        {
            var t = new DateTime(2026, 12, 30, 13, 9, 0);
            CrashIncidents.Raw S(int min) => new(t.AddMinutes(min), CrashIncidents.RawKind.UnexpectedShutdown);
            Assert.Equal(2, CrashIncidents.Build(new[] { S(0), S(2) }).Count);
            // a blue screen and the shutdown event after its restart stay one incident
            var one = CrashIncidents.Build(new[] { new CrashIncidents.Raw(t, CrashIncidents.RawKind.Dump, "0x50"), S(1) });
            Assert.Single(one); Assert.True(one[0].BlueScreen);
        }

        [Fact]
        public void ABatteryThatTakesPowerButDoesNotFill_IsSuspect()
        {
            var t = new DateTime(2026, 12, 29, 21, 52, 0, DateTimeKind.Utc);
            bool Run(Func<int, int> pct, double watts, int minutes)
            {
                var p = new ChargeProgress(); bool bad = false;
                for (int i = 0; i <= minutes; i++) bad = p.Add(t.AddMinutes(i), true, watts, pct(i), 50);
                return bad;
            }
            Assert.True(Run(i => i / 20, 31, 20));          // 0 → 1 % in 20 minutes at 31 W
            Assert.False(Run(i => i, 31, 20));              // about 1 % a minute: as it should
            Assert.False(Run(_ => 0, 31, 6));               // too early to tell
            Assert.False(Run(_ => 40, 1.5, 20));            // almost no power
            Assert.False(new ChargeProgress().Add(t, false, 0, 0, 50));
        }

        [Fact]
        public void FourMicrosecondsARead_IsNotFlash()
        {
            Assert.True(DiskBenchmarkService.ReadsFromDriveMemory(235_000));
            Assert.False(DiskBenchmarkService.ReadsFromDriveMemory(22_000));
        }

        [Fact]
        public void AWarningFromTheLogOnly_HasNoFigure()
        {
            Assert.Equal("—", new DriveVerdict { HasData = true, Percent = 100, FromLogOnly = true, Level = DriveVerdict.State.Watch }.PercentText);
            Assert.Equal("80%", new DriveVerdict { HasData = true, Percent = 80, Level = DriveVerdict.State.Watch }.PercentText);
        }

        [Theory]
        [InlineData("Auto", 1128, 704, 0.82)]    // Surface Laptop at 200 %
        [InlineData("Auto", 1280, 672, 0.9)]
        [InlineData("Auto", 1680, 1002, 1)]
        [InlineData("Compact", 1128, 704, 0.9)]  // a choice of the user stays as it is
        [InlineData("Normal", 1128, 704, 1)]
        public void TheScale_FollowsTheScreen(string pref, double w, double h, double scale)
            => Assert.Equal(scale, SMDWin.Views.MainWindow.DensityScale(pref, w, h));
    }
}
