using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SMDWin.Services
{
    /// <summary>
    /// 21.12: what the four component marks (processor, memory, storage, graphics; 1–10 scale, 6 = a PC of a few years ago)
    /// mean for three kinds of use, which part holds the PC back, and how this run compares with the earlier runs on this PC.
    ///
    /// Use marks are weighted geometric means — one very weak part pulls the mark down more than an average would:
    ///  - Office:      processor single-thread-ish work, storage response and memory matter; graphics hardly at all;
    ///  - Gaming:      graphics first, then processor and memory;
    ///  - Workstation: processor (all cores) and memory first, then storage, then graphics.
    /// The formula has a version: marks of different versions are not compared.
    /// </summary>
    public static class BenchmarkProfiles
    {
        public const int FormulaVersion = 1;

        public sealed record UseMarks(double? Office, double? Gaming, double? Workstation);

        //                                          cpu   ram   disk  gpu
        private static readonly double[] WOffice = { 0.35, 0.25, 0.35, 0.05 };
        private static readonly double[] WGaming = { 0.25, 0.15, 0.10, 0.50 };
        private static readonly double[] WWork   = { 0.45, 0.25, 0.20, 0.10 };

        public static UseMarks Uses(double? cpu, double? ram, double? disk, double? gpu)
        {
            var m = new[] { cpu, ram, disk, gpu };
            return new UseMarks(Weighted(m, WOffice), Weighted(m, WGaming), Weighted(m, WWork));
        }

        private static double? Weighted(double?[] marks, double[] w)
        {
            double sumW = 0, sumLog = 0;
            for (int i = 0; i < 4; i++)
            {
                if (marks[i] is not double v || v <= 0) { if (w[i] >= 0.2) return null; continue; }   // a main part missing: no mark
                sumW += w[i]; sumLog += w[i] * Math.Log(v);
            }
            return sumW <= 0 ? null : Math.Round(Math.Exp(sumLog / sumW), 1);
        }

        /// <summary>The part clearly weaker than the others (under 75 % of the median of the four), or -1.</summary>
        public static int Bottleneck(double?[] marks)
        {
            var have = marks.Select((m, i) => (m, i)).Where(x => x.m is double).Select(x => (v: x.m!.Value, x.i)).ToList();
            if (have.Count < 3) return -1;
            var sorted = have.Select(x => x.v).OrderBy(v => v).ToList();
            double median = (sorted[sorted.Count / 2] + sorted[(sorted.Count - 1) / 2]) / 2;
            var low = have.OrderBy(x => x.v).First();
            return low.v < median * 0.75 ? low.i : -1;
        }

        // ── history of the Benchmark page runs on this PC ─────────────────────────────────────────────────────────────────
        public sealed class Run
        {
            public DateTime When { get; set; }
            public int Version { get; set; }
            public string Outcome { get; set; } = "";
            public double? General { get; set; }
            public double?[] Marks { get; set; } = new double?[4];
            public string Cpu { get; set; } = "";
            public string Gpu { get; set; } = "";
        }

        private static string FilePath => AppPaths.Data("Benchmark", "history.json");

        public static List<Run> Load()
        {
            try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<List<Run>>(File.ReadAllText(FilePath)) ?? new() : new(); }
            catch (Exception ex) { AppLogger.Debug($"Benchmark history: {ex.Message}"); return new(); }
        }

        public static void Add(Run r)
        {
            try
            {
                var all = Load();
                all.Add(r);
                if (all.Count > 30) all = all.Skip(all.Count - 30).ToList();
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "Benchmark history save"); }
        }

        /// <summary>The earlier complete runs with the same formula and the same processor and graphics card.</summary>
        public static List<Run> Comparable(string cpu, string gpu) =>
            Load().Where(r => r.Version == FormulaVersion && r.Outcome == "Completed" && r.General is double
                              && string.Equals(r.Cpu, cpu, StringComparison.OrdinalIgnoreCase)
                              && string.Equals(r.Gpu, gpu, StringComparison.OrdinalIgnoreCase)).ToList();

        /// <summary>How much the general mark varies between runs: (max − min) / mean in %, or null with fewer than 2 runs.</summary>
        public static double? VariationPct(IEnumerable<double> generals)
        {
            var g = generals.ToList();
            if (g.Count < 2 || g.Average() <= 0) return null;
            return Math.Round(100 * (g.Max() - g.Min()) / g.Average(), 1);
        }
    }
}
