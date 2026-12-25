using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace SMDWin.Services
{
    /// <summary>
    /// The answer of "w32tm /query /status", read by the ORDER of its lines and by its numbers: the words are translated in every Windows language
    /// (Leap Indicator / Sprungindikator …), the order and the numbers are not.
    ///   1 leap indicator (3 = not synchronized) · 2 stratum (0 = no source) · 3 precision · 4–5 delays · 6 reference · 7 last successful sync ·
    ///   8 source · 9 poll interval
    /// </summary>
    internal static class ClockStatus
    {
        internal enum Kind { Unknown, NeverSynced, OwnClockOnly, Synced }

        internal static (Kind Kind, DateTime? Last) Parse(string output, params CultureInfo[] cultures)
        {
            var lines = output.Split('\n').Select(l => l.Trim()).Where(l => l.Contains(':')).ToList();
            if (lines.Count < 8 || Number(lines[0]) is not int leap || Number(lines[1]) is not int stratum) return (Kind.Unknown, null);
            if (leap == 3 || stratum == 0) return (Kind.NeverSynced, null);
            // Windows does not translate the names of its own clocks: nothing outside this PC was asked
            if (lines[7].Contains("Local CMOS Clock", StringComparison.OrdinalIgnoreCase) || lines[7].Contains("Free-running System Clock", StringComparison.OrdinalIgnoreCase))
                return (Kind.OwnClockOnly, null);
            string when = Value(lines[6]);
            foreach (var c in cultures)
                if (DateTime.TryParse(when, c, DateTimeStyles.AllowWhiteSpaces, out var t)) return (Kind.Synced, t);
            return (Kind.Synced, null);
        }

        private static string Value(string line) => line[(line.IndexOf(':') + 1)..].Trim();
        private static int? Number(string line) => Regex.Match(Value(line), @"^\d+") is { Success: true } m ? int.Parse(m.Value, CultureInfo.InvariantCulture) : null;

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int GetUserDefaultLocaleName(System.Text.StringBuilder name, int size);

        /// <summary>w32tm writes the date in the format of the Windows account, not in the one SMD Win shows its numbers in.</summary>
        internal static CultureInfo[] WindowsCultures()
        {
            var list = new List<CultureInfo>();
            try { var sb = new System.Text.StringBuilder(85); if (GetUserDefaultLocaleName(sb, sb.Capacity) > 0) list.Add(CultureInfo.GetCultureInfo(sb.ToString())); }
            catch (Exception ex) { AppLogger.Swallowed(ex); }
            list.Add(CultureInfo.InstalledUICulture); list.Add(CultureInfo.CurrentCulture); list.Add(CultureInfo.InvariantCulture);
            return list.ToArray();
        }
    }
}
