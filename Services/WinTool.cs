using System;
using System.IO;

namespace SMDWin.Services
{
    /// <summary>
    /// The full path of a program that belongs to Windows. SMD Win runs as administrator, often from a stick; asked for "powercfg" by name alone,
    /// Windows looks first in the folder of the running program — a file with that name put on the stick by a virus would start with
    /// administrator rights (audit of 25.12.2026). Every Windows program is started through here.
    /// </summary>
    public static class WinTool
    {
        public static string System32 { get; } = Environment.GetFolderPath(Environment.SpecialFolder.System);
        private static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        /// <summary>"netsh" → C:\Windows\System32\netsh.exe. A path that is already complete stays as it is. When Windows does not have the
        /// program, the path in System32 is returned all the same: the start fails instead of finding it somewhere else.</summary>
        public static string Exe(string name)
        {
            if (Path.IsPathFullyQualified(name)) return name;
            return Find(name) ?? Path.Combine(System32, WithExtension(Path.GetFileName(name)));
        }

        /// <summary>For commands written by others (an uninstall command in the registry): only the programs of Windows get their path.</summary>
        public static string IfWindows(string file) => file.Contains('\\') || file.Contains('/') ? file : Find(file) ?? file;

        private static string? Find(string name)
        {
            string file = WithExtension(Path.GetFileName(name));
            foreach (var dir in new[] { System32, Windows, Path.Combine(System32, "WindowsPowerShell", "v1.0"), Path.Combine(System32, "wbem") })
            {
                string full = Path.Combine(dir, file);
                if (File.Exists(full)) return full;
            }
            return null;
        }

        private static string WithExtension(string file) => Path.GetExtension(file).Length > 0 ? file : file + ".exe";
    }
}
