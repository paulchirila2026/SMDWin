namespace SMDWin.Models
{
    /// <summary>
    /// 21.12: one way to say how a test ended, for every test (stress, benchmark, memory, storage, self-test). "Unavailable"
    /// and "Unsupported" are never "Passed": a test that could not look is not a test that found nothing.
    /// </summary>
    public enum TestOutcome
    {
        Passed,
        Failed,
        Partial,        // ran, but part of it gave no result
        Cancelled,      // stopped by the user
        TimedOut,
        ThermalStop,    // stopped by the temperature guard
        Unsupported,    // this hardware / Windows cannot run it
        Unavailable,    // the data it needs could not be read (no sensor, no SMART, log not readable)
        InternalError,  // SMDWin itself failed
    }

    public static class TestOutcomeExt
    {
        public static bool IsConclusive(this TestOutcome o) => o is TestOutcome.Passed or TestOutcome.Failed;
        public static bool IsPass(this TestOutcome o) => o == TestOutcome.Passed;
    }
}
