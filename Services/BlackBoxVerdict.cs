using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Linq;

namespace SMDWin.Services
{
    /// <summary>What an interrupted recording says: when it stopped, how, and which part stopped answering first.</summary>
    public static class BlackBoxVerdict
    {
        public enum Part { None, Gpu, Image, Cpu, Ram, Disk, Window }
        /// <summary>Stopped = the PC stopped and Windows started again later; how it looked (frozen or restarted by itself) only the person who was there can say.</summary>
        public enum How { Stopped, Freeze, Restart, BlueScreen, ProgramClosed }
        /// <summary>What the person saw.</summary>
        public enum Seen { Unknown, Froze, Restarted }
        public enum Suspect { Unclear, GraphicsCard, VideoMemory, Processor, Memory, Disk, Heat, PowerSupply, HardwareReported, Program }
        public enum Sure { Low, Medium, High }

        /// <summary>What Windows says about the same moment.</summary>
        public sealed record Windows(DateTime? NextStart, bool Unexpected, string? StopCode, int HardwareErrors, bool DisplayDriverReset)
        {
            /// <summary>The events of Windows around the stop, one line each.</summary>
            public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
        }

        public sealed record Result(How How, Suspect Suspect, Sure Sure, Part First, double FirstBeforeSeconds, DateTime StoppedAt, TimeSpan Ran, string Stage,
            IReadOnlyList<(Part Part, double BeforeSeconds)> Parts, int SameStage, int Freezes)
        {
            /// <summary>The operation the picture had begun and never finished; empty = not known.</summary>
            public string Step { get; init; } = "";
        }

        public static bool SameMachine(BlackBox.Header h) => string.IsNullOrEmpty(h.Machine) || MachineIdentity.IsThisMachine(h.Machine);

        // how long a part may stay silent before it counts as stopped: a heavy picture or a full pass over the memory takes a while
        private static double Limit(Part p) => p switch { Part.Ram => 4, Part.Window => 5, Part.Disk => 3, _ => 1.5 };

        public static Result Judge(BlackBox.Session s, Windows w, IEnumerable<BlackBox.Session>? earlier = null, Seen seen = Seen.Unknown)
        {
            var last = s.Last ?? new BlackBox.Sample { Time = s.Info.Started };
            var parts = new List<(Part Part, double Before)>();
            void Add(Part p, int age) { if (age >= 0) parts.Add((p, age / 1000.0)); }
            Add(Part.Gpu, last.GpuAge); Add(Part.Image, last.ImageAge); Add(Part.Cpu, last.CpuAge); Add(Part.Ram, last.RamAge); Add(Part.Disk, last.DiskAge);

            Add(Part.Window, last.UiAge);
            // the window is shown in the list, but it is not evidence about a part of the PC: it waits for all of them
            var stopped = parts.Where(p => p.Part != Part.Window && p.Before > Limit(p.Part)).OrderByDescending(p => p.Before).ToList();
            var first = stopped.Count > 0 ? stopped[0] : (Part.None, 0.0);

            How how;
            if (w.StopCode != null) how = How.BlueScreen;
            else if (w.NextStart is not DateTime up || up < last.Time.AddSeconds(-5)) how = How.ProgramClosed;   // Windows never stopped
            else how = seen switch { Seen.Froze => How.Freeze, Seen.Restarted => How.Restart, _ => How.Stopped };   // the time until the next start proves nothing: the Reset button can be pressed at once

            var recent = s.Samples.Where(x => (last.Time - x.Time).TotalSeconds <= 30).ToList();
            float cpuMax = recent.Max(x => x.CpuTemp) ?? 0, gpuMax = recent.Max(x => x.GpuTemp) ?? 0, hotMax = recent.Max(x => x.GpuHot) ?? 0;
            float? v12 = recent.Min(x => x.V12);

            Suspect sus = Suspect.Unclear; Sure sure = Sure.Low;
            // errors count wherever they appeared in the recording: a later stage does not wash them away
            if (s.Errors(x => x.ErrVram) > 0) { sus = Suspect.VideoMemory; sure = Sure.High; }
            else if (s.Errors(x => x.ErrRam) > 0) { sus = Suspect.Memory; sure = Sure.High; }
            else if (s.Errors(x => x.ErrCpu) > 0) { sus = Suspect.Processor; sure = Sure.High; }
            else if (s.Errors(x => x.ErrGpu) > 0) { sus = Suspect.GraphicsCard; sure = Sure.High; }
            else if (s.Errors(x => x.ErrDisk) > 0) { sus = Suspect.Disk; sure = Sure.High; }
            else if (cpuMax >= 98 || gpuMax >= 95 || hotMax >= 110) { sus = Suspect.Heat; sure = Sure.Medium; }
            else if (w.DisplayDriverReset) { sus = Suspect.GraphicsCard; sure = Sure.Medium; }
            else if (first.Item1 is Part.Gpu or Part.Image) { sus = Suspect.GraphicsCard; sure = first.Item2 >= 2.5 ? Sure.Medium : Sure.Low; }   // a short silence can also be a busy moment
            else if (first.Item1 == Part.Disk || last.WriteMs > 2000) { sus = Suspect.Disk; sure = Sure.Medium; }
            else if (first.Item1 == Part.Cpu) { sus = Suspect.Processor; sure = Sure.Low; }
            else if (first.Item1 == Part.Ram) { sus = Suspect.Memory; sure = Sure.Low; }
            else if (w.HardwareErrors > 0) { sus = Suspect.HardwareReported; sure = Sure.Medium; }
            else if (v12 is float v && v is > 8 and < 11.4f || how == How.Restart && (last.Stage is "Power jumps" or "Everything at once" or "Whole system")) { sus = Suspect.PowerSupply; sure = Sure.Low; }

            // a restart alone names nothing: only one under the highest or the jumping power use points (weakly) at the power supply
            // the same end in earlier tests shows that the problem repeats; it does not show which part is faulty, so it changes nothing above
            int freezes = 1, same = 1;
            foreach (var e in earlier ?? Array.Empty<BlackBox.Session>())
            {
                if (e.Path == s.Path || e.End != null || e.Last == null || e.Info.Started > s.Info.Started) continue;
                freezes++; if (e.Last.Stage == last.Stage) same++;
            }
            if (how == How.ProgramClosed && sure == Sure.Low) sus = last.UiAge > Limit(Part.Window) * 1000 ? Suspect.Program : Suspect.Unclear;

            return new Result(how, sus, sure, first.Item1, first.Item2, last.Time, last.Time - s.Info.Started, last.Stage, parts, same, freezes) { Step = first.Item1 is Part.Gpu or Part.Image ? last.Step : "" };
        }

