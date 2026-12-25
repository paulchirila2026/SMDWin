using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SMDWin.Services
{
    /// <summary>The IPv4 settings of one network adapter, as read from Windows or as they should become.</summary>
    public sealed class NetAdapterConfig
    {
        public string Id { get; set; } = "";          // the adapter's GUID ({…}), the same across restarts
        public string Name { get; set; } = "";        // the name Windows shows ("Ethernet", "Wi-Fi")
        public string Description { get; set; } = ""; // the card ("Intel(R) Ethernet Connection I219-LM")
        public string Mac { get; set; } = "";
        public bool IsWifi { get; set; }
        public bool IsVirtual { get; set; }
        public bool Up { get; set; }
        public long SpeedBps { get; set; }
        public bool Dhcp { get; set; } = true;
        public string Ip { get; set; } = "";
        public int Prefix { get; set; } = 24;
        public string Gateway { get; set; } = "";
        public bool DnsAuto { get; set; } = true;
        public List<string> Dns { get; set; } = new();
        public bool Ipv6 { get; set; }

        public NetAdapterConfig Clone()
        {
            var c = (NetAdapterConfig)MemberwiseClone();
            c.Dns = new List<string>(Dns);
            return c;
        }

        /// <summary>The same settings (what Apply would change): address mode, address, mask, gateway and DNS.</summary>
        public bool SameSettings(NetAdapterConfig o) =>
            Dhcp == o.Dhcp && DnsAuto == o.DnsAuto
            && (Dhcp || (Ip == o.Ip && Prefix == o.Prefix && Gateway == o.Gateway))
            && (DnsAuto || Dns.SequenceEqual(o.Dns));
    }

    /// <summary>A saved copy of every adapter's settings.</summary>
    public sealed class NetBackup
    {
        public string Name { get; set; } = "";
        public bool Auto { get; set; }
        public DateTime When { get; set; } = DateTime.Now;
        public List<NetAdapterConfig> Adapters { get; set; } = new();
        public string File { get; set; } = "";
    }

    /// <summary>A ready-made DNS choice.</summary>
    public sealed record DnsPreset(string Name, string Note, string Primary, string Secondary, bool Family, string? DohTemplate);

    /// <summary>
    /// Reads and changes the IPv4 settings of the network adapters (address, mask, gateway, DNS), keeps backups of them and
    /// checks that a connection works after a change. Changes go through netsh (the app runs as administrator).
    /// </summary>
    public static class NetConfigService
    {
        /// <summary>The DNS choices on the page. The addresses are the providers' published ones.</summary>
        public static readonly DnsPreset[] Presets =
        {
            new("Cloudflare",              "fastest in most places",            "1.1.1.1",        "1.0.0.1",          false, "https://cloudflare-dns.com/dns-query"),
            new("Google",                  "",                                  "8.8.8.8",        "8.8.4.4",          false, "https://dns.google/dns-query"),
            new("Quad9",                   "blocks dangerous sites",            "9.9.9.9",        "149.112.112.112",  false, "https://dns.quad9.net/dns-query"),
            new("OpenDNS",                 "",                                  "208.67.222.222", "208.67.220.220",   false, null),
            new("AdGuard",                 "no ads",                            "94.140.14.14",   "94.140.15.15",     false, "https://dns.adguard-dns.com/dns-query"),
            new("Cloudflare — no malware", "",                                  "1.1.1.2",        "1.0.0.2",          true,  "https://security.cloudflare-dns.com/dns-query"),
            new("Cloudflare — family",     "malware + adult content",           "1.1.1.3",        "1.0.0.3",          true,  "https://family.cloudflare-dns.com/dns-query"),
            new("OpenDNS FamilyShield",    "",                                  "208.67.222.123", "208.67.220.123",   true,  null),
            new("AdGuard Family",          "ads + adult content + safe search", "94.140.14.15",   "94.140.15.16",     true,  "https://family.adguard-dns.com/dns-query"),
            new("CleanBrowsing Family",    "the strictest",                     "185.228.168.168","185.228.169.168",  true,  "https://doh.cleanbrowsing.org/doh/family-filter/"),
        };

        // ── reading ─────────────────────────────────────────────────────────────────────────────────────────────────

        /// <summary>The physical adapters (cable, Wi-Fi) and VPN tunnels with an IPv4 address; loopback and hidden ones are left out.</summary>
        public static List<NetAdapterConfig> ReadAll()
        {
            var list = new List<NetAdapterConfig>();
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                try
                {
                    if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                    if (!ni.Supports(NetworkInterfaceComponent.IPv4)) continue;
                    string desc = ni.Description ?? "";
                    bool virt = Has(desc, "Hyper-V|VirtualBox|VMware|Virtual Adapter|WAN Miniport|Kernel Debug|Npcap|Loopback|Bluetooth");
                    bool vpn = Has(desc, "WireGuard|OpenVPN|TAP-Windows|Wintun|Tailscale|ZeroTier|Cisco AnyConnect|Fortinet|NordLynx");
                    if (virt && !vpn) continue;
                    var ipp = ni.GetIPProperties();
                    var v4 = ipp.GetIPv4Properties();
                    var addr = ipp.UnicastAddresses.FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                    var c = new NetAdapterConfig
                    {
                        Id = ni.Id, Name = ni.Name, Description = desc,
                        Mac = FormatMac(ni.GetPhysicalAddress()),
                        IsWifi = ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211,
                        IsVirtual = vpn,
                        Up = ni.OperationalStatus == OperationalStatus.Up,
                        SpeedBps = ni.OperationalStatus == OperationalStatus.Up ? ni.Speed : 0,
                        Dhcp = v4?.IsDhcpEnabled ?? true,
                        Ip = addr?.Address.ToString() ?? "",
                        Prefix = addr?.PrefixLength ?? 24,
                        Gateway = ipp.GatewayAddresses.Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)?.ToString() ?? "",
                        Dns = ipp.DnsAddresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList(),
                        Ipv6 = ni.Supports(NetworkInterfaceComponent.IPv6) && ipp.UnicastAddresses.Any(a => a.Address.AddressFamily == AddressFamily.InterNetworkV6 && !a.Address.IsIPv6LinkLocal),
                    };
                    c.DnsAuto = !DnsSetByHand(ni.Id);
                    if (c.Prefix <= 0 || c.Prefix > 32) c.Prefix = 24;
                    list.Add(c);
                }
                catch (Exception ex) { AppLogger.Swallowed(ex); }
            }
            // cable first, then Wi-Fi, then the tunnels; connected before disconnected
            return list.OrderBy(a => a.IsVirtual ? 2 : a.IsWifi ? 1 : 0).ThenBy(a => a.Up ? 0 : 1).ThenBy(a => a.Name).ToList();
        }

        private static bool Has(string s, string pattern) => System.Text.RegularExpressions.Regex.IsMatch(s, pattern, System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static string FormatMac(PhysicalAddress? pa)
        {
            var b = pa?.GetAddressBytes() ?? Array.Empty<byte>();
            return b.Length == 0 ? "" : string.Join(":", b.Select(x => x.ToString("X2")));
        }

        /// <summary>DNS servers typed by hand are kept in the adapter's NameServer value; from the router, it is empty.</summary>
        private static bool DnsSetByHand(string id)
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id);
                return !string.IsNullOrWhiteSpace(k?.GetValue("NameServer") as string);
            }
            catch { return false; }
        }

        public static string MaskOf(int prefix)
        {
            uint m = prefix <= 0 ? 0 : uint.MaxValue << (32 - Math.Clamp(prefix, 1, 32));
            return $"{m >> 24 & 255}.{m >> 16 & 255}.{m >> 8 & 255}.{m & 255}";
        }

        public static bool IsIPv4(string s) => IPAddress.TryParse(s.Trim(), out var a) && a.AddressFamily == AddressFamily.InterNetwork && s.Count(c => c == '.') == 3;

        private static uint ToUInt(IPAddress a) { var b = a.GetAddressBytes(); return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        private static IPAddress FromUInt(uint v) => new(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });

        /// <summary>The address and the gateway are in the same network (for this mask), and the address is a usable one.</summary>
        public static string? CheckAddress(string ip, int prefix, string gateway)
        {
            if (!IsIPv4(ip)) return "Not a valid address (four numbers from 0 to 255, with dots).";
            if (gateway.Length > 0 && !IsIPv4(gateway)) return "The gateway is not a valid address.";
            uint mask = prefix <= 0 ? 0 : uint.MaxValue << (32 - prefix);
            uint a = ToUInt(IPAddress.Parse(ip));
            if ((a & ~mask) == 0 || (a & ~mask) == ~mask) return "This address names the whole network or all of it at once — choose another.";
            if (gateway.Length > 0 && (a & mask) != (ToUInt(IPAddress.Parse(gateway)) & mask)) return "The address and the router are not in the same network.";
            if (gateway.Length > 0 && ip == gateway) return "This is the router's address.";
            return null;
        }

        // ── is an address free ──────────────────────────────────────────────────────────────────────────────────────

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int SendARP(uint destIp, uint srcIp, byte[] macAddr, ref uint physAddrLen);

        /// <summary>True when no device in the local network answers for this address (ARP, then a ping).</summary>
        public static async Task<bool> IsAddressFreeAsync(string ip, CancellationToken ct = default)
        {
            if (!IPAddress.TryParse(ip, out var a)) return false;
            bool answered = await Task.Run(() =>
            {
                try
                {
                    var mac = new byte[6]; uint len = 6;
                    return SendARP(BitConverter.ToUInt32(a.GetAddressBytes(), 0), 0, mac, ref len) == 0 && len > 0;
                }
                catch { return false; }
            }, ct);
            if (answered) return false;
            try { using var p = new Ping(); var r = await p.SendPingAsync(a, 600); return r.Status != IPStatus.Success; }
            catch { return true; }
        }

        /// <summary>
        /// A free address in the adapter's network. The high addresses (.200 to .250) are tried first: routers usually give out
        /// the lower ones automatically, so an address up there is less likely to be handed to another device later.
        /// </summary>
        public static async Task<string?> FindFreeAddressAsync(string currentIp, int prefix, string gateway, CancellationToken ct = default)
        {
            if (!IsIPv4(currentIp) || prefix < 16 || prefix > 30) return null;
            uint mask = uint.MaxValue << (32 - prefix);
            uint net = ToUInt(IPAddress.Parse(currentIp)) & mask, last = net | ~mask;
            var tries = new List<uint>();
            for (uint v = Math.Min(last - 5, net + 250); v > net + 1 && tries.Count < 40; v--) tries.Add(v);
            foreach (var v in tries)
            {
                ct.ThrowIfCancellationRequested();
                string s = FromUInt(v).ToString();
                if (s == gateway || s == currentIp) continue;
                if (await IsAddressFreeAsync(s, ct)) return s;
            }
            return null;
        }

        // ── changing ────────────────────────────────────────────────────────────────────────────────────────────────

        private static (bool Ok, string Output) Netsh(string args)
        {
            try
            {
                var psi = new ProcessStartInfo(SMDWin.Services.WinTool.Exe("netsh"), args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                using var p = Process.Start(psi)!;
                string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                if (!p.WaitForExit(20000)) { try { p.Kill(); } catch { } return (false, "netsh did not answer"); }
                return (p.ExitCode == 0, o.Trim());
            }
            catch (Exception ex) { return (false, ex.Message); }
        }

        private static string Q(string name) => "\"" + name.Replace("\"", "") + "\"";

        /// <summary>Applies the address and DNS settings of one adapter. Returns the error, or null when everything went through.</summary>
        public static Task<string?> ApplyAsync(NetAdapterConfig want) => Task.Run(() =>
        {
            var errors = new List<string>();
            void Run(string args) { var (ok, o) = Netsh(args); if (!ok && o.Length > 0) errors.Add(o); }
            string n = Q(want.Name);
            if (want.Dhcp) Run($"interface ipv4 set address name={n} source=dhcp");
            else
            {
                string gw = IsIPv4(want.Gateway) ? " " + want.Gateway + " 1" : " none";
                Run($"interface ipv4 set address name={n} static {want.Ip} {MaskOf(want.Prefix)}{gw}");
            }
            if (want.DnsAuto) Run($"interface ipv4 set dnsservers name={n} source=dhcp");
            else
            {
                var dns = want.Dns.Where(IsIPv4).ToList();
                if (dns.Count == 0) Run($"interface ipv4 set dnsservers name={n} source=dhcp");
                else
                {
                    Run($"interface ipv4 set dnsservers name={n} static {dns[0]} primary validate=no");
                    for (int i = 1; i < dns.Count; i++) Run($"interface ipv4 add dnsservers name={n} {dns[i]} index={i + 1} validate=no");
                }
            }
            Netsh("interface ip delete arpcache");
            try { Process.Start(new ProcessStartInfo(SMDWin.Services.WinTool.Exe("ipconfig"), "/flushdns") { CreateNoWindow = true, UseShellExecute = false })?.WaitForExit(5000); } catch { }
            return errors.Count == 0 ? null : string.Join("\n", errors.Distinct());
        });

        // ── checking a connection ───────────────────────────────────────────────────────────────────────────────────

        public sealed record CheckResult(bool? Router, bool? Names, bool? Internet);

        /// <summary>After a change: does the router answer, are names found, does the internet answer.</summary>
        public static async Task<CheckResult> CheckConnectionAsync(string gateway)
        {
            async Task<bool> PingOk(string host)
            {
                for (int i = 0; i < 2; i++)
                {
                    try { using var p = new Ping(); var r = await p.SendPingAsync(host, 1500); if (r.Status == IPStatus.Success) return true; } catch { }
                }
                return false;
            }
            bool? router = IsIPv4(gateway) ? await PingOk(gateway) : null;
            bool names;
            try
            {
                var t = Dns.GetHostAddressesAsync("www.microsoft.com");
                _ = t.ContinueWith(x => { _ = x.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                names = await Task.WhenAny(t, Task.Delay(4000)) == t && t.Result.Length > 0;
            }
            catch { names = false; }
            bool internet = await PingOk("1.1.1.1") || await PingOk("8.8.8.8");
            return new CheckResult(router, names, internet);
        }

        /// <summary>How long a DNS server takes to answer one question (a plain UDP query), in ms; -1 when it does not answer.</summary>
        public static async Task<int> MeasureDnsAsync(string server, int timeoutMs = 1500)
        {
            if (!IPAddress.TryParse(server, out var ip)) return -1;
            var q = BuildQuery("www.example.com");
            int best = -1;
            for (int i = 0; i < 2; i++)
            {
                try
                {
                    using var udp = new UdpClient(ip.AddressFamily);
                    udp.Connect(ip, 53);
                    var sw = Stopwatch.StartNew();
                    await udp.SendAsync(q, q.Length);
                    var rx = udp.ReceiveAsync();
                    if (await Task.WhenAny(rx, Task.Delay(timeoutMs)) != rx) continue;
                    var resp = rx.Result.Buffer;
                    if (resp.Length < 12 || resp[0] != q[0] || resp[1] != q[1]) continue;
                    int ms = (int)Math.Max(1, sw.ElapsedMilliseconds);
                    best = best < 0 ? ms : Math.Min(best, ms);
                }
                catch { }
            }
            return best;
        }

        private static byte[] BuildQuery(string name)
        {
            var b = new List<byte>();
            var id = (ushort)Random.Shared.Next(1, 65535);
            b.AddRange(new byte[] { (byte)(id >> 8), (byte)id, 0x01, 0x00, 0, 1, 0, 0, 0, 0, 0, 0 });
            foreach (var part in name.Split('.')) { b.Add((byte)part.Length); b.AddRange(Encoding.ASCII.GetBytes(part)); }
            b.AddRange(new byte[] { 0, 0, 1, 0, 1 });
            return b.ToArray();
        }

        // ── backups ─────────────────────────────────────────────────────────────────────────────────────────────────

        private static string BackupDir => AppPaths.Data("NetworkBackups");
        private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        public static NetBackup Save(string name, bool auto, List<NetAdapterConfig>? adapters = null)
        {
            var b = new NetBackup { Name = name, Auto = auto, When = DateTime.Now, Adapters = (adapters ?? ReadAll()).Select(a => a.Clone()).ToList() };
            Directory.CreateDirectory(BackupDir);
            b.File = Path.Combine(BackupDir, $"{b.When:yyyyMMdd-HHmmss}{(auto ? "-auto" : "")}.json");
            SafeFile.WriteAllText(b.File, JsonSerializer.Serialize(b, Json), durable: true);
            Prune();
            return b;
        }

        /// <summary>The backups, newest first.</summary>
        public static List<NetBackup> Backups()
        {
            var list = new List<NetBackup>();
            try
            {
                if (!Directory.Exists(BackupDir)) return list;
                foreach (var f in Directory.GetFiles(BackupDir, "*.json"))
                {
                    try { var b = JsonSerializer.Deserialize<NetBackup>(File.ReadAllText(f)); if (b != null) { b.File = f; list.Add(b); } }
                    catch (Exception ex) { AppLogger.Swallowed(ex); }
                }
            }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
            return list.OrderByDescending(b => b.When).ToList();
        }

        /// <summary>At most 20 automatic backups are kept; the named ones stay until deleted.</summary>
        private static void Prune()
        {
            foreach (var b in Backups().Where(b => b.Auto).Skip(20))
                try { File.Delete(b.File); } catch (Exception ex) { AppLogger.Swallowed(ex); }
        }

        public static void Delete(NetBackup b) { try { File.Delete(b.File); } catch (Exception ex) { AppLogger.Swallowed(ex); } }

        public static void Export(NetBackup b, string path) => File.WriteAllText(path, JsonSerializer.Serialize(b, Json));

        public static NetBackup? Import(string path)
        {
            var b = JsonSerializer.Deserialize<NetBackup>(File.ReadAllText(path));
            if (b == null || b.Adapters.Count == 0) return null;
            b.Auto = false;
            Directory.CreateDirectory(BackupDir);
            b.File = Path.Combine(BackupDir, $"{DateTime.Now:yyyyMMdd-HHmmss}-import.json");
            SafeFile.WriteAllText(b.File, JsonSerializer.Serialize(b, Json), durable: true);
            return b;
        }

        /// <summary>
        /// Puts back the settings of a backup on the adapters that are still in this computer (matched by their id, or by name
        /// for a backup from another computer). Returns how many adapters were restored and the errors.
        /// </summary>
        public static async Task<(int Count, string? Error)> RestoreAsync(NetBackup b)
        {
            var now = ReadAll();
            int n = 0; var errors = new List<string>();
            foreach (var saved in b.Adapters)
            {
                var here = now.FirstOrDefault(a => a.Id == saved.Id) ?? now.FirstOrDefault(a => a.Name == saved.Name);
                if (here == null || here.SameSettings(saved)) continue;
                var want = saved.Clone(); want.Name = here.Name; want.Id = here.Id;
                var err = await ApplyAsync(want);
                if (err != null) errors.Add(here.Name + ": " + err); else n++;
            }
            return (n, errors.Count == 0 ? null : string.Join("\n", errors));
        }
    }
}
