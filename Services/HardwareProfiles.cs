using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SMDWin.Services
{
    /// <summary>
    /// The extended hardware profiles (HardwareDB 1.0, 20.12.2026), next to the four JSON files of HardwareDatabaseService:
    ///  • cpu_profiles.json.gz — ~4,000 Intel / AMD processors (TjMax, base / turbo power, clocks, cores); AGPL-3.0 data,
    ///    source and scripts in Tools/HardwareDB;
    ///  • component_profiles.json.gz — GPU / RAM / storage products by part number (BuildCores OpenDB, ODC-By 1.0);
    ///  • manufacturer_profiles.json.gz — a few values from makers' data sheets (desktop NVIDIA limits, SSD TBW, HDD SMR).
    /// A name is found only when it matches one profile exactly: an ambiguous key (several products) finds nothing, so an
    /// i5-12400 is never given the values of an i5-12400F. Nothing found = unknown, never a guess.
    /// </summary>
    public static class HardwareProfiles
    {
        private static string Norm(string? s) => HardwareDatabaseService.NormalizeKey(s ?? "");

        /// <summary>The key of a processor name: "Intel(R) Core(TM) i5-1135G7 @ 2.40GHz" and "Intel® Core™ i5-1135G7 Processor"
        /// both give "COREI51135G7".</summary>
        public static string CpuKey(string? raw)
        {
            var s = Regex.Replace((raw ?? "").Trim().ToUpperInvariant(), @"\((R|TM|C)\)|[™®©]", "");
            s = Regex.Replace(s, @"^\d+(ST|ND|RD|TH) GEN\s+", "");
            s = Regex.Replace(s, @"^(INTEL|AMD)\s+", "");
            s = Regex.Replace(s, @"\s+@.*$|\s+WITH\s+.*$|\s+APU\b.*$|\s+\(OEM ONLY\).*$|\s+\d+[- ]CORE\b.*$|\s+W/\s+.*$", "");
            s = Regex.Replace(s, @"\b(PROCESSOR|CPU)\b", "");
            var k = Norm(s);
            return Regex.IsMatch(k, @"^I[3579]\d") ? "CORE" + k : k;
        }

        private static string Text(JsonElement r, string k) =>
            r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

        public static double? Number(JsonElement r, string k) =>
            r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : null;

        /// <summary>Reads one embedded profile file (gzip) into "category:KEY" → profile; a key shared by two profiles maps to
        /// null (ambiguous, never picked).</summary>
        private static Dictionary<string, JsonElement?> Index(string file, string field)
        {
            var index = new Dictionary<string, JsonElement?>(StringComparer.Ordinal);
            var asm = typeof(HardwareProfiles).Assembly;
            var res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("." + file, StringComparison.OrdinalIgnoreCase));
            if (res == null) { AppLogger.Warning("Hardware profiles: missing " + file); return index; }
            try
            {
                using var stream = asm.GetManifestResourceStream(res)!;
                using var gz = new GZipStream(stream, CompressionMode.Decompress);
                using var doc = JsonDocument.Parse(gz);
                foreach (var r in doc.RootElement.EnumerateArray())
                {
                    if (!r.TryGetProperty(field, out var v)) continue;
                    string cat = field == "alias" ? "cpu" : Text(r, "category");
                    var names = v.ValueKind == JsonValueKind.Array
                        ? v.EnumerateArray().Select(e => field == "alias" ? e.GetString() ?? "" : Norm(e.GetString())).Distinct()
                        : new[] { field == "alias" ? v.GetString() ?? "" : Norm(v.GetString()) };
                    var copy = r.Clone();
                    foreach (var name in names)
                    {
                        if (name.Length == 0) continue;
                        string id = cat + ":" + name;
                        if (!index.TryAdd(id, copy)) index[id] = null;   // ambiguous
                    }
                }
            }
            catch (Exception e) { index.Clear(); AppLogger.Warning(e, "Hardware profiles " + file); }
            return index;
        }

        private static readonly Lazy<Dictionary<string, JsonElement?>> Cpus = new(() => Index("cpu_profiles.json.gz", "alias"));
        private static readonly Lazy<Dictionary<string, JsonElement?>> Parts = new(() => Index("component_profiles.json.gz", "mpn"));
        private static readonly Lazy<Dictionary<string, JsonElement?>> Refs = new(() => Index("manufacturer_profiles.json.gz", "aliases"));

        public static JsonElement? Cpu(string? model) => Cpus.Value.GetValueOrDefault("cpu:" + CpuKey(model));
        public static JsonElement? Reference(string category, string? model) => Refs.Value.GetValueOrDefault(category + ":" + Norm(model));
        public static JsonElement? Part(string category, string? partNumber) => Parts.Value.GetValueOrDefault(category + ":" + Norm(partNumber));

        /// <summary>The processor profile merged over the entry of the old database (its other fields are kept). The shared
        /// entry is never changed: a copy is returned.</summary>
        internal static CpuSpec? MergeCpu(string model, CpuSpec? legacy)
        {
            string key = CpuKey(model);
            if (string.IsNullOrWhiteSpace(model) || !key.Any(char.IsDigit)) return legacy;
            if (Cpu(model) is not JsonElement r) return legacy;
            // a name that says Intel never takes an AMD profile (and the other way)
            if ((model.Contains("Intel", StringComparison.OrdinalIgnoreCase) && Text(r, "manufacturer") != "Intel") ||
                (model.Contains("AMD", StringComparison.OrdinalIgnoreCase) && Text(r, "manufacturer") != "AMD")) return legacy;

            var spec = legacy == null ? new CpuSpec() : JsonSerializer.Deserialize<CpuSpec>(JsonSerializer.Serialize(legacy))!;
            if (legacy == null)
            {
                spec.Name = Text(r, "name");
                spec.Key = Norm(spec.Name);
                spec.ModelToken = key;
                spec.Manufacturer = Text(r, "manufacturer");
            }
            spec.Cores = (int?)Number(r, "cores") ?? spec.Cores;
            spec.Threads = (int?)Number(r, "threads") ?? spec.Threads;
            spec.BaseClockGhz = Number(r, "base_ghz") ?? Number(r, "p_base_ghz") ?? spec.BaseClockGhz;
            spec.BoostClockGhz = Number(r, "boost_ghz") ?? Number(r, "p_boost_ghz") ?? spec.BoostClockGhz;
            spec.ProcessorBasePowerW = Number(r, "base_power_w");
            spec.MaximumTurboPowerW = Number(r, "turbo_power_w");
            spec.MaxOperatingC = Number(r, "max_operating_c");
            spec.ProfileSource = Text(r, "source");
            spec.ProfileUrl = Text(r, "source_url");
            // TjMax only as the maker gives it (Tcase / TVB values are not TjMax and are not in this field)
            if (Number(r, "tjmax_c") is double tj && tj is >= 60 and <= 115) spec.TjMaxC = tj;
            spec.TdpW = Number(r, "tdp_w") ?? Number(r, "base_power_w") ?? spec.TdpW;
            if (Text(r, "socket") != "") spec.Socket = Text(r, "socket");
            if (Text(r, "series") != "" && spec.Series == "") spec.Series = Text(r, "series");
            if (Text(r, "igpu") != "" && spec.IgpuModel == "") spec.IgpuModel = Text(r, "igpu");
            return spec;
        }

        /// <summary>The reference limits of a desktop NVIDIA chip (data sheet): the highest GPU temperature and the board
        /// power. Null for laptop chips and for anything not in the list — those limits do not apply to them.</summary>
        public static (double MaxC, double Watts)? GpuReference(string? name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Contains("Laptop", StringComparison.OrdinalIgnoreCase)
                || name.Contains("Mobile", StringComparison.OrdinalIgnoreCase) || name.Contains("Max-Q", StringComparison.OrdinalIgnoreCase)) return null;
            if (Reference("gpu", name) is not JsonElement r || Number(r, "max_gpu_c") is not double max) return null;
            return (max, Number(r, "reference_w") ?? 0);
        }

        /// <summary>What a drive's maker states for its model: endurance (TBW), recording (CMR / SMR), RPM, operating
        /// temperatures. Null when the exact model is not in the list. TBW is a warranty figure, not a failure point.</summary>
        public static StorageReference? StorageRef(string? model)
        {
            if (string.IsNullOrWhiteSpace(model)) return null;
            // Seagate reports the model with its build suffix ("ST2000DM008-2FR102"): the part before it is the model
            var r = Reference("storage", model)
                    ?? Reference("storage", Regex.Replace(model.Trim(), @"^(ST\d+[A-Z]{2}\d{3})-\w+$", "$1", RegexOptions.IgnoreCase));
            if (r is not JsonElement found) return null;
            var rr = found;
            return new StorageReference(Text(rr, "name"), Number(rr, "tbw"), Text(rr, "recording"), Number(rr, "rpm"),
                                        Number(rr, "operating_min_c"), Number(rr, "operating_max_c"), Text(rr, "source_url"));
        }
    }

    public sealed record StorageReference(string Name, double? Tbw, string Recording, double? Rpm, double? MinC, double? MaxC, string Url);
}
