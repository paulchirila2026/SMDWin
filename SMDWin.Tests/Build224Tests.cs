using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Audit of 25.12, session 6: finishing touches.</summary>
    public class Build224Tests
    {
        private const string Report = """
            <?xml version="1.0" encoding="utf-8"?>
            <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012"><Batteries>
              <Battery><Id>45N1160</Id><Manufacturer>SANYO</Manufacturer><SerialNumber>12</SerialNumber><Chemistry>LION</Chemistry><DesignCapacity>47520</DesignCapacity><FullChargeCapacity>40010</FullChargeCapacity><CycleCount>214</CycleCount></Battery>
              <Battery><Id>45N1127</Id><Manufacturer>LGC</Manufacturer><Chemistry>LiP</Chemistry><DesignCapacity>23200</DesignCapacity><FullChargeCapacity>21000</FullChargeCapacity><CycleCount>0</CycleCount></Battery>
            </Batteries><History><HistoryEntry FullChargeCapacity="1"/></History></BatteryReport>
            """;

        [Fact]
        public void TheReportOfPowercfg_GivesEveryBattery()
        {
            var b = BatteryReport.Parse(Report);
            Assert.Equal(new[] { "SANYO 47520 40010 214 LION", "LGC 23200 21000 0 LiP" }, b.Select(x => $"{x.Manufacturer} {x.DesignMWh} {x.FullMWh} {x.Cycles} {x.Chemistry}"));
            Assert.Equal(84, b[0].Health);
        }

        [Fact]
        public void OnlyTheFoldersOfOlderVersions_AreRemoved()
        {
            string dir = Directory.CreateTempSubdirectory("smdwin-old").FullName;
            try
            {
                foreach (var n in new[] { "0123456789ab", "aabbccddeeff", "something", "0123456789abcd" }) { Directory.CreateDirectory(Path.Combine(dir, n, "Tools")); File.WriteAllText(Path.Combine(dir, n, "Tools", "a.txt"), "x"); }
                Assert.Equal(1, AppPaths.RemoveOldBundles(dir, "aabbccddeeff"));
                Assert.Equal(new[] { "0123456789abcd", "aabbccddeeff", "something" }, Directory.GetDirectories(dir).Select(d => Path.GetFileName(d)!).OrderBy(x => x, StringComparer.Ordinal));
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void RealWindows_TheTimerIsSet_SetAgain_AndCancelled()
        {
            if (!Environment.IsPrivilegedProcess) return;
            try
            {
                Assert.Null(ShutdownCommand.Schedule(36000));
                Assert.Null(ShutdownCommand.Schedule(35000));   // over the first one
            }
            finally { Assert.Null(ShutdownCommand.Cancel()); }
            Assert.Null(ShutdownCommand.Cancel());              // nothing left: not an error
            Assert.NotNull(ShutdownCommand.Schedule(-5));       // refused by Windows
        }

        /// <summary>An error in a click nobody waits for must stay with that button: no "async void" without its own try.</summary>
        [Fact]
        public void ClicksThatWaitForNobody_KeepTheirErrors()
        {
            string root = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(root, "SMDWin.csproj"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("SMDWin.csproj");
            var oneLine = Directory.GetFiles(Path.Combine(root, "views"), "*.cs", SearchOption.AllDirectories)
                .SelectMany(f => File.ReadLines(f).Where(l => Regex.IsMatch(l, @"async void \w+\([^)]*\)\s*=>")).Select(l => Path.GetFileName(f) + ": " + l.Trim())).ToList();
            Assert.True(oneLine.Count == 0, string.Join("\n", oneLine));
        }
    }
}
