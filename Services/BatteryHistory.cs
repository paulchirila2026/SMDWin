using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace SMDWin.Services
{
    /// <summary>
    /// The charge of the battery over the last three days. Windows keeps it by itself and gives it in "powercfg /batteryreport /xml" (RecentUsage),
    /// so the chart has something to show the first time SMD Win runs on a laptop. The readings of this session are added at the end.
    /// </summary>
    internal static class BatteryHistory
    {
        /// <param name="Ac">on the charger from this moment to the next one</param>
        internal sealed record Point(DateTime T, double Pct, bool Ac);

        private static readonly object _lock = new();
        private static readonly List<Point> _live = new();
        private static List<Point> _windows = new();
        private static DateTime _readAt = DateTime.MinValue;

        /// <summary>One reading of this session: kept when the charge or the charger changed, otherwise once every 5 minutes.</summary>
        internal static void Add(DateTime t, int pct, bool ac)
        {
            if (pct is < 0 or > 100) return;
            lock (_lock)
            {
                if (_live.Count > 0 && _live[^1] is { } l && l.Ac == ac && Math.Abs(l.Pct - pct) < 1 && (t - l.T).TotalMinutes < 5) return;
                _live.Add(new(t, pct, ac));
                if (_live.Count > 3000) _live.RemoveRange(0, 500);
            }
        }

        /// <summary>Asks Windows again, at most every 30 minutes (about a second of work: not on the UI thread).</summary>
        /// <returns>true when there is something new</returns>
        internal static bool Refresh()
        {
            if ((DateTime.UtcNow - _readAt).TotalMinutes < 30) return false;
            _readAt = DateTime.UtcNow;
            string xml = BatteryReport.ReadXml();
            if (xml.Length == 0) return false;
            var p = Parse(xml);
            AppLogger.Info("Battery history from Windows: {0} points{1}", p.Count, p.Count > 0 ? $", from {p[0].T:yyyy-MM-dd HH:mm}" : "");
            lock (_lock) _windows = p;
            return p.Count > 0;
        }

        /// <summary>The points of the last hours, oldest first: Windows' own up to the first reading of this session, then the session.</summary>
        internal static List<Point> Last(double hours, DateTime now)
        {
            lock (_lock) return Join(_windows, _live, now.AddHours(-hours), now);
        }

        internal static List<Point> Join(IReadOnlyList<Point> windows, IReadOnlyList<Point> live, DateTime from, DateTime now)
        {
            DateTime cut = live.Count > 0 ? live[0].T : DateTime.MaxValue;
            var all = windows.Where(p => p.T < cut && p.T <= now).Concat(live.Where(p => p.T <= now)).OrderBy(p => p.T).ToList();
            int first = all.FindIndex(p => p.T >= from);
            if (first < 0) return new();
            var list = all.Skip(first).ToList();
            // the line starts at the left edge: the value there, between the last point before it and the first after it
            if (first > 0)
            {
                var (a, b) = (all[first - 1], all[first]);
                double span = (b.T - a.T).TotalSeconds;
                double k = span > 0 ? (from - a.T).TotalSeconds / span : 0;
                list.Insert(0, new(from, a.Pct + (b.Pct - a.Pct) * k, a.Ac));
            }
            return list;
        }

        /// <summary>Time on battery and on the charger between the points.</summary>
        internal static (TimeSpan Battery, TimeSpan Charger) Times(IReadOnlyList<Point> pts)
        {
            TimeSpan bat = TimeSpan.Zero, ac = TimeSpan.Zero;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                var d = pts[i + 1].T - pts[i].T;
                if (pts[i].Ac) ac += d; else bat += d;
            }
            return (bat, ac);
        }

        internal static List<Point> Parse(string xml)
        {
            var list = new List<Point>();
            try
            {
                var usage = XDocument.Parse(xml).Descendants().FirstOrDefault(x => x.Name.LocalName == "RecentUsage");
                if (usage == null) return list;
                foreach (var e in usage.Elements())
                {
                    string A(string name) => e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? "";
                    DateTime t;
                    if (DateTime.TryParse(A("LocalTimestamp"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var local)) t = local;
                    else if (DateTime.TryParse(A("Timestamp"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var utc)) t = utc;
                    else continue;
                    if (!double.TryParse(A("ChargeCapacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out double now)
                        || !double.TryParse(A("FullChargeCapacity"), NumberStyles.Float, CultureInfo.InvariantCulture, out double full) || full <= 0) continue;
                    string ac = A("Ac");
                    list.Add(new(DateTime.SpecifyKind(t, DateTimeKind.Unspecified), Math.Clamp(100 * now / full, 0, 100), ac == "1" || ac.Equals("true", StringComparison.OrdinalIgnoreCase)));
                }
            }
            catch (Exception ex) { AppLogger.Debug($"BatteryHistory.Parse: {ex.Message}"); }
            return list.OrderBy(p => p.T).ToList();
        }
    }
}
