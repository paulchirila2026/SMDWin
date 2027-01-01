using System;

namespace SMDWin.Services
{
    /// <summary>
    /// Does the battery fill as fast as the power that goes into it? It adds up the energy of this charging session and compares it with what
    /// the percentage gained. At least 8 minutes and 8 % of the capacity must have gone in, and less than a third of it show up, before the
    /// battery is called suspect: the first percent after an empty battery often comes late.
    /// </summary>
    public sealed class ChargeProgress
    {
        private DateTime _start, _last;
        private int _startPct = -1;
        private double _wh;

        /// <returns>true when power goes in but the percentage does not follow</returns>
        public bool Add(DateTime utc, bool charging, double watts, int percent, double fullWh)
        {
            // stopped, or a gap between readings (sleep, another page): a new session
            if (!charging || watts <= 0 || percent < 0 || percent >= 80 || fullWh <= 5 || (_startPct >= 0 && ((utc - _last).TotalMinutes > 3 || percent < _startPct)))
            {
                _startPct = -1; _wh = 0;
                if (!charging || watts <= 0 || percent < 0 || percent >= 80 || fullWh <= 5) return false;
            }
            if (_startPct < 0) { _start = _last = utc; _startPct = percent; return false; }
            _wh += watts * (utc - _last).TotalHours;
            _last = utc;
            double expected = 100.0 * _wh / fullWh;
            return (utc - _start).TotalMinutes >= 8 && expected >= 8 && percent - _startPct < expected / 3;
        }
    }
}
