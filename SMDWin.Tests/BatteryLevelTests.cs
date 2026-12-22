using System;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    public class BatteryLevelTests
    {
        [Fact]
        public void Zones()
        {
            Assert.Equal(BatteryZone.Crit, BatteryLevel.ZoneOf(0));
            Assert.Equal(BatteryZone.Crit, BatteryLevel.ZoneOf(19));
            Assert.Equal(BatteryZone.Warn, BatteryLevel.ZoneOf(20));
            Assert.Equal(BatteryZone.Warn, BatteryLevel.ZoneOf(49));
            Assert.Equal(BatteryZone.Ok, BatteryLevel.ZoneOf(50));
            Assert.Equal(BatteryZone.Ok, BatteryLevel.ZoneOf(100));
        }

        [Fact]
        public void Parts_FollowTheCharge_AndNeverPassTheEnd()
        {
            Assert.Equal((0.4, 0.4), BatteryLevel.Parts(40, false));
            Assert.True(BatteryLevel.Parts(40, true).ChargeTo > 0.4);
            Assert.Equal(1, BatteryLevel.Parts(97, true).ChargeTo);
            Assert.Equal((1.0, 1.0), BatteryLevel.Parts(100, true));
            Assert.Equal((0.0, 0.0), BatteryLevel.Parts(double.NaN, false));
            Assert.Equal((1.0, 1.0), BatteryLevel.Parts(140, false));
        }

        [Fact]
        public void OldBlockStyles_AreShownAsALevel()
        {
            Assert.True(BatteryLevel.IsLevelStyle("BlockCells"));
            Assert.True(BatteryLevel.IsLevelStyle(null));
            Assert.True(BatteryLevel.IsLevelStyle(BatteryLevel.Style));
            Assert.False(BatteryLevel.IsLevelStyle("Classic"));
        }

        [Fact]
        public void Pulse_LoopsWithoutAJump()
        {
            for (int i = 0; i <= 200; i++) Assert.InRange(BatteryLevel.PulseOpacity(i / 100.0), 0, 1);
            Assert.True(Math.Abs(BatteryLevel.PulseOpacity(0) - BatteryLevel.PulseOpacity(0.9999)) < 0.01);
        }
    }
}
