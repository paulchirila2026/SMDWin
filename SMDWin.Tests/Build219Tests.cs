using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SMDWin.Models;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>Audit of 25.12, session 1: Undo belongs to one computer, and files survive an interruption.</summary>
    public sealed class Build219Tests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "smdwin-tests-" + Guid.NewGuid().ToString("N"));
        public Build219Tests() => Directory.CreateDirectory(_dir);
        public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

        private string P(params string[] parts) => Path.Combine(new[] { _dir }.Concat(parts).ToArray());

        /// <summary>A program on "stick", used on the computer "pc".</summary>
        private UndoFile<Dictionary<string, int>> Undo(string pc, string stick = "stick", bool adopt = false)
            => new("undo.json", P(pc, "ProgramData"), P(stick, "Undo"), pc, P(stick, "undo.json"), adopt);

        [Fact]
        public void TheSecondComputer_DoesNotGetTheValuesOfTheFirst()
        {
            Undo("A").Save(new() { ["SysMain"] = 2 });
            Assert.Empty(Undo("B").Load());
            Undo("B").Save(new() { ["SysMain"] = 3 });
            Assert.Equal(2, Undo("A").Load()["SysMain"]);
            Assert.Equal(3, Undo("B").Load()["SysMain"]);
        }

        [Fact]
        public void Undo_WorksFromAnotherStick_AndWithoutTheComputersOwnCopy()
        {
            Undo("A").Save(new() { ["x"] = 1 });
            Assert.Equal(1, Undo("A", "another stick").Load()["x"]);
            Directory.Delete(P("A", "ProgramData"), true);
            Assert.Equal(1, Undo("A").Load()["x"]);
        }

        [Fact]
        public void WhatWasUndoneFromAnotherStick_DoesNotComeBack()
        {
            Undo("A", "stick 1").Save(new() { ["x"] = 1 });
            Undo("A", "stick 2").Clear();
            Assert.Empty(Undo("A", "stick 1").Load());
        }

        [Fact]
        public void ACopyFromAnotherComputer_IsIgnored()
        {
            Undo("A").Save(new() { ["x"] = 1 });
            Directory.CreateDirectory(P("B", "ProgramData"));
            File.Copy(P("A", "ProgramData", "undo.json"), P("B", "ProgramData", "undo.json"));   // the disk of A cloned into B
            Assert.Empty(Undo("B").Load());
        }

        [Fact]
        public void ADamagedCopy_IsReplacedByTheOther()
        {
            Undo("A").Save(new() { ["x"] = 1 });
            File.WriteAllText(P("A", "ProgramData", "undo.json"), "{ \"Mach");
            Assert.Equal(1, Undo("A").Load()["x"]);
        }

        [Theory]
        [InlineData(true, 1)]
        [InlineData(false, 0)]
        public void TheCommonFileOfOlderVersions_IsUsedOnlyWhenTheProgramIsInstalled(bool installedHere, int entries)
        {
            Directory.CreateDirectory(P("stick"));
            File.WriteAllText(P("stick", "undo.json"), "{\"x\":1}");
            Assert.Equal(entries, Undo("A", adopt: installedHere).Load().Count);
            Assert.Equal(!installedHere, File.Exists(P("stick", "undo.json")));   // on a stick it is left alone: nobody knows whose it is
            Undo("A", adopt: installedHere).Clear();
            if (installedHere) Assert.Empty(Undo("A", adopt: true).Load());
        }

        [Fact]
        public void NothingWritable_IsSaid()
        {
            File.WriteAllText(P("file"), "");   // a file where a folder is needed
            var u = new UndoFile<Dictionary<string, int>>("undo.json", P("file", "a"), P("file", "b"), "A", P("none"), false);
            Assert.False(u.Save(new() { ["x"] = 1 }));
        }

        // ── Windows version lock ──
        [Theory]
        [InlineData(19045, "Windows 10")]
        [InlineData(22000, "Windows 11")]
        [InlineData(26100, "Windows 11")]
        public void TheProduct_ComesFromTheBuildNumber(int build, string product) => Assert.Equal(product, WinVersionLock.ProductOf(build));

        [Theory]
        [InlineData("24H2", "2009", "24H2")]
        [InlineData(null, "1909", "1909")]
        [InlineData(null, null, "")]
        public void TheVersion_IsNeverGuessed(string? display, string? release, string expected) => Assert.Equal(expected, WinVersionLock.VersionOf(display, release));

        [Fact]
        public void ALockForTheWrongProduct_IsNotALock_AndIsRecognised()
        {
            Assert.True(WinVersionLock.IsLocked(1, "24H2", "Windows 11", "24H2", "Windows 11"));
            Assert.False(WinVersionLock.IsLocked(1, "24H2", "Windows 10", "24H2", "Windows 11"));
            Assert.True(WinVersionLock.IsOldMistake(1, "24H2", "Windows 10", "24H2", "Windows 11"));
            Assert.False(WinVersionLock.IsOldMistake(1, "22H2", "Windows 10", "24H2", "Windows 11"));   // somebody else's policy: left alone
            Assert.False(WinVersionLock.IsOldMistake(1, "22H2", "Windows 10", "22H2", "Windows 10"));
            Assert.False(WinVersionLock.IsLocked(null, null, null, "24H2", "Windows 11"));
            Assert.False(WinVersionLock.IsLocked(1, "", null, "", "Windows 11"));
        }

        // ── services ──
        [Theory]
        [InlineData("dmwappushservice", "Manual", false)]
        [InlineData("WSearch", "Automatic", true)]
        [InlineData("SysMain", "Automatic", false)]
        [InlineData("SomeProgramService", "Automatic", false)]
        public void AServiceWithNothingRemembered_GetsTheWindowsDefault(string name, string type, bool delayed)
            => Assert.Equal((type, delayed), StartupOriginalStateStore.WindowsDefault(name));

        [Theory]
        [InlineData("Automatic", "auto")]
        [InlineData("Automatic (delayed)", "delayed-auto")]
        [InlineData("Manual", "demand")]
        [InlineData("Disabled", "disabled")]
        public void Sc_GetsTheNamesItKnows(string ours, string sc) => Assert.Equal(sc, OptimizeBackup.ScNameOf(ours));

        // ── sensor driver ──
        [Fact]
        public void TheSensorDriver_IsOursOnlyWhereItWasInstalled()
        {
            var s = new AppSettings();
            SensorDriverOwner.Mark(s, "AAA"); SensorDriverOwner.Mark(s, "AAA");
            Assert.Equal("AAA", s.SensorDriverPcs);
            Assert.True(SensorDriverOwner.IsOurs(s, "AAA"));
            Assert.False(SensorDriverOwner.IsOurs(s, "BBB"));

            var old = new AppSettings { SensorDriverIsOurs = true };
            SensorDriverOwner.Adopt(old, "AAA", installedHere: false);
            Assert.False(SensorDriverOwner.IsOurs(old, "AAA"));
            SensorDriverOwner.Adopt(old, "AAA", installedHere: true);
            Assert.True(SensorDriverOwner.IsOurs(old, "AAA"));
        }

        // ── files ──
        [Fact]
        public void SafeFile_ReplacesTheFile_AndLeavesNothingBehind()
        {
            SafeFile.WriteAllText(P("new", "a.txt"), "ă1", durable: true);
            SafeFile.WriteAllText(P("new", "a.txt"), "ă2");
            Assert.Equal("ă2", File.ReadAllText(P("new", "a.txt")));
            Assert.Single(Directory.GetFiles(P("new")));
            SafeFile.WriteAllLines(P("new", "a.txt"), new[] { "x", "y" });
            Assert.Equal(new[] { "x", "y" }, File.ReadAllLines(P("new", "a.txt")));
        }

        [Fact]
        public void SafeFile_ThatCannotFinish_KeepsTheOldContent()
        {
            SafeFile.WriteAllText(P("a.txt"), "old");
            using (new FileStream(P("a.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
                Assert.ThrowsAny<Exception>(() => SafeFile.WriteAllText(P("a.txt"), "new"));
            Assert.Equal("old", File.ReadAllText(P("a.txt")));
            Assert.Single(Directory.GetFiles(_dir));
        }

        [Fact]
        public void DamagedSettings_ComeBackFromTheLastGoodCopy()
        {
            string f = P("settings.json");
            File.WriteAllText(f, "{\"Language\":\"ro\"}");
            Assert.Equal(SettingsService.Problem.None, SettingsService.ReadOrRecover(f).Problem);

            foreach (string bad in new[] { "", "{\"Langu", "\0\0\0\0" })
            {
                File.WriteAllText(f, bad);
                var (s, p) = SettingsService.ReadOrRecover(f);
                Assert.Equal(SettingsService.Problem.LastGoodCopyUsed, p);
                Assert.Equal("ro", s.Language);
                Assert.Equal(bad, File.ReadAllText(f + ".damaged"));
            }
            File.Delete(f + ".bak");
            Assert.Equal(SettingsService.Problem.DefaultsUsed, SettingsService.ReadOrRecover(f).Problem);
        }
    }
}
