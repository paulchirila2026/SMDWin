using System;
using System.Collections.Generic;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // SSD life left at today's writing rate (Storage › SMART): computed only from real readings, never invented.
    public class EnduranceForecastTests
    {
        private static SmartSnapshot S(DateTime t, long tbw, int wear) => new() { Timestamp = t, TbwGB = tbw, WearLevel = wear };

        [Fact]
        public void TenDaysAt25GbPerDay_GivesYears()
        {
            var t0 = new DateTime(2026, 11, 1);
            // 24 TB written for 10 % of wear → 2.4 TB per 1 %; 90 % left → 216 TB; at 25 GB/day → ~23.7 years (clamped later at 99)
            var list = new List<SmartSnapshot> { S(t0, 23750, 90), S(t0.AddDays(10), 24000, 90) };
            Assert.True(SmartHistoryService.TryEnduranceForecast(list, out double perDay, out double years));
            Assert.Equal(25, perDay, 1);
            Assert.InRange(years, 23, 24.5);
        }

        [Fact]
        public void SurfaceScanEntries_AreNotMeasurements()
        {
            // storage audit P1.12: a scan entry copies the counters before it; it must not stretch the time span
            var t0 = new DateTime(2026, 11, 1);
            var list = new List<SmartSnapshot> { S(t0, 100, 90), S(t0.AddDays(2), 200, 90), S(t0.AddDays(10), 200, 90) };
            list[2].ScanOnly = true;
            Assert.False(SmartHistoryService.TryEnduranceForecast(list, out _, out _));
        }

        [Fact]
        public void ShortHistory_GivesNothing()
        {
            var t0 = new DateTime(2026, 11, 1);
            Assert.False(SmartHistoryService.TryEnduranceForecast(new List<SmartSnapshot> { S(t0, 100, 90), S(t0.AddHours(30), 200, 90) }, out _, out _));
        }

        [Fact]
        public void NoWearCounterOrUnworn_GivesNothing()
        {
            var t0 = new DateTime(2026, 11, 1);
            Assert.False(SmartHistoryService.TryEnduranceForecast(new List<SmartSnapshot> { S(t0, 100, -1), S(t0.AddDays(5), 200, -1) }, out _, out _));
            Assert.False(SmartHistoryService.TryEnduranceForecast(new List<SmartSnapshot> { S(t0, 100, 100), S(t0.AddDays(5), 200, 100) }, out _, out _));
        }
    }
}
