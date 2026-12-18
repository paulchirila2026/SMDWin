using System;
using System.Collections.Generic;
using SMDWin.Services;
using Xunit;
using static SMDWin.Services.CrashIncidents;

namespace SMDWin.Tests
{
    public class CrashIncidentsTests
    {
        private static readonly DateTime T = new(2026, 12, 16, 8, 54, 0);

        [Fact]
        public void DumpEventAndShutdownWithinTwoMinutes_AreOneIncident()
        {
            var inc = Build(new List<Raw>
            {
                new(T, RawKind.Dump, "0x00000050"),
                new(T.AddSeconds(40), RawKind.BlueScreenEvent, "0x50"),
                new(T.AddSeconds(90), RawKind.UnexpectedShutdown),
            });
            Assert.Single(inc);
            Assert.True(inc[0].BlueScreen);
            Assert.Equal(3, inc[0].Sources);
            Assert.Equal("0x00000050", inc[0].Code);
        }

        [Fact]
        public void TwoDifferentCodes_NoCommonDriver_ProbablyHardware()
        {
            var inc = Build(new List<Raw>
            {
                new(T.AddMinutes(-5), RawKind.Dump, "0x0000000A"),
                new(T, RawKind.Dump, "0x00000050"),
            });
            var v = Diagnose(inc);
            Assert.Equal(VerdictKind.DifferentCodes, v.Kind);
            Assert.Equal(2, v.BlueScreens);
        }

        [Fact]
        public void SameDriverTwice_Driver()
        {
            var inc = Build(new List<Raw>
            {
                new(T.AddDays(-2), RawKind.Dump, "0x00000116", "nvlddmkm.sys"),
                new(T, RawKind.Dump, "0x0000003B", "nvlddmkm.sys"),
            });
            var v = Diagnose(inc);
            Assert.Equal(VerdictKind.Driver, v.Kind);
            Assert.Equal("nvlddmkm.sys", v.Culprit);
        }

        [Fact]
        public void GenericCulprit_IsNotBlamed()
        {
            var inc = Build(new List<Raw>
            {
                new(T.AddDays(-2), RawKind.Dump, "0x00000050", "ntoskrnl.exe", true),
                new(T, RawKind.Dump, "0x00000050", "ntoskrnl.exe", true),
            });
            Assert.Equal(VerdictKind.SameCode, Diagnose(inc).Kind);
        }

        [Fact]
        public void HardwareCode_Hardware()
            => Assert.Equal(VerdictKind.Hardware, Diagnose(Build(new List<Raw> { new(T, RawKind.Dump, "0x00000124") })).Kind);

        [Fact]
        public void OnlyShutdowns()
        {
            var raws = new List<Raw>();
            for (int i = 0; i < 12; i++) raws.Add(new(T.AddDays(-21).AddMinutes(i * 10), RawKind.UnexpectedShutdown));
            var v = Diagnose(Build(raws));
            Assert.Equal(VerdictKind.ShutdownsOnly, v.Kind);
            Assert.Equal(12, v.Shutdowns);
            Assert.Equal(12, v.WorstDayCount);
        }

        [Fact]
        public void KnowledgeBaseFindsCodes()
        {
            Assert.Equal("PAGE_FAULT_IN_NONPAGED_AREA", BsodKnowledge.Find("0x00000050")?.Name);
            Assert.Equal("0x124", BsodKnowledge.Find("WHEA_UNCORRECTABLE_ERROR")?.Code);
            Assert.True(BsodKnowledge.Count >= 34);
        }
    }
}
