using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SMDWin.Models;

namespace SMDWin.Services
{
    /// <summary>
    /// The extra content of the self-test archive: the raw data of every disk (storage/), only this session's log, and the
    /// personal data (serial numbers, MAC addresses, public IP addresses) replaced before anything leaves the PC.
    /// </summary>
    public static class SelfTestArchive
    {
        /// <summary>The log lines written since this SMDWin started (the daily log on a USB stick also holds other PCs).</summary>
        public static string SessionLog(string logPath, DateTime? from = null)
        {
            if (string.IsNullOrEmpty(logPath) || !File.Exists(logPath)) return "";
            DateTime since, until = DateTime.MaxValue;
            if (from is DateTime f)
            {
                // a past session: from its start to the start of this one
                since = f.AddSeconds(-5);
                try { until = Process.GetCurrentProcess().StartTime.AddSeconds(-1); } catch { /* whole file after since */ }
            }
            else
            {
                try { since = Process.GetCurrentProcess().StartTime.AddSeconds(-5); }
                catch (Exception ex) { AppLogger.Debug($"SessionLog start time: {ex.Message}"); return ReadShared(logPath); }
            }

            var sb = new StringBuilder();
            bool keep = false;
            foreach (string line in ReadShared(logPath).Split('\n'))
            {
                // a new entry starts with "2026-12-08 18:27:22.123"; lines without a time belong to the entry above
                if (line.Length >= 19 && DateTime.TryParseExact(line.AsSpan(0, 19), "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeLocal, out var t))
                    keep = t >= since && t <= until;
                if (keep) sb.Append(line).Append('\n');
            }
            return sb.ToString();
        }

        private static string ReadShared(string path)
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs, Encoding.UTF8);
            return r.ReadToEnd();
        }

        /// <summary>For each disk: smartctl -x -j, smartctl -x and what SMDWin decided, plus smartctl --scan-open.</summary>
        public static async Task<List<(string Entry, string Text)>> StorageAsync(IReadOnlyList<DiskHealthEntry> disks)
        {
            var list = new List<(string, string)>();
            try { list.Add(("storage/smartctl-scan.txt", await SmartctlService.ScanOpenAsync().ConfigureAwait(false))); }
            catch (Exception ex) { AppLogger.Warning(ex, "SelfTestArchive scan"); }
            foreach (var d in disks)
            {
                string n = d.DiskIndex.ToString(CultureInfo.InvariantCulture);
                list.Add(($"storage/verdict-disk{n}.txt", VerdictText(d)));
                if (string.IsNullOrWhiteSpace(d.PhysicalDevicePath)) continue;
                try
                {
                    // 22.12 (audit ST-022): the .json is the JSON alone (it ended with the "--- exit status N ---" line meant for
                    // people, which a strict parser refuses); stderr and the exit status go to a .status.txt beside it
                    string dumpJ = await SmartctlService.DumpAsync(d.PhysicalDevicePath, "-x -j").ConfigureAwait(false);
                    int cut = dumpJ.IndexOf("\n--- ", StringComparison.Ordinal);
                    list.Add(($"storage/smartctl-disk{n}.json", cut > 0 ? dumpJ[..cut] : dumpJ));
                    if (cut > 0) list.Add(($"storage/smartctl-disk{n}.status.txt", dumpJ[(cut + 1)..]));
                    list.Add(($"storage/smartctl-disk{n}.txt", await SmartctlService.DumpAsync(d.PhysicalDevicePath, "-x").ConfigureAwait(false)));
                }
                catch (Exception ex) { AppLogger.Warning(ex, $"SelfTestArchive disk {n}"); }
            }
            return list;
        }

