using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace SMDWin.Services
{
    /// <summary>
    /// "Stay on this Windows version": the policy that names the version Windows Update may install (TargetReleaseVersion). The name of the product
    /// is part of it. Windows 11 still calls itself "Windows 10" in the registry (ProductName), so it is told apart by the build number —
    /// until build 218 the policy asked for "Windows 10" on Windows 11 too.
    /// </summary>
    public static class WinVersionLock
    {
        private const string PolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
        private const string VersionKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

        public sealed record State(bool Blocked, string Version, string Product);

        /// <summary>The policy values from before the lock (null = the value did not exist).</summary>
        public sealed class Saved
        {
            public bool Any { get; set; }
            public int? Target { get; set; }
            public string? Info { get; set; }
            public string? Product { get; set; }
        }

        private static readonly UndoFile<Saved> Undo = new("windows-version-lock.json");

        internal static string ProductOf(int build) => build >= 22000 ? "Windows 11" : "Windows 10";

        /// <summary>"24H2"; before 20H2 Windows had only the number ("1909", "2004"). Empty when Windows says neither.</summary>
        internal static string VersionOf(string? displayVersion, string? releaseId)
            => !string.IsNullOrWhiteSpace(displayVersion) ? displayVersion.Trim() : (releaseId ?? "").Trim();

        /// <summary>The lock holds this version of this product. A policy without a product name counts too (allowed on Windows 10).</summary>
        internal static bool IsLocked(int? target, string? info, string? policyProduct, string version, string product)
            => target == 1 && version.Length > 0 && string.Equals(info, version, StringComparison.OrdinalIgnoreCase)
               && (string.IsNullOrWhiteSpace(policyProduct) || string.Equals(policyProduct, product, StringComparison.OrdinalIgnoreCase));

        /// <summary>The policy written by builds up to 218 on Windows 11: the right version, the wrong product.</summary>
        internal static bool IsOldMistake(int? target, string? info, string? policyProduct, string version, string product)
            => product == "Windows 11" && policyProduct == "Windows 10" && IsLocked(target, info, null, version, product);

        private static (string Version, string Product) ThisWindows()
        {
            using var k = Registry.LocalMachine.OpenSubKey(VersionKey);
            return (VersionOf(k?.GetValue("DisplayVersion") as string, k?.GetValue("ReleaseId") as string), ProductOf(Environment.OSVersion.Version.Build));
        }

        private static Saved ReadPolicy()
        {
            using var k = Registry.LocalMachine.OpenSubKey(PolicyKey);
            var s = new Saved { Target = k?.GetValue("TargetReleaseVersion") as int?, Info = k?.GetValue("TargetReleaseVersionInfo") as string, Product = k?.GetValue("ProductVersion") as string };
            s.Any = s.Target != null || s.Info != null || s.Product != null;
            return s;
        }

        public static State Read()
        {
            var (version, product) = ThisWindows();
            var p = ReadPolicy();
            if (IsOldMistake(p.Target, p.Info, p.Product, version, product))
            {
                try
                {
                    using var k = Registry.LocalMachine.OpenSubKey(PolicyKey, writable: true);
                    k?.SetValue("ProductVersion", product, RegistryValueKind.String);
                    p = ReadPolicy();
                    AppLogger.Info("WinVersionLock: the lock asked for Windows 10 on this Windows 11 — corrected to {0} {1}", product, version);
                    ToolActivityLog.Add("Windows version lock", $"corrected: {product} {version}", "ok");
                }
                catch (Exception ex) { AppLogger.Warning(ex, "WinVersionLock: correction"); }
            }
            return new State(IsLocked(p.Target, p.Info, p.Product, version, product), version, product);
        }

        /// <summary>Throws when Windows does not say its version or the policy cannot be written.</summary>
        public static void Lock()
        {
            var (version, product) = ThisWindows();
            if (version.Length == 0) throw new InvalidOperationException("Windows does not say its version");
            if (!Undo.Save(ReadPolicy())) throw new InvalidOperationException("the current values could not be saved");
            using var k = Registry.LocalMachine.CreateSubKey(PolicyKey, writable: true);
            k.SetValue("TargetReleaseVersion", 1, RegistryValueKind.DWord);
            k.SetValue("TargetReleaseVersionInfo", version, RegistryValueKind.String);
            k.SetValue("ProductVersion", product, RegistryValueKind.String);
        }

        /// <summary>Puts back what was there before the lock; nothing was there = the values are removed.</summary>
        public static void Unlock()
        {
            var before = Undo.Load();
            using var k = Registry.LocalMachine.CreateSubKey(PolicyKey, writable: true);
            Put(k, "TargetReleaseVersion", before.Target, RegistryValueKind.DWord);
            Put(k, "TargetReleaseVersionInfo", before.Info, RegistryValueKind.String);
            Put(k, "ProductVersion", before.Product, RegistryValueKind.String);
            Undo.Clear();
        }

        private static void Put(RegistryKey k, string name, object? value, RegistryValueKind kind)
        {
            if (value == null) k.DeleteValue(name, false); else k.SetValue(name, value, kind);
        }
    }
}
