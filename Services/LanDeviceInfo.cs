using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SMDWin.Services
{
    /// <summary>The kinds of device the LAN scan can tell apart (shown as a word in the Type column).</summary>
    public enum LanDeviceKind { Router, ThisPc, Computer, Phone, Printer, Camera, Tv, Console, NetworkDevice, SmartDevice, Apple, Pos, Unknown }

    /// <summary>
    /// Guesses what a device on the local network is from the maker of its network card (the first half of the MAC), its
    /// name and whether it is the gateway. Only a guess: shown as "probably", never used for decisions.
    /// </summary>
    public static class LanDeviceInfo
    {
        private static bool Any(string s, params string[] words) => words.Any(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));

        public static LanDeviceKind Guess(string? vendor, string? hostname, bool isRouter, bool isThisPc)
        {
            if (isThisPc) return LanDeviceKind.ThisPc;
            if (isRouter) return LanDeviceKind.Router;
            string v = vendor ?? "", h = hostname ?? "";
            string both = v + " " + h;
            if (Any(both, "printer", "laserjet", "officejet", "deskjet", "epson", "canon", "brother", "kyocera", "lexmark", "ricoh", "xerox", "konica", "npi", "prn"))
                return LanDeviceKind.Printer;
            if (Any(v, "datecs", "tremol", "daisy tech", "ingenico", "verifone", "pax technology"))
                return LanDeviceKind.Pos;
            if (Any(both, "hikvision", "dahua", "ezviz", "reolink", "axis comm", "uniview", "imou", "ipcam", "-cam", "nvr", "dvr", "camera"))
                return LanDeviceKind.Camera;
            if (Any(both, "xbox", "playstation", "nintendo", "sony interactive"))
                return LanDeviceKind.Console;
            if (Any(h, "iphone", "ipad", "android", "galaxy", "redmi", "pixel", "phone"))
                return LanDeviceKind.Phone;
            if (Any(both, "tv", "bravia", "roku", "chromecast", "fire-tv", "firetv", "webos", "tizen", "hisense", "tcl", "vestel"))
                return LanDeviceKind.Tv;
            if (Any(both, "espressif", "tuya", "shelly", "sonoff", "raspberry", "broadlink", "philips lighting", "signify"))
                return LanDeviceKind.SmartDevice;
            if (Any(h, "desktop-", "laptop-", "-pc", "pc-", "macbook", "imac", "workstation"))
                return LanDeviceKind.Computer;
            if (Any(v, "xiaomi", "huawei", "oppo", "oneplus", "motorola", "realme", "vivo", "honor", "samsung electronics", "lg electronics mobile", "zte"))
                return LanDeviceKind.Phone;
            if (Any(v, "apple"))
                return LanDeviceKind.Apple;
            if (Any(v, "tp-link", "tplink", "netgear", "ubiquiti", "mikrotik", "d-link", "zyxel", "tenda", "mercusys", "cisco", "aruba", "ruckus", "huawei technologies"))
                return LanDeviceKind.NetworkDevice;
            if (Any(v, "intel", "realtek", "dell", "lenovo", "asustek", "micro-star", "msi", "gigabyte", "acer", "azurewave", "liteon", "hon hai", "hewlett", "microsoft", "giga-byte", "elitegroup", "qualcomm atheros", "killer"))
                return LanDeviceKind.Computer;
            return LanDeviceKind.Unknown;
        }
    }

    /// <summary>
    /// A closer look at what a device is from the services it answers on: 554 (video stream) = camera, 9100 / 631 / 515 =
    /// printer. A short TCP connect to each port (no data sent), done after the scan only for devices still unclear.
    /// </summary>
    public static class LanDeviceProbe
    {
        public static async System.Threading.Tasks.Task<LanDeviceKind?> RefineAsync(string ip, System.Threading.CancellationToken ct)
        {
            async System.Threading.Tasks.Task<bool> Open(int port)
            {
                try
                {
                    using var tcp = new System.Net.Sockets.TcpClient();
                    var conn = tcp.ConnectAsync(ip, port, ct).AsTask();
                    return await System.Threading.Tasks.Task.WhenAny(conn, System.Threading.Tasks.Task.Delay(400, ct)).ConfigureAwait(false) == conn && conn.IsCompletedSuccessfully;
                }
                catch (Exception ex) when (ex is System.Net.Sockets.SocketException or OperationCanceledException or ObjectDisposedException) { return false; }
            }
            var cam = Open(554); var p9100 = Open(9100); var ipp = Open(631); var lpd = Open(515);
            await System.Threading.Tasks.Task.WhenAll(cam, p9100, ipp, lpd).ConfigureAwait(false);
            if (cam.Result) return LanDeviceKind.Camera;
            if (p9100.Result || ipp.Result || lpd.Result) return LanDeviceKind.Printer;
            return null;
        }
    }

    /// <summary>
    /// The devices seen in the previous LAN scan of each network (by the router's MAC), so a new device can be marked.
    /// A small JSON file in the app's data folder; nothing leaves the PC.
    /// </summary>
    public static class LanKnownDevices
    {
        private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SMDWin", "lan-known.json");

        /// <summary>The device keys from the previous scan of this network; null when the network was never scanned.</summary>
        public static HashSet<string>? Previous(string networkKey)
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                var all = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(FilePath));
                return all != null && all.TryGetValue(networkKey, out var l) ? new HashSet<string>(l, StringComparer.OrdinalIgnoreCase) : null;
            }
            catch (Exception ex) { AppLogger.Debug($"LanKnownDevices read: {ex.Message}"); return null; }
        }

        public static void Save(string networkKey, IEnumerable<string> deviceKeys)
        {
            try
            {
                Dictionary<string, List<string>> all = new();
                if (File.Exists(FilePath))
                    all = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(FilePath)) ?? new();
                all[networkKey] = deviceKeys.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (all.Count > 30) all.Remove(all.Keys.First());   // a few networks are enough
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(all));
            }
            catch (Exception ex) { AppLogger.Debug($"LanKnownDevices save: {ex.Message}"); }
        }

        /// <summary>A device is known by its MAC; without one (rare), by its address.</summary>
        public static string KeyOf(string ip, string mac) => mac is { Length: > 2 } && mac != "—" ? mac : "ip:" + ip;
    }
}