        /// <summary>21.12: the self-test report as data — per stage ("── 2/7  CPU STRESS …" headers and the stages that follow),
        /// the count of ✘ failures, ⚠ warnings and ◆ PC findings, and the stage outcome (Passed / Failed / Partial when
        /// warnings only / ThermalStop / NotTested when the stage did
        /// not run — it was "Passed" — / Cancelled when the run was stopped there).</summary>
        public static string ResultsJson(string report, bool stopped)
        {
            var stages = new List<Dictionary<string, object>>();
            Dictionary<string, object>? cur = null;
            int f = 0, w = 0, sys = 0, lines = 0, good = 0;
            bool hot = false, skipped = false;
            void Close()
            {
                if (cur == null) return;
                cur["fail"] = f; cur["warn"] = w; cur["system"] = sys; cur["lines"] = lines;
                cur["outcome"] = f > 0 ? "Failed" : hot ? "ThermalStop" : w > 0 ? "Partial" : skipped && good == 0 ? "NotTested" : "Passed";
                stages.Add(cur);
            }
            foreach (var raw in report.Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                string t = line.TrimStart();
                if (t.StartsWith("── ") && t.Length > 4)
                {
                    Close();
                    string name = t.Substring(3).TrimEnd('─', ' ');
                    cur = new Dictionary<string, object> { ["stage"] = name };
                    f = w = sys = lines = good = 0; hot = skipped = false;
                    continue;
                }
                if (cur == null) continue;
                lines++;
                if (t.StartsWith("✘")) f++;
                else if (t.StartsWith("⚠")) w++;
                else if (t.StartsWith("◆")) sys++;
                else if (t.StartsWith("✔") || t.StartsWith("✓")) good++;
                if (t.Contains("stopped by the temperature safety", StringComparison.Ordinal)) hot = true;
                if (t.Contains("not tested", StringComparison.OrdinalIgnoreCase) || t.StartsWith("○ skipped", StringComparison.Ordinal)
                    || t.EndsWith("skipping.", StringComparison.Ordinal)) skipped = true;
            }
            Close();
            if (stopped && stages.Count > 0) stages[^1]["outcome"] = "Cancelled";
            var root = new Dictionary<string, object>
            {
                ["app"] = "SMDWin",
                ["version"] = AppVersionInfo.Long,
                ["when"] = DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
                ["stopped"] = stopped,
                ["outcome"] = stopped ? "Cancelled" : stages.Any(x => (string)x["outcome"] == "Failed") ? "Failed"
                              : stages.Any(x => (string)x["outcome"] == "Partial") ? "Partial" : "Passed",
                ["stages"] = stages,
            };
            return System.Text.Json.JsonSerializer.Serialize(root, new System.Text.Json.JsonSerializerOptions { WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        }

        /// <summary>SMDWin's own crashes (Application Error 1000, .NET Runtime 1026) and hangs (Application Hang 1002) of the last
        /// 30 days: time, version, faulting module, exception code and the .NET exception text.</summary>
        public static string OwnCrashesText()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"SMDWin {System.Reflection.Assembly.GetExecutingAssembly().GetName().Version} — own crashes and hangs, last 30 days");
            sb.AppendLine();
            int n = 0;
            try
            {
                const string q = "*[System[(EventID=1000 or EventID=1002 or EventID=1026) and TimeCreated[timediff(@SystemTime) <= 2592000000]]]";
                using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(
                    new System.Diagnostics.Eventing.Reader.EventLogQuery("Application", System.Diagnostics.Eventing.Reader.PathType.LogName, q) { ReverseDirection = true });
                while (reader.ReadEvent() is { } e && n < 50)
                {
                    using (e)
                    {
                        string msg;
                        try { msg = e.FormatDescription() ?? ""; } catch { msg = ""; }
                        if (msg.Length == 0)
                            try { msg = string.Join(" | ", e.Properties.Select(p => p.Value?.ToString() ?? "")); } catch { msg = ""; }
                        if (msg.IndexOf("SMDWin", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        n++;
                        string kind = e.Id switch { 1000 => "crash", 1002 => "hang", _ => ".NET exception" };
                        sb.AppendLine($"── {e.TimeCreated:yyyy-MM-dd HH:mm:ss} · {kind} (event {e.Id}, {e.ProviderName})");
                        sb.AppendLine(msg.Trim());
                        sb.AppendLine();
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("Could not read the Application log: " + ex.Message); }
            if (n == 0) sb.AppendLine("No crash or hang of SMDWin in the last 30 days.");
            return sb.ToString();
        }

        /// <summary>What SMDWin made of the disk: the verdict and every value that went into it.</summary>
        public static string VerdictText(DiskHealthEntry d)
        {
            var v = DriveVerdict.Of(d);
            var sb = new StringBuilder();
            sb.AppendLine($"Disk {d.DiskIndex}: {d.Model} · {d.Kind} · {d.Size} · firmware {d.Firmware}");
            sb.AppendLine($"Device path: {d.PhysicalDevicePath}");
            sb.AppendLine($"Verdict: {v.Word} {v.PercentText} (state {v.Level}, SMART score {(v.Partial ? "not given: partial data, read through Windows" : v.Score.ToString(CultureInfo.InvariantCulture))}{(v.FromLogOnly ? ", warning only from the Windows log" : "")}, life left {(v.LifeLeft?.ToString(CultureInfo.InvariantCulture) ?? "unknown")}, figure is {(v.IsLifeLeft ? "life left" : "health")})");
            sb.AppendLine($"Data source: {(d.SmartAttributes.Any(a => (a.SmartctlName ?? "").Length > 0) || d.NvmeHealthRows.Count > 0 ? "smartctl" : d.SmartAttributes.Count > 0 ? "Windows (WMI)" : "none")}");
            sb.AppendLine($"smartctl endurance used: {(d.SmartctlEnduranceUsed?.ToString(CultureInfo.InvariantCulture) ?? "—")} · {(DriveVerdict.Of(d).HasData ? "status text: " + d.Status : "status: Unknown (no health data; Windows device status: " + d.Status + ")")}");
            sb.AppendLine("Problems: " + (v.Problems.Count > 0 ? string.Join(", ", v.Problems) : "none"));
            if (d.StatReallocatedSectors != null || d.StatReadRecovery != null) sb.AppendLine($"Device statistics: reallocated logical sectors {d.StatReallocatedSectors}, read recovery attempts {d.StatReadRecovery}, failed motor starts {d.StatStartFailures}");
            sb.AppendLine("Notes: " + (v.Notes.Count > 0 ? string.Join(", ", v.Notes) : "none"));
            sb.AppendLine();
            sb.AppendLine("ID   name (SMDWin / smartctl)                         cur wor thr  prefail  raw                colour   meaning");
            foreach (var a in d.SmartAttributes)
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0,-4} {1,-48} {2,3} {3,3} {4,3}  {5,-7}  {6,-18} {7,-8} {8}",
                    a.IdHex, $"{a.Name} / {a.SmartctlName}", a.CurrentValue, a.WorstValue, a.ThresholdValue,
                    a.Prefail?.ToString() ?? "?", a.RawValue, a.TrafficLightColor, a.FriendlyDescription));
            foreach (var r in d.NvmeHealthRows)
                sb.AppendLine($"NVMe {r.Name}: {r.RawDisplay} ({r.TrafficLightColor}) — {r.FriendlyDescription}");
            if (d.SmartAttributes.FirstOrDefault(a => a.Id == 0xF1) is { } w)
                sb.AppendLine($"Data written shown: {LifetimeData.Format(SsdLifeDetector.AttributeToBytes(w), CultureInfo.InvariantCulture)}");
            return sb.ToString();
        }

        /// <summary>Replaces personal data in a text: the serial numbers given, MAC addresses and public IP addresses.</summary>
        public sealed class Redactor
        {
            private readonly List<string> _secrets;
            public Redactor(IEnumerable<string> secrets)
                => _secrets = secrets.Where(x => !string.IsNullOrWhiteSpace(x) && x.Trim().Length >= 5).Select(x => x.Trim())
                                     .Distinct().OrderByDescending(x => x.Length).ToList();

            private static readonly Regex Mac = new(@"\b([0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b", RegexOptions.Compiled);
            private static readonly Regex Ipv4 = new(@"\b(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})\b", RegexOptions.Compiled);

            public string Apply(string text)
            {
                if (string.IsNullOrEmpty(text)) return text;
                foreach (string s in _secrets) text = text.Replace(s, Mask(s), StringComparison.OrdinalIgnoreCase);
                // the maker part of a MAC address (first 3 bytes) stays: it says what the device is
                text = Mac.Replace(text, m => m.Value[..8] + m.Value[8].ToString() + "xx" + m.Value[8] + "xx" + m.Value[8] + "xx");
                string src = text;
                text = Ipv4.Replace(src, m => IsPublic(m, src) ? $"{m.Groups[1].Value}.x.x.x" : m.Value);
                return text;
            }

            private static string Mask(string s) => s.Length <= 6 ? new string('•', s.Length) : s[..4] + "…" + s[^2..];

            private static bool IsPublic(Match m, string all)
            {
                if (!int.TryParse(m.Groups[1].Value, out int a) || !int.TryParse(m.Groups[2].Value, out int b)) return false;
                if (a > 255 || b > 255) return false;
                // version numbers ("10.0.19045.6466") and private / special ranges stay as they are
                if (a is 0 or 10 or 127 || a >= 224) return false;
                if (a == 169 && b == 254) return false;
                if (a == 172 && b is >= 16 and <= 31) return false;
                if (a == 192 && b == 168) return false;
                if (a == 100 && b is >= 64 and <= 127) return false;
                return a >= 1 && a <= 223 && m.Value.Count(ch => ch == '.') == 3 && !IsInsideVersion(m, all);
            }

            private static bool IsInsideVersion(Match m, string all)
            {
                // "31.0.101.2125" is a driver version: one more ".number" right after means it is not an address
                int end = m.Index + m.Length;
                return end < all.Length && all[end] == '.' && end + 1 < all.Length && char.IsDigit(all[end + 1])
                       || m.Index > 0 && all[m.Index - 1] == '.';
            }
        }
    }
}
