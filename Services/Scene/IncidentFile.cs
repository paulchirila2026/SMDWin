using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SMDWin.Services.Scene
{
    /// <summary>The values of the black box around the marked moments, as a table that opens in Excel.</summary>
    internal static class IncidentFile
    {
        public const int Before = 60, After = 30;   // seconds

        public static string Save(string box, List<DateTime> marks)
        {
            try
            {
                if (box.Length == 0 || BlackBox.Load(box) is not { } s) return ""; string text = Table(s, marks); if (text.Length == 0) return "";
                Directory.CreateDirectory(AppPaths.ReportsDirectory); string path = Path.Combine(AppPaths.ReportsDirectory, $"SMDWin-incidents-{s.Info.Started:yyyyMMdd-HHmmss}.csv"); File.WriteAllText(path, text, new UTF8Encoding(true)); return path;
            }
            catch (Exception ex) { AppLogger.Warning(ex, "IncidentFile"); return ""; }
        }

        internal static string Table(BlackBox.Session s, List<DateTime> marks)
        {
            var c = CultureInfo.CurrentCulture; char sep = c.TextInfo.ListSeparator == "," ? ',' : ';'; var b = new StringBuilder(); string N(float? v, string f = "0.#") => v is float x ? x.ToString(f, sep == ',' ? CultureInfo.InvariantCulture : c) : "";
            b.AppendLine(string.Join(sep, "Incident", "Seconds from it", "Time", "Stage", "Picture: ms since the last", "Card: ms since the last answer", "Program: ms since the last sign", "FPS", "CPU °C", "GPU °C", "GPU hot spot °C", "CPU MHz", "GPU MHz", "CPU W", "GPU W", "CPU %", "GPU %", "12 V", "Video memory MB", "Picture busy with")); int rows = 0;
            for (int i = 0; i < marks.Count; i++)
                foreach (var x in s.Samples)
                {
                    double d = (x.Time - marks[i]).TotalSeconds; if (d < -Before || d > After) continue; rows++;
                    b.AppendLine(string.Join(sep, (i + 1).ToString(), N((float)d, "0.0"), x.Time.ToString("HH:mm:ss") + "." + x.Time.Millisecond.ToString("000"), x.Stage, x.ImageAge, x.GpuAge, x.UiAge, N(x.Fps), N(x.CpuTemp), N(x.GpuTemp), N(x.GpuHot), N(x.CpuMHz, "0"), N(x.GpuMHz, "0"), N(x.CpuW), N(x.GpuW), N(x.CpuLoad, "0"), N(x.GpuLoad, "0"), N(x.V12, "0.00"), x.VramMB, x.Step));
                }
            return rows > 0 ? b.ToString() : "";
        }
    }
}
