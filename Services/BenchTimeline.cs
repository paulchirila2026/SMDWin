using System;
using System.Collections.Generic;
using System.Linq;

namespace SMDWin.Services
{
    /// <summary>
    /// The phases of a benchmark run and how long each took, kept apart from the cards they are shown on. 19.12 report: the
    /// cooling pause and the graphics test both used card 3, the first interval named "Graphics" was kept (the 10 s pause)
    /// and the ~39 s of the real graphics test were lost. Here every phase is its own interval, the pause included, an
    /// interval still open when the run is stopped is closed as incomplete, and the intervals add up to the whole run.
    /// The clock is passed in, so tests can drive it.
    /// </summary>
    public sealed class BenchTimeline
    {
        public sealed record Interval(string Phase, double Start, double End, bool Complete)
        {
            public double Seconds => Math.Max(0, End - Start);
        }

        private readonly Func<double> _now;
        private readonly List<Interval> _done = new();
        private string? _phase;
        private double _start;

        public BenchTimeline(Func<double> nowSeconds) { _now = nowSeconds; }

        public IReadOnlyList<Interval> Intervals => _done;
        public string? Current => _phase;

        /// <summary>Starts a phase; the same phase again keeps running (a new sub-step of it is not a new interval).</summary>
        public void Begin(string phase)
        {
            if (phase == _phase) return;
            Close(true);
            _phase = phase;
            _start = _now();
        }

        /// <summary>Closes the phase that runs: complete when the run finished it, incomplete when the run was stopped.</summary>
        public void Close(bool complete)
        {
            if (_phase == null) return;
            _done.Add(new Interval(_phase, _start, _now(), complete));
            _phase = null;
        }

        /// <summary>Seconds per phase, in the order the phases first ran; a phase that ended incomplete is marked.</summary>
        public List<(string Step, double Seconds)> Totals()
        {
            var order = new List<string>();
            foreach (var i in _done) if (!order.Contains(i.Phase)) order.Add(i.Phase);
            return order.Select(p =>
            {
                var parts = _done.Where(i => i.Phase == p).ToList();
                string name = parts.Any(i => !i.Complete) ? p + " (incomplete)" : p;
                return (name, parts.Sum(i => i.Seconds));
            }).ToList();
        }

        /// <summary>The sum of all intervals: it explains the whole run, pauses included.</summary>
        public double Total => _done.Sum(i => i.Seconds);
    }
}
