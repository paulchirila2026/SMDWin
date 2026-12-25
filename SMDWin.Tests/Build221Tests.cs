using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Audit of 25.12, session 3: functions that did only half of their work. The tests marked "real Windows" change the build machine
    /// (administrator) and clean up after themselves; without administrator rights they do nothing.</summary>
    public class Build221Tests
    {
        private static bool Admin => Environment.IsPrivilegedProcess;
        private static readonly StartupManagerService Svc = new();
        private static StartupEntry? Find(string name) =>
            Svc.GetStartupEntriesAsync(includeTasks: false).GetAwaiter().GetResult().FirstOrDefault(e => e.Name == name);

        [Theory]
        [InlineData(new byte[] { 2, 0 }, true)]
        [InlineData(new byte[] { 6, 0 }, true)]
        [InlineData(new byte[] { 3, 0 }, false)]
        [InlineData(new byte[] { 7, 0 }, false)]
        [InlineData(new byte[0], true)]
        [InlineData(null, true)]
        public void TheSwitchOfWindows_IsReadAsTaskManagerDoes(byte[]? value, bool on) => Assert.Equal(on, StartupManagerService.IsOn(value));

        [Fact]
        public void EachKindOfEntry_HasItsOwnList()
        {
            Assert.EndsWith(@"\Run32", StartupManagerService.ApprovedKeyFor("HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"));
            Assert.EndsWith(@"\Run", StartupManagerService.ApprovedKeyFor("HKLM", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"));
            Assert.EndsWith(@"\Run", StartupManagerService.ApprovedKeyFor("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run"));
            Assert.EndsWith(@"\StartupFolder", StartupManagerService.ApprovedKeyFor("Folder", @"C:\x"));
            var off = StartupManagerService.ApprovedValue(false, new DateTime(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc));
            Assert.Equal(12, off.Length); Assert.False(StartupManagerService.IsOn(off)); Assert.NotEqual(0, BitConverter.ToInt64(off, 4));
            Assert.Equal(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, StartupManagerService.ApprovedValue(true, DateTime.UtcNow));
        }

        [Fact]
        public void RealWindows_A32BitEntry_CanBeTurnedOffAndOn()
        {
            if (!Admin) return;
            const string run = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", name = "SMDWinTest32";
            using var k = Registry.LocalMachine.CreateSubKey(run, true);
            k.SetValue(name, @"C:\Windows\notepad.exe");
            try
            {
                foreach (bool on in new[] { false, true })
                {
                    Assert.True(Svc.SetEnabled(Find(name)!, on));
                    Assert.Equal(on, Find(name)!.IsEnabled);
                }
            }
            finally
            {
                k.DeleteValue(name, false);
                using var a = Registry.LocalMachine.OpenSubKey(StartupManagerService.ApprovedKeyFor("HKLM", run), true); a?.DeleteValue(name, false);
            }
        }

        [Fact]
        public void RealWindows_AShortcutTurnedOff_StaysInTheList()
        {
            string folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
            if (!Admin || folder.Length == 0) return;
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "SMDWinTestShortcut.cmd"), old = Path.Combine(folder, "Disabled", "SMDWinTestShortcut.cmd");
            File.WriteAllText(file, "rem");
            try
            {
                Assert.True(Find("SMDWinTestShortcut")!.IsEnabled);
                Assert.True(Svc.SetEnabled(Find("SMDWinTestShortcut")!, false));
                Assert.False(Find("SMDWinTestShortcut")!.IsEnabled);
                Assert.True(File.Exists(file));
                // turned off by an older build: moved to "Disabled"
                Directory.CreateDirectory(Path.GetDirectoryName(old)!);
                File.Move(file, old);
                Assert.False(Find("SMDWinTestShortcut")!.IsEnabled);
                Assert.True(Svc.SetEnabled(Find("SMDWinTestShortcut")!, true));
                Assert.True(Find("SMDWinTestShortcut")!.IsEnabled);
                Assert.True(File.Exists(file));
                Assert.False(Directory.Exists(Path.GetDirectoryName(old)));
            }
            finally
            {
                File.Delete(file);
                using var a = Registry.CurrentUser.OpenSubKey(StartupManagerService.ApprovedKeyFor("Folder", ""), true); a?.DeleteValue(Path.GetFileName(file), false);
            }
        }

        [Fact]
        public void RealWindows_ATaskAtSignIn_IsFound_AndCanBeTurnedOff()
        {
            if (!Admin) return;
            const string name = "SMDWinTestTask";
            void Tasks(string args) { using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(WinTool.Exe("schtasks.exe"), args) { CreateNoWindow = true })!; p.WaitForExit(20000); Assert.Equal(0, p.ExitCode); }
            Tasks($"/create /tn {name} /tr \"notepad.exe /a\" /sc onlogon /f");
            try
            {
                StartupEntry Get() => StartupTasks.Read().Single(e => e.Name == name);
                Assert.True(Get().IsEnabled);
                Assert.Contains("notepad.exe", Get().Command);
                Assert.True(Svc.SetEnabled(Get(), false));
                Assert.False(Get().IsEnabled);
                Assert.True(Svc.SetEnabled(Get(), true));
                Assert.True(Get().IsEnabled);
                Assert.DoesNotContain(StartupTasks.Read(), e => StartupTasks.IsPartOfWindows(e.RegistryKey));
            }
            finally { Tasks($"/delete /tn {name} /f"); }
        }

        [Fact]
        public void ATaskThatDoesNotExist_IsNotReportedAsChanged() => Assert.False(StartupTasks.SetEnabled(@"\SMDWin no such task", false));

        // ── commands written by installers ──
        [Theory]
        [InlineData("\"C:\\Program Files\\A b\\un.exe\" /S", "C:\\Program Files\\A b\\un.exe", "/S")]
        [InlineData("C:\\Program Files\\A b\\un.exe /S /x", "C:\\Program Files\\A b\\un.exe", "/S /x")]
        [InlineData("C:\\Program Files\\A b\\un.exe", "C:\\Program Files\\A b\\un.exe", "")]
        [InlineData("C:\\Gone app\\un.exe /S", "C:\\Gone app\\un.exe", "/S")]
        [InlineData("rundll32.exe dfshim.dll,ShArpMaintain x", "rundll32.exe", "dfshim.dll,ShArpMaintain x")]
        [InlineData("", "", "")]
        public void AnUninstallCommand_IsSplitRight(string command, string file, string args)
            => Assert.Equal((file, args), AppCommands.Split(command, f => f == "C:\\Program Files\\A b\\un.exe"));

        // ── drivers ──
        [Theory]
        [InlineData("oem15.inf", true, true)]
        [InlineData("usbxhci.inf", true, false)]
        [InlineData("oem15.inf & calc", false, false)]
        [InlineData(null, false, false)]
        public void OnlyAddedDrivers_CanBeSaved(string? inf, bool isName, bool added)
        {
            Assert.Equal(isName, DriverPackage.IsInfName(inf));
            Assert.Equal(added, DriverPackage.IsThirdParty(inf ?? ""));
        }

        [Fact]
        public void TheFolderOfADriver_HasAValidName()
        {
            Assert.Equal("Intel(R)_HD_630_A_B", DriverPackage.FolderName("Intel(R) HD 630/A:B"));
            Assert.Equal("driver", DriverPackage.FolderName(" / "));
        }

        [Fact]
        public void RealWindows_SomeDevice_HasADriverPackage()
        {
            using var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\ROOT");
            if (root == null) return;
            bool any = root.GetSubKeyNames().SelectMany(a => { using var k = root.OpenSubKey(a); return k?.GetSubKeyNames().Select(b => $@"ROOT\{a}\{b}").ToArray() ?? Array.Empty<string>(); })
                           .Any(id => DriverPackage.InfOf(id).EndsWith(".inf", StringComparison.OrdinalIgnoreCase));
            Assert.True(any);
            Assert.Equal("", DriverPackage.InfOf(@"ROOT\NO\SUCH"));
        }

        /// <summary>One rule for "the antivirus is on": the health check had its own copy, which took "old definitions" for "on".</summary>
        [Fact]
        public void TheStateOfAnAntivirus_IsDecodedInOnePlace()
        {
            string? dir = TranslationCoverageTests.FindRoot();
            if (dir == null) return;
            var copies = Directory.GetFiles(Path.Combine(dir, "Services"), "*.cs").Where(f => File.ReadAllText(f).Contains(">> 12) & 0xF")).Select(Path.GetFileName);
            Assert.Equal(new[] { "WindowsFacts.cs" }, copies);
        }
    }
}
