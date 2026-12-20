using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // HardwareDB 1.0 (20.12.2026): the extended profiles, with the names Windows really reports
    public class HardwareProfilesTests
    {
        [Fact]
        public void LaptopCpu_GetsItsTjMax()
        {
            var c = HardwareDatabaseService.LookupCpu("11th Gen Intel(R) Core(TM) i5-1135G7 @ 2.40GHz");
            Assert.NotNull(c);
            Assert.Equal(100, c!.TjMaxC);
        }

        [Fact]
        public void Ryzen5600_IsNot5600X()
        {
            // the old Contains could take the 5600X (TjMax 95) for a 5600 (TjMax 90)
            var c = HardwareDatabaseService.LookupCpu("AMD Ryzen 5 5600 6-Core Processor");
            Assert.NotNull(c);
            Assert.Equal(90, c!.TjMaxC);
            Assert.DoesNotContain("5600X", c.Name);
        }

        [Fact]
        public void I5_12400_IsNot12400F()
        {
            var c = HardwareDatabaseService.LookupCpu("12th Gen Intel(R) Core(TM) i5-12400");
            Assert.NotNull(c);
            Assert.DoesNotContain("12400F", c!.Name);
        }

        [Fact]
        public void X3D_Profile()
        {
            var c = HardwareDatabaseService.LookupCpu("AMD Ryzen 7 7800X3D 8-Core Processor");
            Assert.NotNull(c);
            Assert.Equal(89, c!.TjMaxC);
        }

        [Fact]
        public void OldCpu_StillFound()
            => Assert.NotNull(HardwareDatabaseService.LookupCpu("Intel(R) Core(TM) i5-4570 CPU @ 3.20GHz"));

        [Fact]
        public void GpuReference_DesktopOnly()
        {
            Assert.Equal(90, HardwareProfiles.GpuReference("NVIDIA GeForce RTX 4070")?.MaxC);
            Assert.Null(HardwareProfiles.GpuReference("NVIDIA GeForce RTX 4070 Laptop GPU"));
        }

        [Fact]
        public void StorageReference_ByWindowsModel()
        {
            Assert.Equal(80, HardwareProfiles.StorageRef("KINGSTON SA400S37240G")?.Tbw);
            Assert.Equal("SMR", HardwareProfiles.StorageRef("ST2000DM008-2FR102")?.Recording);
            Assert.Null(HardwareProfiles.StorageRef("Some Unknown SSD 512GB"));
        }
    }
}
