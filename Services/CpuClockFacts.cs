using System;
using System.Text.RegularExpressions;

namespace SMDWin.Services
{
    /// <summary>
    /// The ONE rule for "the processor clock stays on one value — is that a stuck sensor?", used by all three places that check
    /// it (the LHM sensor reader, the throttle detector, the self-test). Before, each had its own rule, and the sensor reader
    /// rebuilt every sensor when it guessed wrong (temperature gaps, stutters) on processors whose clock is fixed by design.
    /// A steady clock is NOT suspicious when:
    ///   • the processor has no turbo (Pentium B950, Core i3-7100U…: the clock is its base clock, always);
    ///   • the processor is hybrid (performance + efficient cores): Windows' clock counter follows one kind of core and often
    ///     stays still while the other kind does the work.
    /// </summary>
    public static class CpuClockFacts
    {
        private static readonly Lazy<(bool NoTurbo, bool Hybrid, string Name)> _facts = new(() =>
        {
            string name = "";
            try
            {
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
                name = (k?.GetValue("ProcessorNameString") as string ?? "").Trim();
            }
            catch (Exception ex) { AppLogger.Debug($"CpuClockFacts: {ex.Message}"); }
            CpuSpec? spec = null;
            try { spec = HardwareDatabaseService.LookupCpu(name); } catch (Exception ex) { AppLogger.Debug($"CpuClockFacts DB: {ex.Message}"); }
            var r = Classify(name, spec?.BaseClockGhz, spec?.BoostClockGhz, spec != null);
            AppLogger.Info("CPU clock facts: {0} — no turbo={1}, hybrid={2} (database: {3})", name, r.NoTurbo, r.Hybrid, spec != null ? "yes" : "no");
            return (r.NoTurbo, r.Hybrid, name);
        });

        /// <summary>True when a clock that does not move is normal for this processor (no stuck-sensor warning, no sensor restart).</summary>
        public static bool SteadyClockIsNormal => _facts.Value.NoTurbo || _facts.Value.Hybrid;
        public static bool NoTurbo => _facts.Value.NoTurbo;
        public static bool Hybrid => _facts.Value.Hybrid;

        private static readonly Regex RxOldNoTurbo = new(
            @"Pentium\(R\)\s+CPU\s+[A-Z]?\d|Celeron\(R\)\s+CPU\s+[A-Z]?\d|Pentium\(R\)\s+Dual|Celeron\(R\)\s+[A-Z]?\d{3,4}[A-Z]?\b|" +
            @"Core\(TM\)\s+i3-[2-7]\d{3}[MUY]?\b|Core\(TM\)2|Athlon|Sempron|AMD\s+[AE]\d-\d{4}",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex RxHybrid = new(
            @"1[2-4]th\s+Gen\s+Intel.*Core.*i[3579]-1[2-4]\d{2,3}[A-Z]*|Core\(TM\)\s+Ultra|Core\s+Ultra|Intel\(R\)\s+Core\(TM\)\s+[3579]\s+\d{3}|" +
            @"i[3579]-1[2-4]\d{2,3}(?:H|HX|P|U|K|KF)?\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // desktop 12th–14th gen chips without efficient cores (i3-12100, i5-12400, i5-13400F has E-cores…): the non-K i3 and
        // the i5-12400/12500/12600 (non-K) are performance-cores only
        private static readonly Regex RxNotHybrid = new(@"i3-1[2-4]100|i5-12[456]00(?!K)|i3-1[2-4]300", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>Turbo: confirmed present, confirmed absent, or not known.</summary>
        public enum Turbo { Unknown, Present, Absent }

        /// <summary>20.12 (HardwareDB 1.0): three states. The database decides only when it gives a boost clock — a missing
        /// boost in a profile means "not given", not "no turbo" (it used to be taken as proof of no turbo).</summary>
        public static Turbo TurboState(double? baseGhz, double? boostGhz, bool inDatabase)
        {
            if (!inDatabase || boostGhz is null or <= 0) return Turbo.Unknown;
            return baseGhz is > 0 && boostGhz <= baseGhz + 0.05 ? Turbo.Absent : Turbo.Present;
        }

        /// <summary>Pure rule (tested): the database wins when it states the boost clock; otherwise the name rules decide.</summary>
        public static (bool NoTurbo, bool Hybrid) Classify(string name, double? baseGhz, double? boostGhz, bool inDatabase)
        {
            name ??= "";
            var t = TurboState(baseGhz, boostGhz, inDatabase);
            bool noTurbo = t != Turbo.Unknown
                ? t == Turbo.Absent
                : !CpuTurbo.Has(name) || RxOldNoTurbo.IsMatch(name);   // the same name list the Turbo button uses, plus older AMD
            bool hybrid = RxHybrid.IsMatch(name) && !RxNotHybrid.IsMatch(name);
            return (noTurbo, hybrid);
        }
    }
}
