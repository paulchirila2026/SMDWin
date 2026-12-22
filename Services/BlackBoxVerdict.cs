using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;

namespace SMDWin.Services
{
    /// <summary>What an interrupted recording says: when it stopped, how, and which part stopped answering first.</summary>
    public static class BlackBoxVerdict
    {
        public enum Part { None, Gpu, Image, Cpu, Ram, Disk }
        public enum How { Freeze, Restart, BlueScreen, ProgramClosed }
        public enum Suspect { Unclear, GraphicsCard, VideoMemory, Processor, Memory, Disk, Heat, PowerSupply, HardwareReported }
        public enum Sure { Low, Medium, High }

        /// <summary>What Windows says about the same moment.</summary>
        public sealed record Windows(DateTime? NextStart, bool Unexpected, string? StopCode, int HardwareErrors, bool DisplayDriverReset);

        public sealed record Result(How How, Suspect Suspect, Sure Sure, Part First, double FirstBeforeSeconds, DateTime StoppedAt, TimeSpan Ran, string Stage,
            IReadOnlyList<(Part Part, double BeforeSeconds)> Parts, int SameStage, int Freezes);

        public static bool SameMachine(BlackBox.Header h) => string.IsNullOrEmpty(h.Machine) || MachineIdentity.IsThisMachine(h.Machine);

        // how long a part may stay silent before it counts as stopped: a heavy picture or a full pass over the memory takes a while
        private static double Limit(Part p) => p switch { Part.Ram => 4, Part.Disk => 3, _ => 1.5 };

        public static Result Judge(BlackBox.Session s, Windows w, IEnumerable<BlackBox.Session>? earlier = null)
        {
            var last = s.Last ?? new BlackBox.Sample { Time = s.Info.Started };
            var parts = new List<(Part Part, double Before)>();
            void Add(Part p, int age) { if (age >= 0) parts.Add((p, age / 1000.0)); }
            Add(Part.Gpu, last.GpuAge); Add(Part.Image, last.ImageAge); Add(Part.Cpu, last.CpuAge); Add(Part.Ram, last.RamAge); Add(Part.Disk, last.DiskAge);

            var stopped = parts.Where(p => p.Before > Limit(p.Part)).OrderByDescending(p => p.Before).ToList();
            var first = stopped.Count > 0 ? stopped[0] : (Part.None, 0.0);

            How how;
            if (w.StopCode != null) how = How.BlueScreen;
            else if (w.NextStart is not DateTime up || up < last.Time.AddSeconds(-5)) how = How.ProgramClosed;   // Windows never stopped
            else how = (up - last.Time).TotalSeconds < 45 ? How.Restart : How.Freeze;   // back within seconds = it restarted by itself; later = somebody had to switch it off

            var recent = s.Samples.Where(x => (last.Time - x.Time).TotalSeconds <= 30).ToList();
            float cpuMax = recent.Max(x => x.CpuTemp) ?? 0, gpuMax = recent.Max(x => x.GpuTemp) ?? 0, hotMax = recent.Max(x => x.GpuHot) ?? 0;
            float? v12 = recent.Min(x => x.V12);

            Suspect sus = Suspect.Unclear; Sure sure = Sure.Low;
            if (last.ErrVram > 0) { sus = Suspect.VideoMemory; sure = Sure.High; }
            else if (last.ErrRam > 0) { sus = Suspect.Memory; sure = Sure.High; }
            else if (last.ErrCpu > 0) { sus = Suspect.Processor; sure = Sure.High; }
            else if (last.ErrGpu > 0) { sus = Suspect.GraphicsCard; sure = Sure.High; }
            else if (cpuMax >= 98 || gpuMax >= 95 || hotMax >= 110) { sus = Suspect.Heat; sure = Sure.Medium; }
            else if (w.DisplayDriverReset) { sus = Suspect.GraphicsCard; sure = Sure.Medium; }
            else if (first.Item1 is Part.Gpu or Part.Image) { sus = Suspect.GraphicsCard; sure = Sure.Medium; }
            else if (first.Item1 == Part.Disk || last.WriteMs > 2000) { sus = Suspect.Disk; sure = Sure.Medium; }
            else if (first.Item1 == Part.Cpu) { sus = Suspect.Processor; sure = Sure.Low; }
            else if (first.Item1 == Part.Ram) { sus = Suspect.Memory; sure = Sure.Low; }
            else if (w.HardwareErrors > 0) { sus = Suspect.HardwareReported; sure = Sure.Medium; }
            else if (how == How.Restart || v12 is float v && v is > 8 and < 11.4f) { sus = Suspect.PowerSupply; sure = Sure.Low; }

            // the same end in earlier tests on this PC makes it firmer; it is still not a proof
            int freezes = 1, same = 1;
            foreach (var e in earlier ?? Array.Empty<BlackBox.Session>())
            {
                if (e.Path == s.Path || e.End != null || e.Last == null || e.Info.Started > s.Info.Started) continue;
                freezes++; if (e.Last.Stage == last.Stage) same++;
            }
            if (same >= 3 && sure == Sure.Medium) sure = Sure.High;
            if (how == How.ProgramClosed && sure == Sure.Low) sus = Suspect.Unclear;

            return new Result(how, sus, sure, first.Item1, first.Item2, last.Time, last.Time - s.Info.Started, last.Stage, parts, same, freezes);
        }

        /// <summary>The events around the stop: the next start, 41 (unexpected end) with its stop code, WHEA, the display driver reset.</summary>
        public static Windows ReadWindows(DateTime stoppedAt)
        {
            DateTime? next = null; bool unexpected = false, reset = false; string? code = null; int whea = 0;
            try
            {
                string from = stoppedAt.AddMinutes(-2).ToUniversalTime().ToString("o"), to = stoppedAt.AddDays(3).ToUniversalTime().ToString("o");
                string q = "*[System[((Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27) or (Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or " +
                           "(Provider[@Name='Microsoft-Windows-WHEA-Logger']) or (Provider[@Name='Display'] and EventID=4101)) and " +
                           $"TimeCreated[@SystemTime>='{from}' and @SystemTime<='{to}']]]";
                using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, q));
                for (EventRecord? r = reader.ReadEvent(); r != null; r = reader.ReadEvent())
                    using (r)
                    {
                        if (r.TimeCreated is not DateTime t) continue;
                        bool nearStop = next == null || (t - next.Value).TotalMinutes < 5;   // later starts are other stories
                        switch (r.Id)
                        {
                            case 27 when r.ProviderName!.EndsWith("Kernel-Boot", StringComparison.OrdinalIgnoreCase): if (t > stoppedAt) next ??= t; break;
                            case 41 when nearStop && t > stoppedAt:
                                unexpected = true;
                                if (r.Properties.Count > 0 && Convert.ToUInt64(r.Properties[0].Value) is ulong c and > 0) code = "0x" + c.ToString("X8");
                                break;
                            case 4101 when nearStop: reset = true; break;
                            default: if (nearStop && r.ProviderName!.Contains("WHEA", StringComparison.OrdinalIgnoreCase)) whea++; break;
                        }
                    }
            }
            catch (Exception ex) { AppLogger.Debug($"BlackBoxVerdict.ReadWindows: {ex.Message}"); }
            // no boot event found (cleared or restricted log): the time Windows started says enough
            if (next == null) { var up = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64); if (up > stoppedAt) next = up; }
            return new Windows(next, unexpected, code, whea, reset);
        }
    }
}
