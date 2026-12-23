using System;
using System.Collections.Generic;
using System.Linq;
using SMDWin.Services;
using SMDWin.Services.Scene;
using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Build 210: the test in the background and the marked incidents.</summary>
    public class Build210Tests
    {
        [Fact]
        public void IncidentTable_HoldsTheMinuteBefore_AndHalfAMinuteAfter()
        {
            var t0 = new DateTime(2026, 12, 23, 11, 0, 0); var s = new BlackBox.Session { Info = new BlackBox.Header { Started = t0 } };
            for (int i = 0; i < 1200; i++) s.Samples.Add(new BlackBox.Sample { Seq = i, Time = t0.AddMilliseconds(500 * i), Stage = "Only the scene", ImageAge = 20, CpuTemp = 51.5f });
            var lines = IncidentFile.Table(s, new List<DateTime> { t0.AddSeconds(120), t0.AddSeconds(590) }).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(1 + 181 + 140, lines.Length); int cells = lines[0].Split(lines[0].Contains(';') ? ';' : ',').Length; Assert.Equal(20, cells);
            Assert.All(lines.Skip(1), l => Assert.Equal(cells, l.TrimEnd('\r').Split(lines[0].Contains(';') ? ';' : ',').Length));
            Assert.Equal("", IncidentFile.Table(s, new List<DateTime> { t0.AddDays(1) }));
        }

        [Fact]
        public void Options_KeepTheMode_ButNotThePlaceOfARepeat()
        {
            var o = System.Text.Json.JsonSerializer.Deserialize<GameTestOptions>(System.Text.Json.JsonSerializer.Serialize(new GameTestOptions { Mode = 1, StartAt = 300 }))!;
            Assert.Equal((1, 0.0), (o.Mode, o.StartAt)); Assert.Equal(7, GameTest.StageNames.Length);
        }

        [Fact]
        public void Summary_ListsTheIncidents()
        {
            var r = new GameTestResult { Reason = "stopped", Ran = TimeSpan.FromHours(3), Level = "Low", Card = "X", MarksFile = @"C:\r\SMDWin-incidents-1.csv" }; r.Marks.Add((new DateTime(2026, 12, 23, 11, 23, 5), true));
            string all = GameTestWindow.Summary(r); Assert.Contains("11:23:05", all); Assert.Contains("SMDWin-incidents-1.csv", all);
        }
    }
}
