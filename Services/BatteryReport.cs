using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using SMDWin.Models;

namespace SMDWin.Services
{
    /// <summary>
    /// The batteries in "powercfg /batteryreport /xml": the only place that reads it (there were three, each with its own rules). The XML has the
    /// same names in every Windows language, unlike the HTML report.
    /// </summary>
    internal static class BatteryReport
    {
        internal static List<BatteryPart> Read() => ReadXml() is { Length: > 0 } xml ? Parse(xml) : new();

        /// <summary>The report as Windows writes it; "" when it cannot be made.</summary>
        internal static string ReadXml()
        {
            string file = Path.Combine(Path.GetTempPath(), $"smdwin_battery_{Guid.NewGuid():N}.xml");
            try
            {
                using var p = Process.Start(new ProcessStartInfo(WinTool.Exe("powercfg"), $"/batteryreport /xml /output \"{file}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                if (p == null) return "";
                var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(15000)) { try { p.Kill(entireProcessTree: true); } catch (Exception ex) { AppLogger.Debug(ex.Message); } return ""; }
                o.GetAwaiter().GetResult(); e.GetAwaiter().GetResult();
                return File.Exists(file) ? File.ReadAllText(file) : "";
            }
            catch (Exception ex) { AppLogger.Debug("BatteryReport: " + ex.Message); return ""; }
            finally { try { if (File.Exists(file)) File.Delete(file); } catch (Exception ex) { AppLogger.Debug(ex.Message); } }
        }

        internal static List<BatteryPart> Parse(string xml)
        {
            var list = new List<BatteryPart>();
            foreach (var b in XDocument.Parse(xml).Descendants().Where(x => x.Name.LocalName == "Battery"))
            {
                string S(params string[] names) => names.Select(n => b.Elements().FirstOrDefault(x => x.Name.LocalName.Equals(n, StringComparison.OrdinalIgnoreCase))?.Value.Trim())
                                                        .FirstOrDefault(v => !string.IsNullOrEmpty(v)) ?? "";
                int N(string name) => int.TryParse(S(name), out int v) && v > 0 ? v : 0;
                var part = new BatteryPart
                {
                    Name = S("Id"), Manufacturer = S("Manufacturer", "ManufactureName"), SerialNumber = S("SerialNumber"), Chemistry = S("Chemistry", "ChemistryName"),
                    DesignMWh = N("DesignCapacity"), FullMWh = N("FullChargeCapacity"), Cycles = N("CycleCount"),
                };
                if (part.DesignMWh > 0 || part.FullMWh > 0) list.Add(part);
            }
            return list;
        }
    }
}
