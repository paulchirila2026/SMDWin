using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SMDWin.Services;
using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Audit of 25.12, session 2: only the programs of Windows are started, and only what was checked runs.</summary>
    public class Build220Tests
    {
        private static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        [Theory]
        [InlineData("powercfg", @"System32\powercfg.exe")]
        [InlineData("netsh.exe", @"System32\netsh.exe")]
        [InlineData("explorer.exe", "explorer.exe")]
        [InlineData("powershell", @"System32\WindowsPowerShell\v1.0\powershell.exe")]
        [InlineData("services.msc", @"System32\services.msc")]
        [InlineData("not-a-windows-tool", @"System32\not-a-windows-tool.exe")]
        public void WindowsPrograms_AreStartedFromTheWindowsFolder(string name, string expected)
            => Assert.Equal(Path.Combine(Win, expected), WinTool.Exe(name), ignoreCase: true);

        [Fact]
        public void OtherPaths_StayAsTheyAre()
        {
            Assert.Equal(@"D:\a\setup.exe", WinTool.Exe(@"D:\a\setup.exe"));
            Assert.Equal("setup.exe", WinTool.IfWindows("setup.exe"));
            Assert.Equal(Path.Combine(Win, "System32", "rundll32.exe"), WinTool.IfWindows("rundll32.exe"), ignoreCase: true);
        }

        /// <summary>A new "Process.Start("netsh"…)" would bring the problem back.</summary>
        [Fact]
        public void NoProgram_IsStartedByItsNameAlone()
        {
            string? root = TranslationCoverageTests.FindRoot();
            if (root == null) return;
            var rx = new Regex(@"(ProcessStartInfo\(\s*|Process\.Start\(\s*|ProcessRunner\.RunAsync\(\s*|FileName\s*=\s*)""[A-Za-z0-9_\-]+(\.(exe|msc|cpl))?""");
            var bad = new[] { "Services", "views" }.SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
                .SelectMany(f => rx.Matches(File.ReadAllText(f)).Select(m => Path.GetFileName(f) + ": " + m.Value))
                .Where(x => !x.Contains("\"folder\"") && !x.Contains("\"wifi_passwords\"")).ToList();   // names proposed in a Save window
            Assert.True(bad.Count == 0, string.Join("\n", bad));
        }

        [Fact]
        public void AProtectedFolder_LosesWhatDoesNotBelong_AndKeepsTheRest()
        {
            string dir = Path.Combine(Path.GetTempPath(), "smdwin-prot-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, "smartctl.exe"), "x");
                File.WriteAllText(Path.Combine(dir, "version.dll"), "x");
                ProtectedFolder.Secure(dir, new[] { "smartctl.exe" });
                Assert.True(File.Exists(Path.Combine(dir, "smartctl.exe")));
                if (!Environment.IsPrivilegedProcess) return;
                Assert.False(File.Exists(Path.Combine(dir, "version.dll")));
                var acl = new DirectoryInfo(dir).GetAccessControl();
                Assert.True(acl.AreAccessRulesProtected);
                Assert.Equal(3, acl.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Count);
                File.WriteAllText(Path.Combine(dir, "drivedb.h"), "x");   // SMD Win itself can still write
            }
            finally { Directory.Delete(dir, true); }
        }

        [Fact]
        public void ASecret_IsMarkedToStayOutOfTheClipboardHistory()
        {
            Exception? err = null;
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    var d = SecretClipboard.Data("123456");
                    Assert.Equal("123456", d.GetText());
                    Assert.True(d.GetDataPresent("CanIncludeInClipboardHistory"));
                    Assert.Equal(new byte[4], ((MemoryStream)d.GetData("CanUploadToCloudClipboard")).ToArray());
                }
                catch (Exception ex) { err = ex; }
            });
            t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); t.Join();
            Assert.Null(err);
        }
    }
}
