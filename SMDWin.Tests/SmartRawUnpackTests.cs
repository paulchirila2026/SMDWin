using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // Raw SMART values that some makers pack with several counters (read through Windows, without smartctl).
    public class SmartRawUnpackTests
    {
        [Theory]
        [InlineData(0xBC, 0x400040004L, 4L)]        // Seagate Command Timeout "4 4 4"
        [InlineData(0xBC, 0x000400040005L, 5L)]     // Seagate drives from a Reddit report (CrystalDiskInfo: 5, 3, 1)
        [InlineData(0xBC, 0x000200020003L, 3L)]
        [InlineData(0xBC, 0x000100010001L, 1L)]
        [InlineData(0xBC, 3L, 3L)]                   // a plain count stays as it is
        [InlineData(0x09, 0x00E9AC00FC12L, 64530L)]   // Seagate "64530 (233 172 0)": hours in the low 3 bytes (raw24(raw8))
        [InlineData(0x09, 12345L, 12345L)]
        [InlineData(0x05, 0x400040004L, 0x400040004L)]   // other attributes are not touched
        public void UnpacksOnlyThePackedAttributes(byte id, long raw, long expected)
            => Assert.Equal(expected, HardwareService.UnpackRaw(id, raw));
    }
}
