using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace SMDWin.Services
{
    /// <summary>
    /// Which devices may wake the PC from sleep (powercfg), and turning that on or off per device. Windows keeps this in each
    /// device's Power tab; here it is one list, the usual cause of a laptop that wakes up by itself in a bag.
    /// </summary>
    public static class DeviceWake
    {
        private static HashSet<string> _armed = new(StringComparer.OrdinalIgnoreCase);
        private static HashSet<string> _programmable = new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _readUtc = DateTime.MinValue;

        public static bool Loaded => _readUtc != DateTime.MinValue;

        /// <summary>Reads both lists (a few hundred ms); again only after 30 s unless forced.</summary>
        public static async Task RefreshAsync(bool force = false)
        {
            if (!force && DateTime.UtcNow - _readUtc < TimeSpan.FromSeconds(30)) return;
            var armed = await QueryAsync("wake_armed").ConfigureAwait(false);
            var prog = await QueryAsync("wake_programmable").ConfigureAwait(false);
            _armed = armed; _programmable = prog; _readUtc = DateTime.UtcNow;
        }

        /// <summary>The device can be allowed to wake the PC (it is in Windows' list of devices that support it).</summary>
        public static bool CanWake(string name) => _programmable.Contains(name.Trim());
        /// <summary>The device is allowed to wake the PC now.</summary>
        public static bool WakeArmed(string name) => _armed.Contains(name.Trim());
        public static int ArmedCount => _armed.Count;

        /// <summary>Allows or forbids the device to wake the PC. true when Windows accepted it.</summary>
        public static async Task<bool> SetAsync(string name, bool enable)
        {
            var (exit, output) = await RunAsync($"{(enable ? "-deviceenablewake" : "-devicedisablewake")} \"{name.Trim().Replace("\"", "")}\"").ConfigureAwait(false);
            AppLogger.Info("DeviceWake: {0} wake for \"{1}\" → exit {2} {3}", enable ? "enable" : "disable", name, exit, output.Trim());
            ToolActivityLog.Add("Drivers", $"{(enable ? "Can wake the PC" : "Cannot wake the PC")}: {name}", exit == 0 ? "ok" : "warn");
            await RefreshAsync(force: true).ConfigureAwait(false);
            return exit == 0;
        }

        // ── "Allow the computer to turn off this device to save power" (Power tab in Device Manager) ─────────────
        private static Dictionary<string, bool>? _powerSave;

        /// <summary>Reads, for every device that has the option, whether Windows may turn it off to save power (root\WMI).</summary>
        public static Task RefreshPowerSaveAsync() => Task.Run(() =>
        {
            var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var s = WmiHelper.Searcher(@"root\WMI", "SELECT InstanceName, Enable FROM MSPower_DeviceEnable", TimeSpan.FromSeconds(5));
                using var res = s.Get();
                foreach (System.Management.ManagementObject o in res)
                    using (o)
                    {
                        string inst = o["InstanceName"] as string ?? "";
                        int cut = inst.LastIndexOf('_');
                        if (cut > 0) inst = inst[..cut];   // "PCI\VEN_8086&...\3&11583659&0&E0_0" → device instance ID
                        if (o["Enable"] is bool en) map[inst] = en;
                    }
            }
            catch (Exception ex) { AppLogger.Debug($"DeviceWake power save: {ex.Message}"); }
            _powerSave = map;
        });

        /// <summary>null = the device has no such option (or it could not be read).</summary>
        public static bool? PowerSaveAllowed(string deviceId)
            => _powerSave != null && !string.IsNullOrEmpty(deviceId) && _powerSave.TryGetValue(deviceId, out bool v) ? v : null;

        public static async Task<bool> SetPowerSaveAsync(string deviceId, bool allow)
        {
            bool ok = await Task.Run(() =>
            {
                try
                {
                    using var s = WmiHelper.Searcher(@"root\WMI", "SELECT * FROM MSPower_DeviceEnable", TimeSpan.FromSeconds(5));
                    using var res = s.Get();
                    foreach (System.Management.ManagementObject o in res)
                        using (o)
                        {
                            string inst = o["InstanceName"] as string ?? "";
                            if (!inst.StartsWith(deviceId + "_", StringComparison.OrdinalIgnoreCase)) continue;
                            o["Enable"] = allow;
                            o.Put();
                            return true;
                        }
                }
                catch (Exception ex) { AppLogger.Warning(ex, "DeviceWake.SetPowerSave"); }
                return false;
            }).ConfigureAwait(false);
            ToolActivityLog.Add("Drivers", $"{(allow ? "Windows may turn off" : "Windows may not turn off")}: {deviceId}", ok ? "ok" : "warn");
            await RefreshPowerSaveAsync().ConfigureAwait(false);
            return ok;
        }

        // ── "Only allow a magic packet to wake the computer" (network adapters, Device Manager → Power Management) ──
        private static Dictionary<string, bool>? _magicOnly;

        /// <summary>S172: reads, for every network adapter that has the option, whether only a magic packet may wake the PC.</summary>
        public static Task RefreshMagicPacketAsync() => Task.Run(() =>
        {
            var map = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var s = WmiHelper.Searcher(@"root\WMI", "SELECT InstanceName, EnableWakeOnMagicPacketOnly FROM MSNdis_DeviceWakeOnMagicPacketOnly", TimeSpan.FromSeconds(5));
                using var res = s.Get();
                foreach (System.Management.ManagementObject o in res)
                    using (o)
                    {
                        string inst = o["InstanceName"] as string ?? "";
                        int cut = inst.LastIndexOf('_');
                        if (cut > 0) inst = inst[..cut];
                        if (o["EnableWakeOnMagicPacketOnly"] is bool en) map[inst] = en;
                    }
            }
            catch (Exception ex) { AppLogger.Debug($"DeviceWake magic packet: {ex.Message}"); }
            _magicOnly = map;
        });

        /// <summary>null = the adapter has no such option (or it could not be read).</summary>
        public static bool? MagicPacketOnly(string deviceId)
            => _magicOnly != null && !string.IsNullOrEmpty(deviceId) && _magicOnly.TryGetValue(deviceId, out bool v) ? v : null;

        public static async Task<bool> SetMagicPacketOnlyAsync(string deviceId, bool only)
        {
            bool ok = await Task.Run(() =>
            {
                try
                {
                    using var s = WmiHelper.Searcher(@"root\WMI", "SELECT * FROM MSNdis_DeviceWakeOnMagicPacketOnly", TimeSpan.FromSeconds(5));
                    using var res = s.Get();
                    foreach (System.Management.ManagementObject o in res)
                        using (o)
                        {
                            string inst = o["InstanceName"] as string ?? "";
                            if (!inst.StartsWith(deviceId + "_", StringComparison.OrdinalIgnoreCase)) continue;
                            o["EnableWakeOnMagicPacketOnly"] = only;
                            o.Put();
                            return true;
                        }
                }
                catch (Exception ex) { AppLogger.Warning(ex, "DeviceWake.SetMagicPacketOnly"); }
                return false;
            }).ConfigureAwait(false);
            ToolActivityLog.Add("Drivers", $"{(only ? "Only a magic packet wakes the PC" : "Any network activity may wake the PC")}: {deviceId}", ok ? "ok" : "warn");
            await RefreshMagicPacketAsync().ConfigureAwait(false);
            return ok;
        }

        private static async Task<HashSet<string>> QueryAsync(string what)
        {
            var (exit, output) = await RunAsync($"-devicequery {what}").ConfigureAwait(false);
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (exit != 0) return set;
            foreach (string line in output.Split('\n').Select(l => l.Trim()))
                if (line.Length > 0 && !line.Equals("NONE", StringComparison.OrdinalIgnoreCase)) set.Add(line);
            return set;
        }

        private static async Task<(int Exit, string Output)> RunAsync(string args)
        {
            try
            {
                var psi = new ProcessStartInfo(SMDWin.Services.WinTool.Exe("powercfg.exe"), args)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                using var p = Process.Start(psi);
                if (p == null) return (-1, "");
                var o = p.StandardOutput.ReadToEndAsync();
                var e = p.StandardError.ReadToEndAsync();
                var done = p.WaitForExitAsync();
                if (await Task.WhenAny(done, Task.Delay(10_000)).ConfigureAwait(false) != done)
                {
                    try { p.Kill(true); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                    return (-1, "timeout");
                }
                return (p.ExitCode, (await o.ConfigureAwait(false)) + (await e.ConfigureAwait(false)));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "DeviceWake"); return (-1, ex.Message); }
        }
    }
}
