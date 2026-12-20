using System.Globalization;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // The data written / read over the disk's life (SMART 0xF1 / 0xF2): the unit of the raw value differs from disk to disk.
    public class LifetimeDataTests
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        [Fact]
        public void NvmeBehindRaid_UsesNvmeDataUnits()
        {
            // Toshiba KXG50ZNV512G through Intel RST: 30 589 001 units written, 46 028 690 read
            Assert.Equal("15.7 TB", LifetimeData.Format(LifetimeData.Bytes(30_589_001, "", 512, nvmeDataUnits: true), Inv));
            Assert.Equal("23.6 TB", LifetimeData.Format(LifetimeData.Bytes(46_028_690, "", 512, nvmeDataUnits: true), Inv));
        }

        [Fact]
        public void SameRaw_AsPlainSectors_IsOnlyGigabytes()
            => Assert.Equal("15.7 GB", LifetimeData.Format(LifetimeData.Bytes(30_589_001, "", 512, nvmeDataUnits: false), Inv));

        [Fact]
        public void SataDrive_CountsSectors()
        {
            // 100 billion 512-byte sectors = 51.2 TB
            Assert.Equal("51.2 TB", LifetimeData.Format(LifetimeData.Bytes(100_000_000_000, "Total_LBAs_Written", 512, false), Inv));
            Assert.Equal(4096.0 * 1_000_000, LifetimeData.Bytes(1_000_000, "Total_LBAs_Written", 4096, false));
        }

        [Fact]
        public void TinySectorCount_IsGiB_EvenWhenNamedLbas()
        {
            // Kingmax / Phison SSD, 24,451 h: 74,651 "LBAs" would be 38 MB in a whole life — the drive counts GiB
            Assert.Equal(74_651.0 * 1073741824, LifetimeData.Bytes(74_651, "Total_LBAs_Written", 512, false));
        }

        [Fact]
        public void ImpossibleValue_FallsBackToSectors_ThenUnknown()
        {
            ulong cap256 = 256_000_000_000;
            // SK hynix SC311 (256 GB): smartctl names 241 "Total_Writes_GB", raw 28,828,799,983 — as GB that is 28.8 million TB;
            // as 512-byte sectors it is 14.8 TB, the real value
            Assert.Equal("14.8 TB", LifetimeData.Format(LifetimeData.Bytes(28_828_799_983, "Total_Writes_GB", 512, false, cap256), Inv));
            // nothing plausible at all: unknown, not a made-up figure
            Assert.True(LifetimeData.Bytes(long.MaxValue / 2, "Total_Writes_GB", 512, false, cap256) <= 0);
            // without a capacity the old behaviour stays (plausible values are untouched)
            Assert.Equal(750e9, LifetimeData.Bytes(750, "Total_Writes_GB", 512, false));
        }

        [Theory]
        [InlineData("Host_Writes_32MiB", 1000L, 32.0 * 1048576 * 1000)]
        [InlineData("Lifetime_Writes_GiB", 500L, 500.0 * 1073741824)]
        [InlineData("Host_Writes_MiB", 2000L, 2000.0 * 1048576)]
        [InlineData("Total_Writes_GB", 750L, 750e9)]
        public void UnitInTheSmartctlName_Wins(string name, long raw, double expectedBytes)
        {
            Assert.Equal(expectedBytes, LifetimeData.Bytes(raw, name, 512, false));
            // the unit in the name takes priority on an NVMe too
            Assert.Equal(expectedBytes, LifetimeData.Bytes(raw, name, 512, true));
        }

        [Fact]
        public void SmallRaw_WithoutUnit_IsReadAsGiB()
        {
            // Kingston A400: 1 234 "sectors" would be 0.6 MB — in reality they are GiB
            Assert.Equal(1234.0 * 1073741824, LifetimeData.Bytes(1234, "", 512, false));
            // a large value below 1 GB stays in sectors (an almost new disk), it does not become an absurd number
            Assert.Equal(1_500_000 * 512.0, LifetimeData.Bytes(1_500_000, "", 512, false));
        }

        [Fact]
        public void UnknownValue_ShowsADash()
        {
            Assert.True(LifetimeData.Bytes(0, "", 512, true) <= 0);
            Assert.Equal("—", LifetimeData.Format(LifetimeData.Bytes(0, "", 512, false), Inv));
            Assert.Equal("—", LifetimeData.Format(double.NaN, Inv));
        }

        [Theory]
        [InlineData(1.5e12, "1.5 TB")]
        [InlineData(850e9, "850 GB")]
        [InlineData(15.66e9, "15.7 GB")]
        [InlineData(2e9, "2 GB")]
        [InlineData(12e6, "12 MB")]
        public void Format_PicksTheUnit(double bytes, string expected)
            => Assert.Equal(expected, LifetimeData.Format(bytes, Inv));

        [Fact]
        public void GiBCounter_DoesNotDropAtTheSectorThreshold()
        {
            // storage audit P1.08: 195,312 and 195,313 on a 512 GB SSD used for 6,000 h are both GiB (≈ 209.7 TB), never 100 MB
            SmartAttributeEntry A(long raw) => new() { Id = 0xF1, RawValue = raw, SmartctlName = "Total_LBAs_Written", SectorBytes = 512,
                                                         DiskCapacityBytes = 512_000_000_000, DiskPowerOnHours = 6000 };
            double a = SsdLifeDetector.AttributeToBytes(A(195_312)), b = SsdLifeDetector.AttributeToBytes(A(195_313));
            Assert.True(a > 2e14 && b > a);
        }
    }
}
