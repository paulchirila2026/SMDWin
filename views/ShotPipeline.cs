using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using SMDWin.Services;

namespace SMDWin.Views
{
    /// <summary>
    /// 20.12 (report): the self-test had window blocks of 0.5–2 s and nothing said which part took the time. Every part of a
    /// picture is timed here (layout, rendering, PNG encoding, writing, the text checks, the memory probes), and the encoding
    /// + writing run on a background thread: the window renders the picture (that must stay on the UI thread), hands a frozen
    /// copy of the pixels over, and goes on. At most two pictures wait at a time (memory stays low); everything is written
    /// before the zip is made (<see cref="FlushAsync"/>).
    /// </summary>
    internal static class ShotPipeline
    {
        private static readonly SemaphoreSlim Slots = new(2, 2);
        private static readonly List<Task> Pending = new();
        private static readonly object Gate = new();
        private static readonly ConcurrentDictionary<string, (int N, long Total, long Max)> Ops = new();
        private static int _failed;

        public static void Reset()
        {
            Ops.Clear();
            _failed = 0;
        }

        /// <summary>Adds one timing of an operation.</summary>
        public static void Add(string op, long ms) =>
            Ops.AddOrUpdate(op, _ => (1, ms, ms), (_, v) => (v.N + 1, v.Total + ms, Math.Max(v.Max, ms)));

        /// <summary>Times an action on the current thread.</summary>
        public static T Time<T>(string op, Func<T> f)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { return f(); }
            finally { Add(op, sw.ElapsedMilliseconds); }
        }

        public static void Time(string op, Action a)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { a(); }
            finally { Add(op, sw.ElapsedMilliseconds); }
        }

        /// <summary>Encodes and writes a frozen picture on a background thread. Waits only when two are still being written
        /// (the time spent waiting is timed as "wait for the writer").</summary>
        public static void Queue(BitmapSource frozen, string file)
        {
            if (!Slots.Wait(0)) Time("wait for the writer (UI)", () => Slots.Wait());
            var t = Task.Run(() =>
            {
                try
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(frozen));
                    using var ms = new MemoryStream();
                    Time("PNG encoding (background)", () => enc.Save(ms));
                    Time("disk write (background)", () => File.WriteAllBytes(file, ms.ToArray()));
                }
                catch (Exception ex) { Interlocked.Increment(ref _failed); AppLogger.Warning(ex, $"Self-test picture {Path.GetFileName(file)}"); }
                finally { Slots.Release(); }
            });
            lock (Gate) { Pending.RemoveAll(p => p.IsCompleted); Pending.Add(t); }
        }

        /// <summary>Waits until every queued picture is on disk (before the report files and the zip).</summary>
        public static Task FlushAsync()
        {
            Task[] all;
            lock (Gate) all = Pending.ToArray();
            return Task.WhenAll(all);
        }

        /// <summary>The timings, slowest first, for performance.txt.</summary>
        public static string Text()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Cost of each part of the self-test pictures (UI = blocks the window; background = does not):");
            sb.AppendLine($"  {"operation",-34} {"count",6} {"avg ms",8} {"max ms",8} {"total ms",9}");
            foreach (var (op, v) in Ops.OrderByDescending(o => o.Value.Max))
                sb.AppendLine($"  {op,-34} {v.N,6} {(v.N > 0 ? v.Total / v.N : 0),8} {v.Max,8} {v.Total,9}");
            if (_failed > 0) sb.AppendLine($"  ⚠ {_failed} picture(s) could not be written");
            return sb.ToString();
        }
    }
}
