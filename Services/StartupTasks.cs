using System;
using System.Collections.Generic;
using SMDWin.Models;

namespace SMDWin.Services
{
    /// <summary>
    /// The scheduled tasks that start with Windows or at sign-in, asked from the Task Scheduler itself (COM). Until build 220 the text of schtasks was
    /// read: up to 12 s of waiting, columns counted wrongly (the first one is the computer's name) and words that are translated in each
    /// Windows language — so the list was always empty.
    /// </summary>
    internal static class StartupTasks
    {
        private const int TriggerBoot = 8, TriggerLogon = 9, ActionExec = 0, IncludeHidden = 1;

        /// <summary>The parts of Windows itself: not programs somebody installed, and turning them off breaks things.</summary>
        internal static bool IsPartOfWindows(string path) => path.StartsWith(@"\Microsoft\Windows\", StringComparison.OrdinalIgnoreCase);

        private static dynamic Connect()
        {
            var type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("Task Scheduler is not available");
            dynamic service = Activator.CreateInstance(type)!;
            service.Connect();
            return service;
        }

        public static List<StartupEntry> Read()
        {
            var list = new List<StartupEntry>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int seen = 0, unread = 0;
            void Folder(dynamic folder)
            {
                foreach (dynamic task in folder.GetTasks(IncludeHidden))
                {
                    seen++;
                    try { if (EntryOf(task) is StartupEntry e) list.Add(e); }
                    catch (Exception ex) { unread++; AppLogger.Swallowed(ex); }
                }
                foreach (dynamic sub in folder.GetFolders(0))
                {
                    string path = "";
                    try { path = (string)sub.Path; if (!IsPartOfWindows(path + "\\")) Folder(sub); }
                    catch (Exception ex) { AppLogger.Debug($"StartupTasks {path}: {ex.Message}"); }
                }
            }
            Folder(Connect().GetFolder("\\"));
            AppLogger.Info("Startup tasks: {0} of {1} start with Windows ({2} unreadable), {3} ms", list.Count, seen, unread, sw.ElapsedMilliseconds);
            return list;
        }

        private static StartupEntry? EntryOf(dynamic task)
        {
            dynamic def = task.Definition;
            bool atStart = false;
            foreach (dynamic t in def.Triggers)
            {
                int type = (int)t.Type;
                if ((type == TriggerBoot || type == TriggerLogon) && (bool)t.Enabled) { atStart = true; break; }
            }
            if (!atStart) return null;
            string command = "";
            foreach (dynamic a in def.Actions)
            {
                if ((int)a.Type != ActionExec) continue;
                string exe = ((string?)a.Path ?? "").Trim().Trim('"'), args = ((string?)a.Arguments ?? "").Trim();
                command = (exe.Contains(' ') ? $"\"{exe}\"" : exe) + (args.Length > 0 ? " " + args : "");
                break;
            }
            return new StartupEntry
            {
                Name = (string)task.Name, Command = command, Location = "Task Scheduler",
                IsEnabled = (bool)task.Enabled, RegistryHive = "Task", RegistryKey = (string)task.Path,
            };
        }

        /// <summary>Turns a task on or off and reads it back: true only when Windows really has the new state.</summary>
        public static bool SetEnabled(string path, bool enable)
        {
            try
            {
                dynamic task = Connect().GetFolder("\\").GetTask(path);
                task.Enabled = enable;
                return (bool)Connect().GetFolder("\\").GetTask(path).Enabled == enable;
            }
            catch (Exception ex) { AppLogger.Warning(ex, "StartupTasks.SetEnabled " + path); return false; }
        }
    }
}
