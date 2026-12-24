using System.Collections.Generic;
using System.Linq;

namespace SMDWin.Services
{
    /// <summary>
    /// What the Health window says on top: how many checks need attention, how many were not tested, how many are fine.
    /// There is no percentage: a Windows that is not activated and a dead battery cannot be added up into one honest figure.
    /// </summary>
    public static class HealthSummary
    {
        public enum State { Problem, Check, NotTested, Fine, Ignored }

        public readonly record struct Tally(int Problems, int ToCheck, int NotTested, int Fine)
        {
            public int NeedAttention => Problems + ToCheck;
            public int Total => Problems + ToCheck + NotTested + Fine;
        }

        public static Tally Count(IEnumerable<State> checks)
        {
            var l = checks.ToList();
            return new Tally(l.Count(s => s == State.Problem), l.Count(s => s == State.Check), l.Count(s => s == State.NotTested), l.Count(s => s == State.Fine));
        }

        /// <summary>The place of a card in its column: problems first, then what is to be checked, then the missing tests, then what is fine.</summary>
        public static int Rank(IEnumerable<State> checks)
        {
            var t = Count(checks);
            return t.Problems > 0 ? 0 : t.ToCheck > 0 ? 1 : t.NotTested > 0 ? 2 : t.Total > 0 ? 3 : 4;
        }
    }
}
