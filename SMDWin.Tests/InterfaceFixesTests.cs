using System.Windows;
using SMDWin.Services;
using SMDWin.Views.Net;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Small things found on the self-test pictures of 22.12.</summary>
    public class InterfaceFixesTests
    {
        [Theory]
        [InlineData("A1_Manufacturer0", true)]
        [InlineData("Array1_PartNumber0", true)]
        [InlineData("Manufacturer00", true)]
        [InlineData("PartNum1", true)]
        [InlineData("[Empty]", true)]
        [InlineData("Undefined", true)]
        [InlineData("Kingston", false)]
        [InlineData("M471A5244CB0-CTD", false)]
        [InlineData("99U5469-045.A00LF", false)]
        [InlineData("", false)]
        public void BiosTemplateNames_AreNotShownAsAMaker(string value, bool template)
            => Assert.Equal(template, HardwareService.IsBiosTemplate(value));

        [Fact]
        public void MapOutline_DoesNotJumpAcrossTheMap()
        {
            // the end of Siberia: 170 → 180 → (−180) → −170
            var ring = new[] { new Point(170, 65), new Point(180, 66), new Point(-180, 66), new Point(-170, 65), new Point(170, 64) };
            var r = WorldMapView.Unwrap(ring);
            for (int i = 1; i < r.Length; i++) Assert.True(System.Math.Abs(r[i].X - r[i - 1].X) <= 180, $"jump at {i}");
            Assert.Equal(190, r[3].X);
            Assert.Equal(170, r[4].X);
        }
    }
}
