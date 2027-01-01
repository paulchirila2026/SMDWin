using System;
using System.Linq;
using SMDWin.Services;
using Xunit;
using P = SMDWin.Services.BatteryHistory.Point;

namespace SMDWin.Tests
{
    /// <summary>Build 228: the charge of the battery over the last days (Power › Battery).</summary>
    public class Build228Tests
    {
        private static readonly DateTime Now = new(2027, 1, 2, 12, 0, 0);

        [Fact]
        public void TheReportOfWindows_GivesTheCharge()
        {
            const string xml = """
                <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012"><RecentUsage>
                <UsageEntry Timestamp="2027-01-02T08:00:00Z" LocalTimestamp="2027-01-02T10:00:00" Ac="0" EntryType="Active" ChargeCapacity="25000" FullChargeCapacity="50000" />
                <UsageEntry Timestamp="2027-01-02T06:00:00Z" LocalTimestamp="2027-01-02T08:00:00" Ac="1" EntryType="Active" ChargeCapacity="50000" FullChargeCapacity="50000" />
                <UsageEntry LocalTimestamp="2027-01-02T11:00:00" Ac="0" ChargeCapacity="0" FullChargeCapacity="0" />
                <UsageEntry LocalTimestamp="nonsense" Ac="0" ChargeCapacity="1" FullChargeCapacity="2" />
                </RecentUsage></BatteryReport>
                """;
            var p = BatteryHistory.Parse(xml);
            Assert.Equal(2, p.Count);
            Assert.Equal((100.0, true, 8), (p[0].Pct, p[0].Ac, p[0].T.Hour));
            Assert.Equal((50.0, false, 10), (p[1].Pct, p[1].Ac, p[1].T.Hour));
            Assert.Empty(BatteryHistory.Parse("not a report"));
            Assert.Empty(BatteryHistory.Parse("<BatteryReport/>"));
        }

        [Fact]
        public void TheSession_FollowsWindowsHistory()
        {
            var windows = new[] { new P(Now.AddHours(-30), 100, false), new P(Now.AddHours(-20), 50, true), new P(Now.AddHours(-1), 90, false) };
            var live = new[] { new P(Now.AddHours(-2), 80, true), new P(Now, 85, true) };
            var j = BatteryHistory.Join(windows, live, Now.AddHours(-24), Now);
            Assert.Equal(new[] { 70.0, 50, 80, 85 }, j.Select(x => Math.Round(x.Pct)));   // the left edge is between 100 and 50; Windows' last point is older news than the session
            Assert.Equal(Now.AddHours(-24), j[0].T);
            var (bat, ac) = BatteryHistory.Times(j);
            Assert.Equal((4.0, 20.0), (bat.TotalHours, ac.TotalHours));
            Assert.Empty(BatteryHistory.Join(windows, Array.Empty<P>(), Now.AddHours(1), Now.AddHours(2)));
        }

        [Theory]
        [InlineData(700, 240, 342.0)]     // a tall window: full cards, the rest for the chart
        [InlineData(430, 240, 250.0)]     // just enough
        [InlineData(400, 240, null)]      // no room: the cards take it all
        [InlineData(500, 360, null)]      // the cards need more themselves
        public void TheChart_OnlyWhereItFits(double rest, double cards, double? height)
            => Assert.Equal(height, SMDWin.Views.MainWindow.CardsHeight(rest, cards));

        /// <summary>The chart draws with a full day, with three days, with one reading and with none.</summary>
        [Fact]
        public void TheChart_Draws()
        {
            Exception? error = null; int[] painted = new int[4];
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    var day = Enumerable.Range(0, 48).Select(i => new P(Now.AddMinutes(-30 * (47 - i)), 100 - i, i > 30)).ToArray();
                    var cases = new (P[] Pts, double Hours)[] { (day, 24), (day, 72), (day[..1], 24), (Array.Empty<P>(), 24) };
                    for (int k = 0; k < cases.Length; k++)
                    {
                        var c = new SMDWin.Views.BatteryHistoryChart();
                        c.Show(cases[k].Pts, cases[k].Hours, Now);
                        c.Measure(new System.Windows.Size(900, 180)); c.Arrange(new System.Windows.Rect(0, 0, 900, 180)); c.UpdateLayout();
                        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(900, 180, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                        bmp.Render(c);
                        var px = new byte[900 * 180 * 4]; bmp.CopyPixels(px, 900 * 4, 0);
                        painted[k] = Enumerable.Range(0, 900 * 180).Count(i => px[i * 4 + 3] > 0);
                    }
                }
                catch (Exception ex) { error = ex; }
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
            Assert.Null(error);
            Assert.True(painted[0] > painted[1] && painted[1] > painted[2], string.Join(" ", painted));
            Assert.Equal(painted[2], painted[3]);   // one reading is not a line yet: only the grid
        }
    }
}
