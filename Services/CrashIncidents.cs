using System;
using System.Collections.Generic;
using System.Linq;

namespace SMDWin.Services
{
    /// <summary>
    /// S174 — the BSOD / Crash page logic, without the UI (tested).
    /// 1) The same crash is seen by up to three sources: the minidump, the BugCheck / blue screen event and the Kernel-Power 41
    ///    "unexpected shutdown" after the restart. Events closer than 2 minutes are ONE incident (rule R4) — the page counted
    ///    one blue screen three times.
    /// 2) The verdict follows the knowledge base rules: the same (non-generic) driver in ≥ 2 dumps → that driver (R2); a code the
    ///    documentation ties to hardware → hardware (R3); ≥ 2 different codes close together with no common driver → probably
    ///    memory or power (R1, Paul's rule from the shop — "probably", with the number of crashes it rests on); one crash → what
    ///    the code means, said as a single, possibly random event.
    /// </summary>
    public static class CrashIncidents
    {
        public enum RawKind { Dump, BlueScreenEvent, UnexpectedShutdown, HardwareFatal }

        public sealed record Raw(DateTime Time, RawKind Kind, string? Code = null, string? Culprit = null, bool CulpritGeneric = false, object? Tag = null);

        public sealed class Incident
        {
            public DateTime Time;
            public bool BlueScreen;          // a dump or a blue screen event
            public bool HardwareFatal;
            public string? Code;             // "0x00000050" or a name
            public string? Culprit;          // a non-generic driver, when the dump names one
            public object? Dump;             // the CrashEntry, when there is a minidump
            public int Sources;              // how many events were joined
            public BsodKnowledge.Entry? Entry => BsodKnowledge.Find(Code);
            public DateTime Day => Time.Date;
        }

        public static List<Incident> Build(IEnumerable<Raw> raws)
        {
            var list = new List<Incident>();
            Incident? cur = null; DateTime last = DateTime.MinValue; bool curHasShutdown = false;
            foreach (var r in raws.OrderBy(x => x.Time))
            {
                // every Kernel-Power 41 is a shutdown of its own (one per start): two of them 2 minutes apart are two, not one
                if (cur == null || (r.Time - last).TotalMinutes > 2 || (r.Kind == RawKind.UnexpectedShutdown && curHasShutdown))
                {
                    cur = new Incident { Time = r.Time };
                    list.Add(cur);
                    curHasShutdown = false;
                }
                last = r.Time;
                if (r.Kind == RawKind.UnexpectedShutdown) curHasShutdown = true;
                cur.Sources++;
                switch (r.Kind)
                {
                    case RawKind.Dump:
                        cur.BlueScreen = true; cur.Dump ??= r.Tag;
                        if (!string.IsNullOrWhiteSpace(r.Code)) cur.Code = r.Code;           // the dump wins over the event text
                        if (!r.CulpritGeneric && !string.IsNullOrWhiteSpace(r.Culprit)) cur.Culprit = r.Culprit;
                        if (cur.Time > r.Time) cur.Time = r.Time;
                        break;
                    case RawKind.BlueScreenEvent:
                        cur.BlueScreen = true;
                        if (cur.Code == null && !string.IsNullOrWhiteSpace(r.Code)) cur.Code = r.Code;
                        break;
                    case RawKind.HardwareFatal: cur.HardwareFatal = true; break;
                }
            }
            list.Reverse();   // newest first
            return list;
        }

        public enum VerdictKind { Stable, ShutdownsOnly, Driver, Hardware, DifferentCodes, Single, SameCode }
        public enum Confidence { High, Medium, Low }

        public sealed record Verdict(VerdictKind Kind, Confidence Confidence, int BlueScreens, int Shutdowns, string? Culprit = null,
                                     int CulpritCount = 0, BsodKnowledge.Entry? Entry = null, int DistinctCodes = 0, TimeSpan? Span = null,
                                     DateTime? Last = null, int WorstDayCount = 0, DateTime? WorstDay = null);

        public static Verdict Diagnose(IReadOnlyList<Incident> incidents)
        {
            var bs = incidents.Where(i => i.BlueScreen || i.HardwareFatal).ToList();
            var sh = incidents.Where(i => !i.BlueScreen && !i.HardwareFatal).ToList();
            var worst = sh.GroupBy(i => i.Day).OrderByDescending(g => g.Count()).FirstOrDefault();
            int worstN = worst?.Count() ?? 0; DateTime? worstDay = worst?.Key;

            if (bs.Count == 0)
                return sh.Count == 0 ? new Verdict(VerdictKind.Stable, Confidence.High, 0, 0)
                                     : new Verdict(VerdictKind.ShutdownsOnly, sh.Count >= 3 ? Confidence.Medium : Confidence.Low, 0, sh.Count,
                                                   Last: sh.Max(i => i.Time), WorstDayCount: worstN, WorstDay: worstDay);

            DateTime lastB = bs.Max(i => i.Time);
            // R2: the same named driver in ≥ 2 crashes
            var drv = bs.Where(i => i.Culprit != null).GroupBy(i => i.Culprit!, StringComparer.OrdinalIgnoreCase)
                        .OrderByDescending(g => g.Count()).FirstOrDefault();
            if (drv != null && drv.Count() >= 2)
                return new Verdict(VerdictKind.Driver, drv.Count() >= 3 ? Confidence.High : Confidence.Medium, bs.Count, sh.Count,
                                   drv.Key, drv.Count(), Last: lastB, WorstDayCount: worstN, WorstDay: worstDay);

            // R3: a code the documentation ties to hardware, or a fatal hardware (WHEA) event
            var hw = bs.FirstOrDefault(i => i.HardwareFatal || BsodKnowledge.IsHardware(i.Entry));
            if (hw != null)
                return new Verdict(VerdictKind.Hardware, Confidence.High, bs.Count, sh.Count, Entry: hw.Entry, Last: lastB,
                                   WorstDayCount: worstN, WorstDay: worstDay);

            var codes = bs.Select(i => i.Entry?.Code ?? i.Code).Where(c => !string.IsNullOrWhiteSpace(c))
                          .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // R1: ≥ 2 different codes within 7 days, no common driver
            var recent = bs.Where(i => (lastB - i.Time).TotalDays <= 7).ToList();
            int recentCodes = recent.Select(i => i.Entry?.Code ?? i.Code).Where(c => !string.IsNullOrWhiteSpace(c)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (recentCodes >= 2)
                return new Verdict(VerdictKind.DifferentCodes, recent.Count >= 3 ? Confidence.Medium : Confidence.Low, bs.Count, sh.Count,
                                   DistinctCodes: recentCodes, Span: recent.Max(i => i.Time) - recent.Min(i => i.Time), Last: lastB,
                                   WorstDayCount: worstN, WorstDay: worstDay);

            var entry = bs.OrderByDescending(i => i.Time).Select(i => i.Entry).FirstOrDefault(e => e != null);
            if (bs.Count >= 2 && codes.Count <= 1)
                return new Verdict(VerdictKind.SameCode, Confidence.Medium, bs.Count, sh.Count, Entry: entry, Last: lastB,
                                   WorstDayCount: worstN, WorstDay: worstDay);
            return new Verdict(VerdictKind.Single, Confidence.Low, bs.Count, sh.Count, Entry: entry, Last: lastB,
                               WorstDayCount: worstN, WorstDay: worstDay);
        }
    }
}
