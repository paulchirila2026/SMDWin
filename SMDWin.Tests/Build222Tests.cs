using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Audit of 25.12, session 4: firewall rules by their own id, all the batteries, the clock in any language.</summary>
    public class Build222Tests
    {
        // ── clock ──
        private const string German = "Sprungindikator: 0(keine Warnung)\r\nStratum: 4 (Sekundärreferenz - synchr. über (S)NTP)\r\nPräzision: -23 (119.209ns pro Tick)\r\nStammverzögerung: 0.0324126s\r\nStammabweichung: 15.5604853s\r\nReferenz-ID: 0xC0A8320B (Quell-IP: 192.168.50.11)\r\nLetzte erfolgr. Synchronisierungszeit: 25.08.2021 11:57:44\r\nQuelle: time.windows.com\r\nAbrufintervall: 10 (1024s)\r\n";
        private const string GermanNever = "Sprungindikator: 3(nicht synchronisiert)\nStratum: 0 (nicht angegeben)\nPräzision: -23\nStammverzögerung: 0.0000000s\nStammabweichung: 0.0000000s\nReferenz-ID: 0x00000000 (nicht angegeben)\nLetzte erfolgr. Synchronisierungszeit: nicht angegeben\nQuelle: Local CMOS Clock\nAbrufintervall: 10 (1024s)\n";
        private const string English = "Leap Indicator: 0(no warning)\nStratum: 3\nPrecision: -23\nRoot Delay: 0.03s\nRoot Dispersion: 7.7s\nReferenceId: 0xED11CC5F\nLast Successful Sync Time: 12/24/2026 9:15:02 PM\nSource: time.windows.com,0x9\nPoll Interval: 10 (1024s)\n";

        [Fact]
        public void TheClock_IsReadInAnyLanguage()
        {
            var de = CultureInfo.GetCultureInfo("de-DE"); var us = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal((ClockStatus.Kind.Synced, new DateTime(2021, 8, 25, 11, 57, 44)), ClockStatus.Parse(German, de));
            Assert.Equal((ClockStatus.Kind.Synced, new DateTime(2026, 12, 24, 21, 15, 2)), ClockStatus.Parse(English, us));
            Assert.Equal(ClockStatus.Kind.NeverSynced, ClockStatus.Parse(GermanNever, de).Kind);
            Assert.Equal(ClockStatus.Kind.OwnClockOnly, ClockStatus.Parse(German.Replace("time.windows.com", "Free-running System Clock"), de).Kind);
            Assert.Equal(ClockStatus.Kind.Unknown, ClockStatus.Parse("The following error occurred: The service has not been started. (0x80070426)", us).Kind);
            Assert.Equal((ClockStatus.Kind.Synced, (DateTime?)null), ClockStatus.Parse(English.Replace("12/24/2026 9:15:02 PM", "?"), us));
        }

        // ── batteries ──
        private static BatteryPart Part(int design, int full, int cycles = 0, double drawW = 0) => new() { DesignMWh = design, FullMWh = full, Cycles = cycles, DischargeW = drawW, VoltageV = 11.4 };

        [Fact]
        public void TwoBatteries_AreAddedUp_AndTheWeakerOneIsSeen()
        {
            var i = new BatteryInfo { Present = true, ChargePercent = 80 };
            BatteryService.Combine(i, new[] { Part(24000, 23000, 100, 5), Part(48000, 19200, 700, 7), new BatteryPart() });
            Assert.Equal(2, i.Parts.Count);
            Assert.Equal((72000, 42200), (i.DesignCapacityMWh, i.FullCapacityMWh));
            Assert.Equal(59, i.HealthPercent);
            Assert.Equal(40, i.WeakestHealth);
            Assert.Equal(700, i.CycleCount);
            Assert.Equal(12, i.DischargePowerW);
        }

        [Fact]
        public void OneBattery_IsAsBefore()
        {
            var i = new BatteryInfo { Present = true, ChargePercent = 80 };
            BatteryService.Combine(i, new[] { Part(50000, 40000) });
            Assert.Equal(80, i.HealthPercent); Assert.Equal(80, i.WeakestHealth);
            // a battery that does not say its capacity when new does not spoil the figure of the other
            BatteryService.Combine(i, new[] { Part(50000, 40000), Part(0, 20000) });
            Assert.Equal(80, i.HealthPercent);
            var none = new BatteryInfo { Present = true };
            BatteryService.Combine(none, Array.Empty<BatteryPart>());
            Assert.Null(none.HealthPercent);
        }

        [Theory]
        [InlineData("20210714000000.000000+000", "07/2021")]
        [InlineData("", "")]
        [InlineData("21230", "07/2021")]
        [InlineData("00000000000000.000000+000", "")]
        public void TheDateOfABattery_IsRead(string raw, string expected) => Assert.Equal(expected, BatteryService.DateOf(raw));

        // ── firewall ──
        [Fact]
        public void RuleIds_AreQuoted()
        {
            Assert.Equal("'{A-1}'", FirewallService.Quoted("{A-1}"));
            Assert.Equal("'it''s'", FirewallService.Quoted("it's"));
            Assert.Equal(@"([regex]::Unescape('Regul\u0103 \u0027x\u0027'))", FirewallService.Quoted("Regulă 'x'"));
            Assert.Contains("'ok 7'", FirewallService.ActionScript(new[] { (7, "x", true) }));
        }

        [Fact]
        public async System.Threading.Tasks.Task RealWindows_OnlyTheChosenRuleChanges_AndItsOldStateIsKept()
        {
            if (!Environment.IsPrivilegedProcess) return;
            const string same = "SMDWin test rule", a = "SMDWinTest-ă'A", b = "SMDWinTest-B";
            void Ps(string script)
            {
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WinTool.Exe("powershell.exe"), "-NoProfile -EncodedCommand " + Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script))) { CreateNoWindow = true })!;
                p.WaitForExit(60000);
            }
            Ps($"New-NetFirewallRule -Name {FirewallService.Quoted(a)} -DisplayName '{same}' -Direction Inbound -Action Allow -Protocol TCP -LocalPort 47011; New-NetFirewallRule -Name '{b}' -DisplayName '{same}' -Direction Inbound -Action Block -Protocol UDP -LocalPort 47011");
            try
            {
                var svc = new FirewallService();
                async System.Threading.Tasks.Task<Dictionary<string, string>> Now() => (await svc.GetRulesAsync(same)).ToDictionary(r => r.LocalPorts + r.Protocol, r => r.Action);
                var rules = await svc.GetRulesAsync(same);
                Assert.Equal(2, rules.Count);
                string idA = rules.Single(r => r.Protocol == "TCP").Id;
                if (idA != a) idA = a;   // the list is read through the console, which may lose the letter; the change itself must not

                var done = await svc.SetActionsAsync(new Dictionary<string, bool> { [idA] = false }, new Dictionary<string, string> { [idA] = "Allow" });
                Assert.Equal(new[] { idA }, done);
                Assert.All(await Now(), r => Assert.Equal("Block", r.Value));
                Assert.Equal("Allow", FirewallService.ActionsBefore()[idA]);
                Assert.False(FirewallService.ActionsBefore().ContainsKey(b));

                await svc.SetActionsAsync(new Dictionary<string, bool> { [idA] = true }, new Dictionary<string, string> { [idA] = "Block" });
                var end = await Now();
                Assert.Equal("Allow", end["47011TCP"]); Assert.Equal("Block", end["47011UDP"]);
                Assert.False(FirewallService.ActionsBefore().ContainsKey(idA));

                Assert.Empty(await svc.SetActionsAsync(new Dictionary<string, bool> { ["SMDWin no such rule"] = true }, new Dictionary<string, string> { ["SMDWin no such rule"] = "Block" }));
                Assert.False(FirewallService.ActionsBefore().ContainsKey("SMDWin no such rule"));
            }
            finally { Ps($"Remove-NetFirewallRule -DisplayName '{same}'"); }
        }
    }
}
