using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SMDWin.Services
{
    public class CpuSpec
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("key")] public string Key { get; set; } = "";
        [JsonPropertyName("model_token")] public string ModelToken { get; set; } = "";
        [JsonPropertyName("manufacturer")] public string Manufacturer { get; set; } = "";
        [JsonPropertyName("series")] public string Series { get; set; } = "";
        [JsonPropertyName("cores")] public int? Cores { get; set; }
        [JsonPropertyName("threads")] public int? Threads { get; set; }
        [JsonPropertyName("base_clock_ghz")] public double? BaseClockGhz { get; set; }
        [JsonPropertyName("boost_clock_ghz")] public double? BoostClockGhz { get; set; }
        [JsonPropertyName("l2_cache_mb")] public double? L2CacheMb { get; set; }
        [JsonPropertyName("l3_cache_mb")] public double? L3CacheMb { get; set; }
        [JsonPropertyName("tdp_w")] public double? TdpW { get; set; }
        [JsonPropertyName("socket")] public string Socket { get; set; } = "";
        [JsonPropertyName("microarchitecture")] public string Microarchitecture { get; set; } = "";
        [JsonPropertyName("lithography")] public string Lithography { get; set; } = "";
        [JsonPropertyName("igpu_model")] public string IgpuModel { get; set; } = "";
        [JsonPropertyName("memory_types")] public List<string> MemoryTypes { get; set; } = new();
        [JsonPropertyName("memory_channels")] public int? MemoryChannels { get; set; }
        [JsonPropertyName("release_year")] public int? ReleaseYear { get; set; }
        [JsonPropertyName("tjmax_c")] public double? TjMaxC { get; set; }
        // from the extended profiles (HardwareProfiles), when the maker gives them
        [JsonPropertyName("base_power_w")] public double? ProcessorBasePowerW { get; set; }
        [JsonPropertyName("turbo_power_w")] public double? MaximumTurboPowerW { get; set; }
        [JsonPropertyName("max_operating_c")] public double? MaxOperatingC { get; set; }
        [JsonPropertyName("source_ref")] public string ProfileSource { get; set; } = "";
        [JsonPropertyName("source_url")] public string ProfileUrl { get; set; } = "";
    }

    public class GpuSpec
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("key")] public string Key { get; set; } = "";
        [JsonPropertyName("model_token")] public string ModelToken { get; set; } = "";
        [JsonPropertyName("manufacturer")] public string Manufacturer { get; set; } = "";
        [JsonPropertyName("chipset_manufacturer")] public string ChipsetManufacturer { get; set; } = "";
        [JsonPropertyName("chipset")] public string Chipset { get; set; } = "";
        [JsonPropertyName("series")] public string Series { get; set; } = "";
        [JsonPropertyName("memory_gb")] public double? MemoryGb { get; set; }
        [JsonPropertyName("memory_type")] public string MemoryType { get; set; } = "";
        [JsonPropertyName("core_base_clock_mhz")] public double? CoreBaseClockMhz { get; set; }
        [JsonPropertyName("core_boost_clock_mhz")] public double? CoreBoostClockMhz { get; set; }
        [JsonPropertyName("memory_clock_mhz")] public double? MemoryClockMhz { get; set; }
        [JsonPropertyName("interface")] public string Interface { get; set; } = "";
        [JsonPropertyName("tdp_w")] public double? TdpW { get; set; }
        [JsonPropertyName("length_mm")] public double? LengthMm { get; set; }
        [JsonPropertyName("slot_width")] public double? SlotWidth { get; set; }
    }

    public class RamSpec
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("key")] public string Key { get; set; } = "";
        [JsonPropertyName("manufacturer")] public string Manufacturer { get; set; } = "";
        [JsonPropertyName("series")] public string Series { get; set; } = "";
        [JsonPropertyName("ram_type")] public string RamType { get; set; } = "";
        [JsonPropertyName("speed_mhz")] public double? SpeedMhz { get; set; }
        [JsonPropertyName("capacity_gb")] public double? CapacityGb { get; set; }
        [JsonPropertyName("modules_qty")] public int? ModulesQty { get; set; }
        [JsonPropertyName("module_capacity_gb")] public double? ModuleCapacityGb { get; set; }
        [JsonPropertyName("cas_latency")] public double? CasLatency { get; set; }
        [JsonPropertyName("ecc")] public string Ecc { get; set; } = "";
        [JsonPropertyName("form_factor")] public string FormFactor { get; set; } = "";
        [JsonPropertyName("timings")] public string Timings { get; set; } = "";
        [JsonPropertyName("voltage_v")] public double? VoltageV { get; set; }
    }

    public class StorageSpec
    {
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("key")] public string Key { get; set; } = "";
        [JsonPropertyName("manufacturer")] public string Manufacturer { get; set; } = "";
        [JsonPropertyName("series")] public string Series { get; set; } = "";
        [JsonPropertyName("capacity_gb")] public double? CapacityGb { get; set; }
        [JsonPropertyName("type")] public string Type { get; set; } = "";              // "SSD" / "HDD"
        [JsonPropertyName("storage_type")] public string StorageType { get; set; } = "";
        [JsonPropertyName("nvme")] public bool Nvme { get; set; }
        [JsonPropertyName("interface")] public string Interface { get; set; } = "";
        [JsonPropertyName("form_factor")] public string FormFactor { get; set; } = "";
    }

    public static class HardwareDatabaseService
    {
        private static List<CpuSpec>? _cpu;
        private static List<GpuSpec>? _gpu;
        private static List<RamSpec>? _ram;
        private static List<StorageSpec>? _storage;
        private static readonly object _lock = new();

        public static int CpuCount => Cpu.Count;
        public static int GpuCount => Gpu.Count;
        public static int RamCount => Ram.Count;
        public static int StorageCount => Storage.Count;

        public static List<CpuSpec> Cpu
        {
            get { lock (_lock) { return _cpu ??= LoadOrEmpty<CpuSpec>("cpu.json"); } }
        }
        public static List<GpuSpec> Gpu
        {
            get { lock (_lock) { return _gpu ??= LoadOrEmpty<GpuSpec>("gpu.json"); } }
        }
        public static List<RamSpec> Ram
        {
            get { lock (_lock) { return _ram ??= LoadOrEmpty<RamSpec>("ram.json"); } }
        }
        public static List<StorageSpec> Storage
        {
            get { lock (_lock) { return _storage ??= LoadOrEmpty<StorageSpec>("storage.json"); } }
        }

        public static void Reload()
        {
            lock (_lock) { _cpu = null; _gpu = null; _ram = null; _storage = null; }
        }

        private static string? FindEmbeddedResourceName(string fileName)
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            string suffix = "." + fileName;
            foreach (var name in asm.GetManifestResourceNames())
                if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                    return name;
            return null;
        }

        private static List<T> LoadOrEmpty<T>(string fileName)
        {
            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                var resourceName = FindEmbeddedResourceName(fileName);
                if (resourceName == null)
                {
                    AppLogger.Warning($"HardwareDatabaseService: {fileName} not found as embedded resource — lookups will return null (honest 'no data', never guessed).");
                    return new List<T>();
                }
                using var stream = asm.GetManifestResourceStream(resourceName);
                if (stream == null)
                {
                    AppLogger.Warning($"HardwareDatabaseService: {fileName} resource name found ({resourceName}) but stream is null — lookups will return null.");
                    return new List<T>();
                }
                using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
                var json = reader.ReadToEnd();
                var opts = new JsonSerializerOptions
                {
                    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
                };
                using var doc = JsonDocument.Parse(json);
                var result = new List<T>();
                int skipped = 0;
                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    try
                    {
                        var item = element.Deserialize<T>(opts);
                        if (item != null) result.Add(item);
                    }
                    catch (Exception exItem)
                    {
                        skipped++;
                        AppLogger.Debug($"HardwareDatabaseService.Load({fileName}): skipped 1 malformed entry — {exItem.Message}");
                    }
                }
                if (skipped > 0)
                    AppLogger.Warning($"HardwareDatabaseService.Load({fileName}): loaded {result.Count}, skipped {skipped} malformed entries");
                return result;
            }
            catch (Exception ex)
            {
                AppLogger.Warning(ex, $"HardwareDatabaseService.Load({fileName})");
                return new List<T>();
            }
        }

        // (R) / (TM) / ™ / ® are dropped before the key is built ("Intel(R) HD Graphics 620" = "Intel HD Graphics 620"); a ™ read
        // as a plain "T" glued to the brand ("AMD RadeonT 610M") too
        public static string NormalizeKey(string name) =>
            Regex.Replace(Regex.Replace(Regex.Replace(name ?? "", @"\((R|TM|C)\)|[™®©]", "", RegexOptions.IgnoreCase), @"(?<=Radeon|Iris|Core|Ryzen)T(?=\s)", ""),
                "[^A-Za-z0-9]", "").ToUpperInvariant();

        /// <summary>Extracts a short model "token" (e.g. "I5-4570", "RYZEN 5 5600X", "RX 570") from a long raw name
        /// (reported by WMI or from the database) — used as a fallback match when the full key is not found.</summary>
        public static string ExtractModelToken(string name)
        {
            // the suffix can end in a digit on laptop chips: i5-1035G1, i7-1165G7, i3-1115G4
            var m = Regex.Match(name, @"\b([iI][3579]-[0-9]{4,5}(?:[A-Za-z]{1,3}[0-9]?)?)\b");
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
            m = Regex.Match(name, @"\b(Ryzen\s+(?:3|5|7|9|Threadripper)\s*[A-Za-z]?\s*[0-9]{3,5}[A-Za-z]{0,3})\b", RegexOptions.IgnoreCase);
            if (m.Success) return Regex.Replace(m.Groups[1].Value.ToUpperInvariant(), @"\s+", " ");
            // Pentium / Celeron / Atom with a letter+number model (B950, N4000, P6200), AMD A-series APUs (A8-7410, A10-8700P)
            m = Regex.Match(name, @"(?:Pentium|Celeron|Atom)(?:\(R\))?\s+(?:CPU\s+)?(?:Silver\s+|Gold\s+)?([A-Z]?\d{3,4}[A-Z]?)\b", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
            m = Regex.Match(name, @"\b(A\d{1,2}-\d{4}[A-Z]?)\b", RegexOptions.IgnoreCase);
            if (m.Success) return m.Groups[1].Value.ToUpperInvariant();
            m = Regex.Match(name, @"\b((?:RTX|GTX|RX|GT|MX|Arc)\s*[0-9]{3,4}\s*[A-Za-z0-9]{0,4})\b", RegexOptions.IgnoreCase);
            if (m.Success) return Regex.Replace(m.Groups[1].Value.ToUpperInvariant(), @"\s+", " ");
            return "";
        }

        /// <summary>Looks up a CPU by the name reported by WMI (e.g. "Intel(R) Core(TM) i5-4570 CPU @ 3.20GHz").
        /// Returns null if NOTHING is found — the caller must treat null as "no data", not as an error, and must NOT guess.</summary>
        public static CpuSpec? LookupCpu(string wmiName)
        {
            if (string.IsNullOrWhiteSpace(wmiName)) return null;
            // 20.12 (HardwareDB 1.0): the old entry, then the extended profile over it (TjMax, base / turbo power, clocks)
            return HardwareProfiles.MergeCpu(wmiName, LegacyCpu(wmiName));
        }

        private static CpuSpec? LegacyCpu(string wmiName)
        {
            var key = NormalizeKey(wmiName);
            var exact = Cpu.FirstOrDefault(c => c.Key == key);
            if (exact != null) return exact;

            var token = ExtractModelToken(wmiName);
            if (string.IsNullOrEmpty(token)) return null;
            var tokenNorm = NormalizeKey(token);
            var byToken = Cpu.FirstOrDefault(c => NormalizeKey(c.ModelToken) == tokenNorm);
            if (byToken != null) return byToken;
            // 20.12: the token inside a longer name only when nothing model-like follows it — "I512400" must not find the
            // i5-12400F, "RYZEN55600" not the 5600X (the old Contains took the first one found)
            return Cpu.FirstOrDefault(c =>
            {
                int i = c.Key.IndexOf(tokenNorm, StringComparison.Ordinal);
                if (i < 0) return false;
                string rest = c.Key[(i + tokenNorm.Length)..];
                return rest.Length == 0 || rest.StartsWith("PROCESSOR", StringComparison.Ordinal) || rest.StartsWith("CPU", StringComparison.Ordinal)
                    || rest.StartsWith("WITH", StringComparison.Ordinal) || rest.StartsWith("APU", StringComparison.Ordinal);
            });
        }

        /// <summary>20.12 (HardwareDB 1.0): a RAM module by the part number SMBIOS reports — the exact part in the extended
        /// profiles first (one product, never an ambiguous code), then the old list. The profile describes the product
        /// (often a kit): compare the capacity PER MODULE with what SMBIOS says, and the speed is in MT/s.</summary>
        public static RamSpec? LookupRam(string partNumber)
        {
            if (string.IsNullOrWhiteSpace(partNumber)) return null;
            string key = NormalizeKey(partNumber);
            if (key.Length < 6) return null;
            if (HardwareProfiles.Part("ram", partNumber) is System.Text.Json.JsonElement e)
            {
                try
                {
                    var spec = e.Deserialize<RamSpec>();
                    if (spec != null)
                    {
                        spec.Key = key;
                        spec.SpeedMhz = HardwareProfiles.Number(e, "speed_mt_s") ?? spec.SpeedMhz;
                        return spec;
                    }
                }
                catch (JsonException ex) { AppLogger.Debug($"LookupRam profile: {ex.Message}"); }
            }
            return Ram.FirstOrDefault(r => r.Key.Contains(key));
        }

        public static GpuSpec? LookupGpu(string wmiName)
        {
            if (string.IsNullOrWhiteSpace(wmiName)) return null;
            var key = NormalizeKey(wmiName);
            var exact = Gpu.FirstOrDefault(g => g.Key == key);
            if (exact != null) return exact;

            var token = ExtractModelToken(wmiName);
            if (string.IsNullOrEmpty(token)) return null;
            var tokenNorm = NormalizeKey(token);
            return Gpu.FirstOrDefault(g => g.Key.Contains(tokenNorm) || NormalizeKey(g.ModelToken) == tokenNorm);
        }

        /// <summary>Looks up a disk (SSD/HDD) by model — used as a 4th source of truth for SSD/NVMe/HDD detection (next to
        /// BusType, SpindleSpeed and the name heuristics in HardwareService.cs) — if the exact model is in the database, the
        /// answer is certain, not a guess.</summary>
        /// <param name="sizeBytes">The size Windows gives, when known: a series exists in several sizes.</param>
        public static StorageSpec? LookupStorage(string model, ulong sizeBytes = 0)
        {
            if (string.IsNullOrWhiteSpace(model)) return null;
            var key = NormalizeKey(model);
            var exact = Storage.FirstOrDefault(s => s.Key == key);
            if (exact != null) return exact;
            // Partial match — disk models reported by WMI often have the manufacturer and capacity glued to the model
            // ("KINGSTON SA400S37480G"), so a two-way "Contains" catches more real cases.
            return Storage.FirstOrDefault(s => key.Contains(s.Key) || s.Key.Contains(key)) ?? BySeries(key, sizeBytes > 0 ? sizeBytes / 1e9 : CapacityIn(model));
        }

        /// <summary>The maker's code holds the series ("KINGSTON SKC3000S1024G" → KC3000, "Vi3000 … 2TB" → Vi3000), while the database has the
        /// shop name. A series counts only with letters and digits, in the same size, and a short one (A400) only next to its maker's name.</summary>
        private static StorageSpec? BySeries(string key, double gb)
        {
            if (gb <= 0) return null;
            StorageSpec? best = null; int bestLen = 0;
            foreach (var s in Storage)
            {
                string series = NormalizeKey(s.Series ?? "");
                if (series.Length < 4 || series.Length <= bestLen || !series.Any(char.IsLetter) || !series.Any(char.IsDigit) || !key.Contains(series, StringComparison.Ordinal)) continue;
                if (series.Length < 6 && !key.Contains(NormalizeKey(s.Manufacturer ?? ""), StringComparison.Ordinal)) continue;
                if (s.CapacityGb is not double c || c <= 0 || Math.Abs(c - gb) / gb > 0.08) continue;
                best = s; bestLen = series.Length;
            }
            return best;
        }

        /// <summary>The size written in a model name, in GB ("1024G", "2TB"); 0 when there is none.</summary>
        internal static double CapacityIn(string model)
        {
            var m = System.Text.RegularExpressions.Regex.Match(model, @"(?<!\d)(\d{1,4})\s?(TB|T|GB|G)(?![A-Z])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return 0;
            double n = double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            return m.Groups[2].Value.StartsWith("T", StringComparison.OrdinalIgnoreCase) ? n * 1000 : n;
        }
    }
}