        /// <summary>The events around the stop: the next start, 41 (unexpected end) with its stop code, WHEA, the display driver reset.</summary>
        public static Windows ReadWindows(DateTime stoppedAt)
        {
            DateTime? next = null; bool unexpected = false, reset = false; string? code = null; int whea = 0; var notes = new List<string>();
            string Iso(DateTime t) => t.ToUniversalTime().ToString("o");
            void Note(EventRecord r, DateTime t, string what)
            {
                string text = ""; try { text = (r.FormatDescription() ?? "").Split('\n')[0].Trim(); } catch (Exception ex) { AppLogger.Swallowed(ex); }
                if (text.Length > 140) text = text[..140] + "…"; if (notes.Count < 12) notes.Add($"{t:HH:mm:ss} · {what}" + (text.Length > 0 ? " · " + text : ""));
            }
            // before the next start only what happened close to the stop counts; after it only what the new start says about the old one
            bool Near(DateTime t) => next == null ? Math.Abs((t - stoppedAt).TotalMinutes) <= 2 : (t - next.Value).TotalMinutes < 5;
            try
            {
                string q = "*[System[((Provider[@Name='Microsoft-Windows-Kernel-Boot'] and EventID=27) or (Provider[@Name='Microsoft-Windows-Kernel-Power'] and EventID=41) or " +
                           "(Provider[@Name='Microsoft-Windows-WHEA-Logger']) or (Provider[@Name='Display'] and EventID=4101)) and " +
                           $"TimeCreated[@SystemTime>='{Iso(stoppedAt.AddMinutes(-2))}' and @SystemTime<='{Iso(stoppedAt.AddDays(3))}']]]";
                using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, q));
                for (EventRecord? r = reader.ReadEvent(); r != null; r = reader.ReadEvent())
                    using (r)
                    {
                        if (r.TimeCreated is not DateTime t) continue;
                        switch (r.Id)
                        {
                            case 27 when r.ProviderName!.EndsWith("Kernel-Boot", StringComparison.OrdinalIgnoreCase): if (t > stoppedAt) next ??= t; break;
                            case 41 when t > stoppedAt && next != null && Near(t):
                                unexpected = true; Note(r, t, "Kernel-Power 41");
                                if (r.Properties.Count > 0 && Convert.ToUInt64(r.Properties[0].Value) is ulong c and > 0) code = "0x" + c.ToString("X8");
                                break;
                            case 4101 when next == null && Near(t): reset = true; Note(r, t, "Display 4101"); break;
                            default: if (r.ProviderName!.Contains("WHEA", StringComparison.OrdinalIgnoreCase) && Near(t)) { whea++; Note(r, t, "WHEA " + r.Id); } break;
                        }
                    }
            }
            catch (Exception ex) { AppLogger.Debug($"BlackBoxVerdict.ReadWindows: {ex.Message}"); notes.Add(LiteralTexts.Translate("The event log of Windows could not be read")); }
            try
            {
                // a graphics card that stopped without a blue screen leaves a "live" report: only noted, its time is when it was filed
                string q = $"*[System[Provider[@Name='Windows Error Reporting'] and EventID=1001 and TimeCreated[@SystemTime>='{Iso(stoppedAt.AddMinutes(-2))}' and @SystemTime<='{Iso((next ?? stoppedAt).AddMinutes(20))}']]]";
                using var reader = new EventLogReader(new EventLogQuery("Application", PathType.LogName, q));
                for (EventRecord? r = reader.ReadEvent(); r != null; r = reader.ReadEvent())
                    using (r)
                    {
                        var p = r.Properties.Select(x => x.Value?.ToString() ?? "").ToList(); int i = p.FindIndex(x => x.StartsWith("LiveKernelEvent", StringComparison.OrdinalIgnoreCase));
                        if (i < 0 || r.TimeCreated is not DateTime t || notes.Count >= 12) continue; string bug = p.Skip(i + 1).FirstOrDefault(x => x.Length is > 0 and < 9 && x.All(Uri.IsHexDigit)) ?? "";
                        notes.Add($"{t:HH:mm:ss} · LiveKernelEvent {bug}" + (bug is "141" or "117" ? " · " + LiteralTexts.Translate("the graphics card did not answer in time") : ""));
                    }
            }
            catch (Exception ex) { AppLogger.Debug($"BlackBoxVerdict.LiveReports: {ex.Message}"); }
            // no boot event found (cleared or restricted log): the time Windows started says enough
            if (next == null) { var up = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64); if (up > stoppedAt) next = up; }
            return new Windows(next, unexpected, code, whea, reset) { Notes = notes };
        }
    }
}
