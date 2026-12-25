using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SMDWin.Services
{
    /// <summary>
    /// The less common network settings: which adapter Windows prefers (interface metric), the hosts file, the proxy,
    /// the card's MAC address and encrypted DNS (DNS over HTTPS, Windows 11). The app runs as administrator.
    /// </summary>
    public static class NetAdvanced
    {
        private static (bool Ok, string Out) Run(string exe, string args, int timeoutMs = 20000)
        {
            try
            {
                var psi = new ProcessStartInfo(WinTool.Exe(exe), args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                using var p = Process.Start(psi)!;
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return (false, "timeout"); }
                return (p.ExitCode == 0, (o.Result + e.Result).Trim());
            }
            catch (Exception ex) { return (false, ex.Message); }
        }

        private static (bool Ok, string Out) Ps(string command) =>
            Run("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; " + command.Replace("\"", "\\\"") + "\"");

        private static string PsQ(string s) => "'" + s.Replace("'", "''") + "'";

        // ── which adapter Windows prefers ───────────────────────────────────────────────────────────────────────────

        public sealed record Metric(string Alias, int Value, bool Auto);

        /// <summary>The IPv4 metric of every adapter: the lowest is used first when several are connected.</summary>
        public static Task<List<Metric>> MetricsAsync() => Task.Run(() =>
        {
            var (ok, o) = Ps("Get-NetIPInterface -AddressFamily IPv4 | Where-Object { $_.InterfaceAlias -notlike 'Loopback*' } | ForEach-Object { $_.InterfaceAlias + '|' + $_.InterfaceMetric + '|' + $_.AutomaticMetric }");
            var list = new List<Metric>();
            if (!ok) return list;
            foreach (var line in o.Split('\n'))
            {
                var p = line.Trim().Split('|');
                if (p.Length == 3 && int.TryParse(p[1], out int m)) list.Add(new Metric(p[0], m, p[2].Trim().Equals("Enabled", StringComparison.OrdinalIgnoreCase)));
            }
            return list.OrderBy(m => m.Value).ToList();
        });

        /// <summary>Puts the adapters in this order: the first gets metric 10, the next 20 and so on.</summary>
        public static Task<string?> SetOrderAsync(IReadOnlyList<string> aliases) => Task.Run(() =>
        {
            var errors = new List<string>();
            for (int i = 0; i < aliases.Count; i++)
            {
                var (ok, o) = Ps($"Set-NetIPInterface -InterfaceAlias {PsQ(aliases[i])} -AddressFamily IPv4 -InterfaceMetric {(i + 1) * 10}");
                if (!ok) errors.Add(aliases[i] + ": " + o);
            }
            return errors.Count == 0 ? null : string.Join("\n", errors);
        });

        /// <summary>Lets Windows choose the order again (by link speed).</summary>
        public static Task<string?> AutoOrderAsync(IEnumerable<string> aliases) => Task.Run(() =>
        {
            var errors = new List<string>();
            foreach (var a in aliases)
            {
                var (ok, o) = Ps($"Set-NetIPInterface -InterfaceAlias {PsQ(a)} -AddressFamily IPv4 -AutomaticMetric Enabled");
                if (!ok) errors.Add(a + ": " + o);
            }
            return errors.Count == 0 ? (string?)null : string.Join("\n", errors);
        });

        // ── hosts ───────────────────────────────────────────────────────────────────────────────────────────────────

        public static string HostsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

        /// <summary>The active lines of the hosts file, and how many of them block a name (send it to 0.0.0.0 / 127.0.0.1).</summary>
        public static (int Entries, int Blocked) HostsCount()
        {
            try
            {
                int n = 0, b = 0;
                foreach (var raw in File.ReadLines(HostsPath))
                {
                    var l = raw.Trim();
                    if (l.Length == 0 || l.StartsWith('#')) continue;
                    var parts = Regex.Split(l, @"\s+");
                    if (parts.Length < 2 || parts[1].Equals("localhost", StringComparison.OrdinalIgnoreCase)) continue;
                    n++;
                    if (parts[0] is "0.0.0.0" or "127.0.0.1" or "::1" or "::") b++;
                }
                return (n, b);
            }
            catch { return (-1, 0); }
        }

        /// <summary>A copy of the hosts file next to the network backups, then Notepad on it.</summary>
        public static void EditHosts()
        {
            try
            {
                string dir = AppPaths.Data("NetworkBackups");
                Directory.CreateDirectory(dir);
                File.Copy(HostsPath, Path.Combine(dir, $"hosts-{DateTime.Now:yyyyMMdd-HHmmss}.txt"), true);
            }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
            Process.Start(new ProcessStartInfo(SMDWin.Services.WinTool.Exe("notepad.exe"), "\"" + HostsPath + "\"") { UseShellExecute = true });
        }

        // ── proxy ───────────────────────────────────────────────────────────────────────────────────────────────────

        private const string InetKey = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

        /// <summary>The proxy of this user (as set in Windows / the browsers): a server, a setup script, or none.</summary>
        public static string? Proxy()
        {
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(InetKey);
                if (k == null) return null;
                string? script = k.GetValue("AutoConfigURL") as string;
                if (!string.IsNullOrWhiteSpace(script)) return script;
                if (k.GetValue("ProxyEnable") is int on && on != 0) return k.GetValue("ProxyServer") as string ?? "?";
                return null;
            }
            catch { return null; }
        }

        /// <summary>Turns the proxy off (the old values are written to the log so they can be put back by hand).</summary>
        public static void ProxyOff()
        {
            using var k = Registry.CurrentUser.OpenSubKey(InetKey, true);
            if (k == null) return;
            AppLogger.Info("Proxy turned off. Was: ProxyEnable={0}, ProxyServer={1}, AutoConfigURL={2}", k.GetValue("ProxyEnable"), k.GetValue("ProxyServer"), k.GetValue("AutoConfigURL"));
            k.SetValue("ProxyEnable", 0, RegistryValueKind.DWord);
            if (k.GetValue("AutoConfigURL") != null) k.DeleteValue("AutoConfigURL", false);
            Run("netsh", "winhttp reset proxy");
        }

        // ── MAC address ─────────────────────────────────────────────────────────────────────────────────────────────

        private const string NetClass = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}";

        private static RegistryKey? CardKey(string adapterId, bool write)
        {
            using var cls = Registry.LocalMachine.OpenSubKey(NetClass);
            if (cls == null) return null;
            foreach (var name in cls.GetSubKeyNames())
            {
                if (!Regex.IsMatch(name, @"^\d{4}$")) continue;
                var k = cls.OpenSubKey(name, write);
                if (k?.GetValue("NetCfgInstanceId") is string id && id.Equals(adapterId, StringComparison.OrdinalIgnoreCase)) return k;
                k?.Dispose();
            }
            return null;
        }

        /// <summary>Whether the driver lets the address be changed, and the address set by hand (null = the card's own).</summary>
        public static (bool Supported, string? Custom) MacInfo(string adapterId)
        {
            try
            {
                using var k = CardKey(adapterId, false);
                if (k == null) return (false, null);
                using var ndi = k.OpenSubKey(@"Ndi\params\NetworkAddress");
                string? v = k.GetValue("NetworkAddress") as string;
                return (ndi != null, string.IsNullOrWhiteSpace(v) ? null : v);
            }
            catch { return (false, null); }
        }

        /// <summary>A random address marked as "set locally" (the second hex digit is 2, 6, A or E), as Windows itself makes them.</summary>
        public static string RandomMac()
        {
            var b = new byte[6];
            Random.Shared.NextBytes(b);
            b[0] = (byte)((b[0] & 0xF0) | 0x02);
            return string.Concat(b.Select(x => x.ToString("X2")));
        }

        /// <summary>Sets (or, with null, removes) the address and restarts the card so it takes it. Returns the error or null.</summary>
        public static Task<string?> SetMacAsync(string adapterId, string adapterName, string? mac) => Task.Run(() =>
        {
            try
            {
                using (var k = CardKey(adapterId, true))
                {
                    if (k == null) return "The card was not found in the registry.";
                    if (mac == null) k.DeleteValue("NetworkAddress", false);
                    else k.SetValue("NetworkAddress", mac.Replace(":", "").Replace("-", "").ToUpperInvariant(), RegistryValueKind.String);
                }
                string n = "\"" + adapterName.Replace("\"", "") + "\"";
                Run("netsh", $"interface set interface name={n} admin=disabled");
                System.Threading.Thread.Sleep(1500);
                var (ok, o) = Run("netsh", $"interface set interface name={n} admin=enabled");
                return ok ? null : o;
            }
            catch (Exception ex) { return ex.Message; }
        });

        // ── full reset ──────────────────────────────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Winsock, the TCP/IP settings, the DNS cache and the system proxy back to the Windows defaults (the "Network reset"
        /// of Windows, without removing the adapters). Needs a restart. Returns the error, or null.
        /// </summary>
        public static Task<string?> FullResetAsync() => Task.Run(() =>
        {
            var errors = new List<string>();
            foreach (var (exe, args) in new[] { ("netsh", "winsock reset"), ("netsh", "int ip reset"), ("netsh", "int ipv6 reset"), ("netsh", "winhttp reset proxy"), ("ipconfig", "/flushdns") })
            {
                var (ok, o) = Run(exe, args, 60000);
                if (!ok && o.Length > 0 && !o.Contains("restart", StringComparison.OrdinalIgnoreCase)) errors.Add(args + ": " + o);
            }
            return errors.Count == 0 ? (string?)null : string.Join("\n", errors);
        });

        // ── encrypted DNS ───────────────────────────────────────────────────────────────────────────────────────────

        /// <summary>Encrypted DNS exists from Windows 11 (build 22000).</summary>
        public static bool DohAvailable => Environment.OSVersion.Version.Build >= 22000;

        /// <summary>Whether Windows uses DNS over HTTPS for this server by itself.</summary>
        public static Task<bool> DohOnAsync(string server) => Task.Run(() =>
        {
            var (ok, o) = Run("netsh", $"dns show encryption server={server}");
            return ok && Regex.IsMatch(o, @"Auto-?upgrade\s*:\s*yes", RegexOptions.IgnoreCase);
        });

        /// <summary>Turns DNS over HTTPS on (or off) for these servers.</summary>
        public static Task<string?> SetDohAsync(IEnumerable<string> servers, string template, bool on) => Task.Run(() =>
        {
            var errors = new List<string>();
            foreach (var s in servers)
            {
                var (exists, _) = Run("netsh", $"dns show encryption server={s}");
                var (ok, o) = exists
                    ? Run("netsh", $"dns set encryption server={s} dohtemplate={template} autoupgrade={(on ? "yes" : "no")} udpfallback=no")
                    : on ? Run("netsh", $"dns add encryption server={s} dohtemplate={template} autoupgrade=yes udpfallback=no") : (true, "");
                if (!ok) errors.Add(s + ": " + o);
            }
            Run("ipconfig", "/flushdns");
            return errors.Count == 0 ? (string?)null : string.Join("\n", errors);
        });
    }
}
