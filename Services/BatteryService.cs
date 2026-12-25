using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using SMDWin.Models;

namespace SMDWin.Services
{
    /// <summary>
    /// Reads battery information from multiple WMI sources with graceful fallbacks.
    /// Source priority: Win32_Battery → SystemPowerStatus API → root\WMI classes → powercfg XML
    /// </summary>
    public class BatteryService
    {
        // the values that change slowly (capacities, cycles, maker) are read again every few minutes, and at once when a battery was changed:
        // they were read a single time until build 221, so a new battery showed the health of the old one until the next start
        private static readonly TimeSpan SlowValuesFor = TimeSpan.FromMinutes(5);
        private readonly object _slowLock = new();
        private Dictionary<string, BatteryPart> _slow = new();
        private DateTime _slowUtc = DateTime.MinValue;
        private string _slowFor = "?";
        private BatteryPart? _fromReport;

        private int _lastChargePercent = -1;
        private bool _loggedOddPercent;
        private DateTime _lastChargeCheckUtc = DateTime.MinValue;

        public async Task<BatteryInfo> GetBatteryInfoAsync()
        {
            return await Task.Run(() =>
            {
                var info = new BatteryInfo();
                var ids = new List<string>(); bool anyCharging = false, allFull = true;

                // ── 1. Win32_Battery — basic charge, status, chemistry ────────
                try
                {
                    using var srch = SMDWin.Services.WmiHelper.Searcher("SELECT * FROM Win32_Battery", System.TimeSpan.FromSeconds(10));
                    using (var __wmiTmp1 = srch.Get())
                    {
                        foreach (ManagementObject obj in __wmiTmp1)
                    {
                        ids.Add($"{obj["DeviceID"]}|{obj["Name"]}");
                        int code = 0; try { code = Convert.ToInt32(obj["BatteryStatus"] ?? 0); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                        anyCharging |= code is 6 or 7 or 8 or 9; allFull &= code == 3;
                        if (ids.Count > 1) continue;   // the first one gives the texts below; the figures of all are added up further down
                        info.Present       = true;
                        info.Name          = obj["Name"]?.ToString() ?? "Battery";

                        try { var r = obj["EstimatedChargeRemaining"]; if (r != null) info.ChargePercent = Convert.ToInt32(r); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                        try { var r = obj["EstimatedRunTime"]; if (r != null) { int rt = Convert.ToInt32(r); if (rt > 0 && rt < 99999) info.EstimatedRuntime = rt; } } catch (Exception ex) { AppLogger.Debug(ex.Message); }

                        ushort status = 0;
                        try { status = Convert.ToUInt16(obj["BatteryStatus"] ?? 0); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                        info.Status = status switch
                        {
                            1  => "Discharging",
                            2  => "AC Power (plugged in)",
                            3  => "Fully Charged",
                            4  => "Low",
                            5  => "Critical",
                            6  => "Charging",
                            7  => "Charging",
                            8  => "Charging (low)",
                            9  => "Charging (critical)",
                            11 => "Partially Charged",
                            _  => "Unknown"
                        };
                        info.IsCharging = status is 6 or 7 or 8 or 9;
                        info.IsAC       = status is 2 or 3 or 6 or 7 or 8 or 9;
                        info.IsFull     = status == 3;

                        // nominal voltage (mV); some systems report 0 or absurd values → ignored
                        try
                        {
                            var r = obj["DesignVoltage"];
                            if (r != null) { double v = Convert.ToDouble(r) / 1000.0; if (v is > 3 and < 30) info.DesignVoltageV = v; }
                        }
                        catch (Exception ex) { AppLogger.Debug(ex.Message); }

                        ushort chem = 0;
                        try { chem = Convert.ToUInt16(obj["Chemistry"] ?? 0); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                        info.Chemistry = chem switch
                        {
                            3 => "Lead Acid", 4 => "Nickel Cadmium", 5 => "Nickel Metal Hydride",
                            6 => "Lithium-ion", 7 => "Zinc Air", 8 => "Lithium Polymer",
                            _ => "Lithium-ion"
                        };
                    }
                    }
                }
                catch (Exception ex) { AppLogger.Warning(ex, "BatteryService"); }

                if (ids.Count > 1) { info.IsCharging = anyCharging; info.IsFull = allFull; }

                // ── 2. GetSystemPowerStatus (Win32 API) — always works, no WMI ──
                try
                {
                    var sps = new SYSTEM_POWER_STATUS();
                    if (GetSystemPowerStatus(ref sps))
                    {
                        // BatteryFlag: 128 = no battery, 255 = unknown/status error
                        // Some OEM drivers report 0 (high battery) even when AC-only — check ACLineStatus too
                        bool hasBattery = sps.BatteryFlag != 128 &&
                                          (sps.BatteryFlag != 255 || sps.BatteryLifePercent < 255);
                        if (hasBattery)
                        {
                            info.Present = true;
                            if (info.ChargePercent == 0 && sps.BatteryLifePercent is > 0 and < 255)
                                info.ChargePercent = sps.BatteryLifePercent;
                            // two batteries: Windows' own figure is the one for both together
                            if (ids.Count > 1 && sps.BatteryLifePercent <= 100) info.ChargePercent = sps.BatteryLifePercent;
                            // WMI said 138 % / 160 % on worn batteries (Lenovo V110, Dell): Windows' own figure (0–100) is used instead
                            if (info.ChargePercent > 100)
                            {
                                if (!_loggedOddPercent) { _loggedOddPercent = true; AppLogger.Info("Battery: WMI charge {0} % is impossible — using Windows' power status ({1} %)", info.ChargePercent, sps.BatteryLifePercent); }
                                info.ChargePercent = sps.BatteryLifePercent is <= 100 ? sps.BatteryLifePercent : 100;
                            }
                            if (!info.IsCharging && sps.BatteryFlag != 255 && (sps.BatteryFlag & 8) != 0)
                                info.IsCharging = true;
                            if (!info.IsAC && sps.ACLineStatus == 1)
                                info.IsAC = true;
                            if (info.EstimatedRuntime == 0 && sps.BatteryLifeTime is > 0 and < uint.MaxValue)
                                info.EstimatedRuntime = (int)(sps.BatteryLifeTime / 60);
                        }
                    }
                }
                catch (Exception ex) { AppLogger.Warning(ex, "BatteryService"); }

                if (!info.Present) { lock (_slowLock) _slowFor = "?"; return info; }   // taken out: the next one is read from scratch

                var parts = ReadParts(string.Join(";", ids));
                Combine(info, parts);

                // ── 8. Charge-increase fallback (see the comment at the _lastChargePercent fields above) — ONLY if the OEM flag
                // does not already say "charging", we are on AC, and the percentage went up since the last real reading (no comparison
                // when too much time passed between readings — a large gap, e.g. after sleep, would give a false positive on a single
                // large jump in percentage).
                if (!info.IsCharging && info.IsAC && _lastChargePercent >= 0
                    && info.ChargePercent > _lastChargePercent
                    && (DateTime.UtcNow - _lastChargeCheckUtc).TotalMinutes < 5)
                {
                    info.IsCharging = true;
                }
                _lastChargePercent   = info.ChargePercent;
                _lastChargeCheckUtc  = DateTime.UtcNow;

                return info;
            });
        }

        private static string DecodeAcpiPackedDate(object? raw)
        {
            if (raw == null) return "";
            if (!uint.TryParse(raw.ToString(), out uint v) || v == 0) return "";
            int day   = (int)(v & 0x1F);
            int month = (int)((v >> 5) & 0x0F);
            int year  = (int)((v >> 9) & 0x7F) + 1980;
            if (month < 1 || month > 12 || day < 1 || day > 31) return "";
            if (year < 1990 || year > DateTime.Now.Year + 1) return ""; // interval plauzibil
            return $"{month:D2}/{year}";
        }

        /// <summary>Every battery Windows knows in root\WMI, by its own name there (InstanceName): the same one in all the classes.</summary>
        private List<BatteryPart> ReadParts(string who)
        {
            lock (_slowLock)
            {
                bool changed = who != _slowFor;
                if (changed || DateTime.UtcNow - _slowUtc > SlowValuesFor)
                {
                    var fresh = new Dictionary<string, BatteryPart>();
                    BatteryPart P(string id) { if (!fresh.TryGetValue(id, out var p)) fresh[id] = p = new BatteryPart(); return p; }
                    bool ok = Rows("SELECT * FROM BatteryStaticData", (id, o) =>
                    {
                        var p = P(id);
                        p.Name = Text(o, "DeviceName"); p.SerialNumber = Text(o, "SerialNumber"); p.UniqueID = Text(o, "UniqueID");
                        p.Manufacturer = Text(o, "ManufactureName"); if (p.Manufacturer.Length == 0) p.Manufacturer = Text(o, "ManufacturerName");
                        p.ManufactureDate = DateOf(Text(o, "ManufactureDate"));
                        p.DesignMWh = Int(o, "DesignedCapacity");
                    });
                    ok |= Rows("SELECT * FROM BatteryFullChargedCapacity", (id, o) => P(id).FullMWh = Int(o, "FullChargedCapacity"));
                    ok |= Rows("SELECT * FROM BatteryCycleCount", (id, o) => P(id).Cycles = Int(o, "CycleCount"));
                    if (ok || changed) _slow = fresh;   // a failed read keeps what was known about the same battery
                    // powercfg starts a program and writes a file: only once for a battery, and only when root\WMI gives no capacities
                    if (changed)
                    {
                        _fromReport = null;
                        if (!_slow.Values.Any(p => p.DesignMWh > 0 && p.FullMWh > 0)) _fromReport = ReadPowercfgReport();
                        if (_fromReport == null && !_slow.Values.Any(p => p.FullMWh > 0))
                            AppLogger.Info("BatteryService: root\\WMI + powercfg battery static data unavailable on this system — wear/capacity will show as \"—\".");
                        AppLogger.Info("BatteryService: {0} battery(ies): {1}", _slow.Count, string.Join(" · ", _slow.Values.Select(p => $"{p.Name} {p.FullMWh}/{p.DesignMWh} mWh, {p.Cycles} cycles")));
                    }
                    _slowFor = who; _slowUtc = DateTime.UtcNow;
                }
                var now = _slow.ToDictionary(k => k.Key, k => new BatteryPart
                {
                    Name = k.Value.Name, Manufacturer = k.Value.Manufacturer, SerialNumber = k.Value.SerialNumber, UniqueID = k.Value.UniqueID,
                    ManufactureDate = k.Value.ManufactureDate, DesignMWh = k.Value.DesignMWh, FullMWh = k.Value.FullMWh, Cycles = k.Value.Cycles,
                });
                // the live values: at every reading
                Rows("SELECT * FROM BatteryStatus", (id, o) =>
                {
                    if (!now.TryGetValue(id, out var p)) now[id] = p = new BatteryPart();
                    p.VoltageV = Int(o, "Voltage") / 1000.0; p.DischargeW = Int(o, "DischargeRate") / 1000.0; p.ChargeW = Int(o, "ChargeRate") / 1000.0;
                    p.RemainingMWh = Int(o, "RemainingCapacity");
                });
                var list = now.Values.ToList();
                if (_fromReport != null) { if (list.Count == 0) list.Add(new BatteryPart()); if (list.Count == 1) FillFrom(list[0], _fromReport); }
                return list;
            }
        }

        private static void FillFrom(BatteryPart p, BatteryPart report)
        {
            if (p.DesignMWh <= 0) p.DesignMWh = report.DesignMWh;
            if (p.FullMWh <= 0) p.FullMWh = report.FullMWh;
            if (p.Cycles <= 0) p.Cycles = report.Cycles;
            if (p.Manufacturer.Length == 0) p.Manufacturer = report.Manufacturer;
        }

        /// <summary>The figures of the whole laptop from those of its batteries: capacities and powers are added, the texts are of the first one.</summary>
        internal static void Combine(BatteryInfo info, IReadOnlyList<BatteryPart> parts)
        {
            // Windows lists sometimes an empty second place with no figure at all
            var real = parts.Where(p => p.DesignMWh > 0 || p.FullMWh > 0 || p.VoltageV > 0).ToList();
            info.Parts = real;
            if (real.Count == 0) return;
            var first = real[0];
            info.Manufacturer = first.Manufacturer; info.SerialNumber = first.SerialNumber; info.ManufactureDate = first.ManufactureDate; info.UniqueID = first.UniqueID;
            // the wear counts only batteries that give both capacities, or the sums would compare different things
            var both = real.Where(p => p.DesignMWh > 0 && p.FullMWh > 0).ToList();
            info.DesignCapacityMWh = both.Count > 0 ? both.Sum(p => p.DesignMWh) : real.Sum(p => p.DesignMWh);
            info.FullCapacityMWh = both.Count > 0 ? both.Sum(p => p.FullMWh) : real.Sum(p => p.FullMWh);
            info.CycleCount = real.Max(p => p.Cycles);
            info.DischargePowerW = real.Sum(p => p.DischargeW);
            info.ChargePowerW = real.Sum(p => p.ChargeW);
            if (info.ChargePowerW > 0) info.IsCharging = true;
            info.VoltageV = (real.FirstOrDefault(p => p.VoltageV > 0 && (p.DischargeW > 0 || p.ChargeW > 0)) ?? real.FirstOrDefault(p => p.VoltageV > 0))?.VoltageV ?? 0;
            if (both.Count > 0)
                info.WearPct = Math.Max(0, 100 - (int)Math.Round((double)info.FullCapacityMWh / info.DesignCapacityMWh * 100.0));
        }

        private static bool Rows(string query, Action<string, ManagementBaseObject> each)
        {
            try
            {
                using var srch = SMDWin.Services.WmiHelper.Searcher(new ManagementScope(@"root\WMI"), new ObjectQuery(query), System.TimeSpan.FromSeconds(10));
                using var found = srch.Get();
                bool any = false;
                foreach (ManagementBaseObject o in found)
                    using (o) { each(Text(o, "InstanceName"), o); any = true; }
                return any;
            }
            catch (Exception ex) { AppLogger.Debug($"BatteryService {query}: {ex.Message}"); return false; }
        }

        private static object? Get(ManagementBaseObject o, string name) { try { return o[name]; } catch (ManagementException) { return null; } }
        private static string Text(ManagementBaseObject o, string name) => Get(o, name)?.ToString()?.Trim() ?? "";
        /// <summary>0 for what is missing or impossible (a rate of 0x80000000 means "unknown").</summary>
        private static int Int(ManagementBaseObject o, string name) => long.TryParse(Text(o, name), out long v) && v is > 0 and < 10_000_000 ? (int)v : 0;

        /// <summary>"20210714000000.000000+000" (WMI) or the packed number of ACPI → "07/2021".</summary>
        internal static string DateOf(string raw)
        {
            if (raw.Length >= 8 && raw.Contains('.') && int.TryParse(raw[..4], out int y) && int.TryParse(raw.Substring(4, 2), out int m)
                && y >= 1990 && y <= DateTime.Now.Year + 1 && m is >= 1 and <= 12) return $"{m:D2}/{y}";
            return DecodeAcpiPackedDate(raw);
        }

        private static BatteryPart? ReadPowercfgReport()
        {
            try
            {
                var tmp = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "smdwin_bat.xml");
                try { if (System.IO.File.Exists(tmp)) System.IO.File.Delete(tmp); } catch (Exception logEx) { AppLogger.Debug(logEx.Message); }

                var psi = new System.Diagnostics.ProcessStartInfo(SMDWin.Services.WinTool.Exe("powercfg"),
                    $"/batteryreport /xml /output \"{tmp}\"")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };

                using var proc = System.Diagnostics.Process.Start(psi);
                if (proc != null)
                {
                    var o = proc.StandardOutput.ReadToEndAsync();
                    var e = proc.StandardError.ReadToEndAsync();
                    proc.WaitForExit(15000);
                    o.GetAwaiter().GetResult(); e.GetAwaiter().GetResult();
                }

                if (!System.IO.File.Exists(tmp)) return null;
                var xml = System.IO.File.ReadAllText(tmp);

                // Try multiple tag name variants across Windows versions
                int design = XInt(xml, "DesignCapacity") ?? XInt(xml, "DESIGN_CAPACITY") ?? XInt(xml, "design-capacity") ?? 0;
                int full   = XInt(xml, "FullChargeCapacity") ?? XInt(xml, "FULL_CHARGE_CAPACITY") ?? XInt(xml, "last-full-charge-capacity") ?? 0;
                int cycles = XInt(xml, "CycleCount") ?? XInt(xml, "CYCLE_COUNT") ?? XInt(xml, "charge-cycles") ?? 0;
                string? mfr = XStr(xml, "ManufactureName") ?? XStr(xml, "Manufacturer");

                try { System.IO.File.Delete(tmp); } catch (Exception logEx) { AppLogger.Debug(logEx.Message); }
                return design > 0 || full > 0 ? new BatteryPart { DesignMWh = design, FullMWh = full, Cycles = cycles, Manufacturer = mfr?.Trim() ?? "" } : null;
            }
            catch (Exception ex) { AppLogger.Debug(ex.Message); return null; }
        }

        private static int? XInt(string xml, string tag)
        {
            try
            {
                int s = xml.IndexOf($"<{tag}>", StringComparison.OrdinalIgnoreCase);
                if (s < 0) return null;
                s += tag.Length + 2;
                int e = xml.IndexOf($"</{tag}>", s, StringComparison.OrdinalIgnoreCase);
                if (e < 0) return null;
                var raw = xml.Substring(s, e - s).Trim();
                return int.TryParse(raw, out int v) && v > 0 ? v : null;
            }
            catch { return null; }
        }

        private static string? XStr(string xml, string tag)
        {
            try
            {
                int s = xml.IndexOf($"<{tag}>", StringComparison.OrdinalIgnoreCase);
                if (s < 0) return null;
                s += tag.Length + 2;
                int e = xml.IndexOf($"</{tag}>", s, StringComparison.OrdinalIgnoreCase);
                if (e < 0) return null;
                var val = xml.Substring(s, e - s).Trim();
                return string.IsNullOrWhiteSpace(val) ? null : val;
            }
            catch { return null; }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = false)]
        private static extern bool GetSystemPowerStatus(ref SYSTEM_POWER_STATUS lpSystemPowerStatus);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte  ACLineStatus;        // 0=offline, 1=online, 255=unknown
            public byte  BatteryFlag;         // 1=high, 2=low, 4=critical, 8=charging, 128=no battery, 255=unknown
            public byte  BatteryLifePercent;  // 0-100, 255=unknown
            public byte  SystemStatusFlag;
            public uint  BatteryLifeTime;     // seconds remaining (0xFFFFFFFF = unknown)
            public uint  BatteryFullLifeTime;
        }
    }
}
