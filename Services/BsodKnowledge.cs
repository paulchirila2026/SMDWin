using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SMDWin.Services
{
    /// <summary>
    /// The STOP code knowledge base (Data/BsodCodes.json): for each code, what Microsoft's documentation says it means, how
    /// sure the source is ("category"), and the steps — in English and Romanian (other languages use the English text).
    /// Every entry has a link to the Microsoft Learn page it comes from.
    /// </summary>
    public static class BsodKnowledge
    {
        public sealed class Entry
        {
            [JsonPropertyName("code")] public string Code { get; set; } = "";
            [JsonPropertyName("value")] public long Value { get; set; }
            [JsonPropertyName("name")] public string Name { get; set; } = "";
            /// <summary>driver · hardware · mixed · storage · system_files · bios_firmware</summary>
            [JsonPropertyName("category")] public string Category { get; set; } = "";
            [JsonPropertyName("title_en")] public string TitleEn { get; set; } = "";
            [JsonPropertyName("title_ro")] public string TitleRo { get; set; } = "";
            [JsonPropertyName("cause_en")] public string CauseEn { get; set; } = "";
            [JsonPropertyName("cause_ro")] public string CauseRo { get; set; } = "";
            [JsonPropertyName("steps_en")] public List<string> StepsEn { get; set; } = new();
            [JsonPropertyName("steps_ro")] public List<string> StepsRo { get; set; } = new();
            [JsonPropertyName("source")] public string Source { get; set; } = "";

            private static bool Ro => LanguageService.CurrentCode == "ro";
            public string Title => Ro && TitleRo.Length > 0 ? TitleRo : TitleEn;
            public string Cause => Ro && CauseRo.Length > 0 ? CauseRo : CauseEn;
            public List<string> Steps => Ro && StepsRo.Count > 0 ? StepsRo : StepsEn;
        }
        private sealed class Root { [JsonPropertyName("entries")] public List<Entry> Entries { get; set; } = new(); }

        private static Dictionary<long, Entry>? _byCode;
        private static Dictionary<string, Entry>? _byName;

        private static void Load()
        {
            if (_byCode != null) return;
            var list = new List<Entry>();
            try
            {
                using var rs = typeof(BsodKnowledge).Assembly.GetManifestResourceStream("SMDWinBundle/BsodCodes.json");
                if (rs != null) list = JsonSerializer.Deserialize<Root>(rs)?.Entries ?? new();
            }
            catch (Exception ex) { AppLogger.Debug($"BsodKnowledge: {ex.Message}"); }
            _byName = list.Where(e => e.Name.Length > 0).GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            _byCode = list.GroupBy(e => e.Value).ToDictionary(g => g.Key, g => g.First());
        }

        public static int Count { get { Load(); return _byCode!.Count; } }

        /// <summary>By the numeric code (0x50) — the low 32 bits; the "0x1000007E"-style variants map to their base code.</summary>
        public static Entry? Find(long code)
        {
            Load();
            if (_byCode!.TryGetValue(code, out var e)) return e;
            if ((code & 0x10000000) != 0 && _byCode.TryGetValue(code & ~0x10000000L, out e)) return e;
            return null;
        }

        /// <summary>By a stop code written as "0x00000050", "0x50", "50" or a name ("PAGE_FAULT_IN_NONPAGED_AREA").</summary>
        public static Entry? Find(string? codeOrName)
        {
            if (string.IsNullOrWhiteSpace(codeOrName)) return null;
            Load();
            string s = codeOrName.Trim();
            if (_byName!.TryGetValue(s, out var byName)) return byName;
            var m = System.Text.RegularExpressions.Regex.Match(s, @"0x([0-9A-Fa-f]{1,8})");
            if (m.Success && long.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out long v)) return Find(v);
            return null;
        }

        /// <summary>Codes the documentation ties to hardware (rule R3).</summary>
        public static bool IsHardware(Entry? e) => e?.Category == "hardware";
    }
}
