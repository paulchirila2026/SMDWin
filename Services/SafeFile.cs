using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SMDWin.Services
{
    /// <summary>
    /// Writes a file so that an interruption (power loss, a stick pulled out, a crash) leaves either the old content or the new one, never a
    /// half-written file: the text goes to a temporary file next to it, which then takes its place.
    /// </summary>
    public static class SafeFile
    {
        /// <param name="durable">true = wait until the drive has really written it (settings, values needed for Undo); false for histories and
        /// caches, where the last entry may be lost but the file stays readable.</param>
        public static void WriteAllText(string path, string text, bool durable = false)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                using (var fs = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                    fs.Write(bytes, 0, bytes.Length);
                    if (durable) fs.Flush(flushToDisk: true);
                }
                File.Move(tmp, path, overwrite: true);
            }
            catch
            {
                try { File.Delete(tmp); } catch (Exception ex) { AppLogger.Swallowed(ex); }
                throw;
            }
        }

        public static void WriteAllLines(string path, IEnumerable<string> lines, bool durable = false)
            => WriteAllText(path, string.Join(Environment.NewLine, lines) + Environment.NewLine, durable);
    }
}
