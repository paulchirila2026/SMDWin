using System.Globalization;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    public class Build206Tests
    {
        [Theory]
        [InlineData("ro", "1\u00A0339,5")]
        [InlineData("de", "1\u00A0339,5")]
        [InlineData("fr", "1\u00A0339,5")]
        [InlineData("en", "1,339.5")]
        public void Numbers_FollowTheLanguage_NotWindows(string lang, string expected)
        {
            foreach (string windows in new[] { "en-US", "ro-RO", "de-CH" })
                Assert.Equal(expected, 1339.5.ToString("N1", NumberCulture.For(lang, new CultureInfo(windows))));
        }

        [Theory]
        [InlineData(0, true, false)]
        [InlineData(3010, true, true)]
        [InlineData(1641, true, true)]
        [InlineData(5, false, false)]
        public void DriverInstall_ARestartIsNotAFailure(int code, bool ok, bool restart)
            => Assert.Equal((ok, restart), PawnIOService.ReadExitCode(code));

        [Fact]
        public void ServiceTexts_HaveFourLanguages_AndNoOldLabels()
        {
            Assert.True(ServiceDescriptions.Texts.Count >= 30);
            foreach (var (name, t) in ServiceDescriptions.Texts)
            {
                Assert.True(t.Length == 4, name);
                foreach (string s in t) { Assert.DoesNotContain("[", s); Assert.EndsWith(".", s); }
            }
            Assert.Null(ServiceDescriptions.For("no-such-service", "ro"));
            Assert.Contains("Se lasă pornit", ServiceDescriptions.For("wsearch", "ro"));
        }
    }
}
