using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Microsoft.Win32;

namespace SMDWin.Services
{
    /// <summary>
    /// What the hardware error events of Windows (WHEA-Logger) say: which part reported them, which PCI Express port and the device behind it.
    /// A count alone ("83 events", the ASUS X541UAK of 23.12) does not tell what to look at.
    /// </summary>
    internal static class WheaDetails
    {
        public sealed record Entry(int Id, DateTime Time, string Part, int Bus, int Device, int Function, string Hardware);
        public sealed record Group(string Part, string Hardware, string Address, int Count, int LastDay, DateTime First, DateTime Last, string Ids) { public string Name { get; init; } = ""; public string Behind { get; init; } = ""; }

        /// <summary>One event, from its XML. The names of the fields are the same in every language of Windows.</summary>
        internal static Entry? Parse(int id, DateTime time, string xml)
        {
            try
            {
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var e in XDocument.Parse(xml).Descendants().Where(e => e.Name.LocalName == "Data")) if (e.Attribute("Name")?.Value is { } n) d[n] = e.Value.Trim();
                int Num(string k)
                {
                    if (!d.TryGetValue(k, out var v) || v.Length == 0) return -1;
                    return v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? int.TryParse(v.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int h) ? h : -1
                                                                                 : int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : -1;
                }
                string part = PartOf(id); int ven = Num("VendorID"), dev = Num("DeviceID"); string hw = "";
                if (d.TryGetValue("PrimaryDeviceName", out var pn) && System.Text.RegularExpressions.Regex.Match(pn, "VEN_[0-9A-Fa-f]{4}&DEV_[0-9A-Fa-f]{4}") is { Success: true } m) hw = m.Value.ToUpperInvariant();
                else if (ven > 0 && dev >= 0) hw = $"VEN_{ven:X4}&DEV_{dev:X4}";
                return new Entry(id, time, part, Num("Bus"), Num("Device"), Num("Function"), hw);
            }
            catch (Exception ex) { AppLogger.Swallowed(ex); return null; }
        }

        /// <summary>17 / 20 = a PCI Express link, 18 / 19 = the processor (machine check), 46 / 47 = the memory.</summary>
        internal static string PartOf(int id) => id switch { 17 or 20 => "PCI Express", 18 or 19 => "Processor", 46 or 47 => "Memory", _ => "Other" };

        internal static List<Group> GroupUp(IEnumerable<Entry> entries, DateTime now) => entries
            .GroupBy(e => (e.Part, e.Hardware, Addr: e.Bus >= 0 && e.Device >= 0 ? $"{e.Bus}:{e.Device}:{Math.Max(0, e.Function)}" : ""))
            .Select(g => new Group(g.Key.Part, g.Key.Hardware, g.Key.Addr, g.Count(), g.Count(e => (now - e.Time).TotalHours <= 24), g.Min(e => e.Time), g.Max(e => e.Time), string.Join("/", g.Select(e => e.Id).Distinct().OrderBy(i => i))))
            .OrderByDescending(g => g.Count).ToList();

        /// <summary>The events of the last <paramref name="days"/> days, grouped by the device that reported them. Slow: not on the window's thread.</summary>
        public static List<Group> Read(int days = 30)
        {
            var all = new List<Entry>();
            try
            {
                string from = DateTime.UtcNow.AddDays(-days).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
                using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, $"*[System[Provider[@Name='Microsoft-Windows-WHEA-Logger'] and TimeCreated[@SystemTime>='{from}']]]"));
                while (all.Count < 5000 && reader.ReadEvent() is { } r) using (r) if (Parse(r.Id, r.TimeCreated ?? DateTime.MinValue, r.ToXml()) is { } e) all.Add(e);
            }
            catch (Exception ex) { AppLogger.Debug($"WheaDetails: {ex.Message}"); }
            return GroupUp(all, DateTime.Now).Select(g => { var (n, b) = NameOf(g); return g with { Name = n, Behind = b }; }).ToList();
        }

        /// <summary>One line of the report: "PCI Express · Intel … Root Port #6 → Qualcomm … · 0:28:5 · VEN_… · 83 (83 in 24 h) · ID 17 · first – last".</summary>
        public static string Line(Group g)
        {
            var p = new List<string> { g.Part };
            if (g.Name.Length > 0) p.Add(g.Name + (g.Behind.Length > 0 ? " → " + g.Behind : ""));
            if (g.Address.Length > 0) p.Add("bus:device:function " + g.Address);
            if (g.Hardware.Length > 0) p.Add(g.Hardware);
            p.Add($"{g.Count} event(s), {g.LastDay} in the last 24 h"); p.Add("ID " + g.Ids); p.Add($"{g.First:yyyy-MM-dd HH:mm} – {g.Last:yyyy-MM-dd HH:mm}");
            return string.Join(" · ", p);
        }

        // ── the name of the port and of the device behind it ──
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll")] private static extern int CM_Get_Child(out uint child, uint node, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_DevNode_Registry_PropertyW(uint node, uint property, IntPtr type, StringBuilder? buffer, ref uint length, uint flags);

        private static string NameOfNode(uint node)
        {
            foreach (uint prop in new uint[] { 0x0D /* friendly name */, 0x01 /* description */ })
            {
                var sb = new StringBuilder(512); uint len = 1024;
                if (CM_Get_DevNode_Registry_PropertyW(node, prop, IntPtr.Zero, sb, ref len, 0) == 0 && sb.Length > 0) return sb.ToString();
            }
            return "";
        }

        private static (string Name, string Behind) NameOf(Group g)
        {
            if (g.Hardware.Length == 0) return ("", "");
            try
            {
                using var pci = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\PCI");
                foreach (string hw in pci?.GetSubKeyNames() ?? Array.Empty<string>())
                {
                    if (!hw.StartsWith(g.Hardware, StringComparison.OrdinalIgnoreCase)) continue;
                    using var k = pci!.OpenSubKey(hw);
                    foreach (string inst in k?.GetSubKeyNames() ?? Array.Empty<string>())
                    {
                        using var i = k!.OpenSubKey(inst);
                        // "…;(0,28,5)": several ports can have the same identifier
                        string place = (i?.GetValue("LocationInformation") as string ?? "").Replace(" ", "");
                        if (g.Address.Length > 0 && place.EndsWith(")", StringComparison.Ordinal) && !place.EndsWith("(" + g.Address.Replace(':', ',') + ")", StringComparison.Ordinal)) continue;
                        if (CM_Locate_DevNodeW(out uint node, $@"PCI\{hw}\{inst}", 0) != 0) continue;
                        return (NameOfNode(node), CM_Get_Child(out uint child, node, 0) == 0 ? NameOfNode(child) : "");
                    }
                }
            }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
            return ("", "");
        }
    }
}
