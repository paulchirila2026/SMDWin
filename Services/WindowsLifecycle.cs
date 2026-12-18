using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SMDWin.Services
{
    /// <summary>
    /// Until when this Windows gets security updates (Data/WindowsLifecycle.json, from Microsoft Learn). The edition matters,
    /// not only the version: Windows 10 21H2 Pro ended in 2023, the same build as Enterprise LTSC 2021 ends on 12.01.2027,
    /// and as IoT Enterprise LTSC 2021 on 13.01.2032.
    /// </summary>
    public static class WindowsLifecycle
    {
        public sealed class Entry
        {
            [JsonPropertyName("os")] public int Os { get; set; }
            [JsonPropertyName("channel")] public string Channel { get; set; } = "";
            [JsonPropertyName("version")] public string Version { get; set; } = "";
            [JsonPropertyName("build")] public int Build { get; set; }
            [JsonPropertyName("end")] public DateTime End { get; set; }
        }
        private sealed class Root { [JsonPropertyName("entries")] public List<Entry> Entries { get; set; } = new(); }

        public enum Level { Unknown, Supported, EndsSoon, Ended, EndedLongAgo }

        public sealed record Status(Level Level, DateTime? End, string Version, int DaysLeft);

        private static List<Entry>? _all;
        internal static List<Entry> All
        {
            get
            {
                if (_all != null) return _all;
                try
                {
                    using var rs = typeof(WindowsLifecycle).Assembly.GetManifestResourceStream("SMDWinBundle/WindowsLifecycle.json");
                    _all = rs == null ? new() : (JsonSerializer.Deserialize<Root>(rs)?.Entries ?? new());
                }
                catch (Exception ex) { AppLogger.Debug($"WindowsLifecycle: {ex.Message}"); _all = new(); }
                return _all;
            }
        }

        /// <summary>The servicing channel from the registry EditionID ("Professional", "Core", "Enterprise", "EnterpriseS",
        /// "IoTEnterpriseS", "Education"…).</summary>
        public static string Channel(string editionId)
        {
            string e = (editionId ?? "").Trim();
            if (e.StartsWith("IoTEnterpriseS", StringComparison.OrdinalIgnoreCase)) return "iot-ltsc";
            if (e.EndsWith("S", StringComparison.Ordinal) && e.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase)) return "ltsc";   // EnterpriseS, EnterpriseSN
            if (e.StartsWith("Enterprise", StringComparison.OrdinalIgnoreCase) || e.StartsWith("Education", StringComparison.OrdinalIgnoreCase)
                || e.StartsWith("IoTEnterprise", StringComparison.OrdinalIgnoreCase)) return "enterprise";
            return "consumer";
        }

        /// <summary>Pure rule (tested). Preview builds (above every known build of their channel) have no date.</summary>
        public static Status Evaluate(int build, string editionId, DateTime today, IEnumerable<Entry>? entries = null)
        {
            var list = (entries ?? All).ToList();
            int os = build >= 22000 ? 11 : 10;
            string ch = Channel(editionId);
            var e = list.FirstOrDefault(x => x.Os == os && x.Channel == ch && x.Build == build);
            // Enterprise on a build that has only a consumer row (e.g. Win10 22H2): the same date
            e ??= ch == "enterprise" ? list.FirstOrDefault(x => x.Os == os && x.Channel == "consumer" && x.Build == build) : null;
            if (e == null) return new Status(Level.Unknown, null, "", 0);
            int days = (int)Math.Floor((e.End.Date - today.Date).TotalDays);
            var level = days < -365 ? Level.EndedLongAgo : days < 0 ? Level.Ended : days <= 90 ? Level.EndsSoon : Level.Supported;
            return new Status(level, e.End, e.Version, days);
        }

        /// <summary>This PC (registry CurrentBuild + EditionID).</summary>
        public static Status ThisPc()
        {
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                int.TryParse(k?.GetValue("CurrentBuild")?.ToString(), out int build);
                string ed = k?.GetValue("EditionID")?.ToString() ?? "";
                return Evaluate(build, ed, DateTime.Today);
            }
            catch (Exception ex) { AppLogger.Debug($"WindowsLifecycle.ThisPc: {ex.Message}"); return new Status(Level.Unknown, null, "", 0); }
        }

        /// <summary>One plain sentence (English; callers pass it through Tx / the language files).</summary>
        public static string Describe(Status s) => s.Level switch
        {
            Level.EndsSoon     => $"Security updates for this Windows ({s.Version}) end on {s.End:dd.MM.yyyy} — in {s.DaysLeft} days. Plan an upgrade.",
            Level.Ended        => $"This Windows ({s.Version}) stopped getting security updates on {s.End:dd.MM.yyyy}. Upgrade to a supported version.",
            Level.EndedLongAgo => $"This Windows ({s.Version}) has had no security updates since {s.End:dd.MM.yyyy} (over a year). Upgrade it.",
            Level.Supported    => $"Supported until {s.End:dd.MM.yyyy}",
            _ => "",
        };
    }
}
