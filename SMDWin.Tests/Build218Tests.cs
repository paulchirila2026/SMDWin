using System.Linq;
using SMDWin.Services;
using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    public class Build218Tests
    {
        [Theory]
        [InlineData(@"PCI\VEN_10DE&DEV_1F91&SUBSYS_13311025&REV_A1", "NVIDIA", "VEN_10DE&DEV_1F91")]
        [InlineData(@"PCI\VEN_8086&DEV_3E9B&SUBSYS_13311025", "Intel", "VEN_8086&DEV_3E9B")]
        [InlineData(@"USB\VID_0BDA&PID_8153&REV_3000", "Realtek", "VID_0BDA&PID_8153")]
        [InlineData(@"PCI\VEN_FFFF&DEV_0001", "", "VEN_FFFF&DEV_0001")]
        [InlineData(@"ACPI\VEN_INT&DEV_33A1", "", "VEN_INT&DEV_33A1")]
        [InlineData("", "", "")]
        public void TheMaker_ComesFromTheHardwareId(string id, string maker, string shortId)
        {
            Assert.Equal(maker, DeviceVendor.FromId(id));
            Assert.Equal(shortId, DeviceVendor.ShortId(id));
        }

        [Fact]
        public void TheBenchmarkCards_ShowEveryComponentOnce()
            => Assert.Equal(new[] { 0, 1, 2, 3 }, MainWindow.BenchCardOrder.OrderBy(x => x));
    }
}
