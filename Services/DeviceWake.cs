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
                var psi = new ProcessStartInfo("powercfg.exe", args)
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
