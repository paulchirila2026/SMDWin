using System.Text.Json;
using System.Linq;
using SMDWin.Services;
using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>b226: what the self-tests of 29 and 30 December showed.</summary>
    public class Build226Tests
    {
        private static string Outcome(string body)
        {
            using var d = JsonDocument.Parse(SelfTestArchive.ResultsJson("── 3/7  STAGE ────\n" + body + "\n", stopped: false));
            return d.RootElement.GetProperty("stages").EnumerateArray().Single().GetProperty("outcome").GetString() ?? "";
        }

        [Theory]
        [InlineData("  ✔ GPU load — max 99%", "Passed")]
        [InlineData("  ◆ System: GPU not tested — no video driver installed", "NotTested")]
        [InlineData("  ○ skipped — a stress test started by the user is running (left untouched)", "NotTested")]
        [InlineData("  · No battery present (desktop or battery removed) — skipping.", "NotTested")]
        [InlineData("  ◆ System: GPU stress was stopped by the temperature safety (CPU at 100 °C)", "ThermalStop")]
        [InlineData("  ✔ one\n  ⚠ two", "Partial")]
        [InlineData("  ✔ one\n  ◆ System: Missing devices — not tested", "Passed")]
        [InlineData("  ✘ broken", "Failed")]
        public void AStageThatDidNotRun_IsNotPassed(string body, string expected) => Assert.Equal(expected, Outcome(body));

        [Theory]
        [InlineData("AMD Radeon (TM) Graphics", "AMD Radeon (TM) Graphics", true)]
        [InlineData("AMD Radeon(TM) Graphics", "AMD Radeon Graphics", true)]
        [InlineData("Intel(R) Arc(TM) 140V GPU (8GB)", "Intel(R) Arc(TM) Graphics (≈ CPU pkg)", true)]
        [InlineData("NVIDIA GeForce RTX 4070", "NVIDIA GeForce GT 1030", false)]
        [InlineData("AMD Radeon Graphics", "Intel(R) Graphics", false)]
        public void TheSameCard_IsRecognised(string a, string b, bool same) => Assert.Equal(same, MainWindow.Similar(a, b));

        [Theory]
        [InlineData("HP", "HP ProBook 470 G5", "HP ProBook 470 G5")]
        [InlineData("Acer", "Swift SF514-55T", "Acer Swift SF514-55T")]
        [InlineData("", "Model", "Model")]
        [InlineData("Dell", null, "Dell")]
        [InlineData("HP", "HPE ProLiant", "HP HPE ProLiant")]
        public void TheMakerIsNotWrittenTwice(string maker, string? model, string expected) => Assert.Equal(expected, PcModelName.Of(maker, model));

        [Theory]
        [InlineData("Wi-Fi-WFP Native MAC Layer LightWeight Filter-0000", true)]
        [InlineData("Intel(R) Wi-Fi 6 AX201 160MHz-QoS Packet Scheduler-0000", true)]
        [InlineData("Intel(R) Wi-Fi 6 AX201 160MHz", false)]
        [InlineData("Wi-Fi 2", false)]
        public void FiltersAreNotAdapters(string name, bool filter) => Assert.Equal(filter, SelfTestService.IsNetworkFilter(name));
    }
}
