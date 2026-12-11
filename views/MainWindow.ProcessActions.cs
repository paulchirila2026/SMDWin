using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using SMDWin.Models;
using SMDWin.Services;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem    = System.Windows.Controls.MenuItem;
using Separator   = System.Windows.Controls.Separator;

namespace SMDWin.Views
{
    /// <summary>
    /// Process Monitor: priority, Efficiency mode and low disk priority, ending a whole process tree, a list that does not
    /// re-sort under the mouse, and the "leak" labels (a process that keeps collecting handles).
    /// </summary>
    public partial class MainWindow
    {
        private ProcessEntry? SelectedProcOrAsk()
        {
            if (ProcessesGrid.SelectedItem is ProcessEntry p) return p;
            AppDialog.Show(_LS("Processes", "SelectProcess"));
            return null;
        }

        private void ProcPriority_Click(object s, RoutedEventArgs e)
        {
            if (SelectedProcOrAsk() is not ProcessEntry p || s is not MenuItem mi) return;
            try
            {
                var cls = Enum.Parse<ProcessPriorityClass>(mi.Tag?.ToString() ?? "Normal");
                using var proc = Process.GetProcessById(p.Pid);
                proc.PriorityClass = cls;
                ToolActivityLog.Add("Processes", $"Priority {cls}: {p.Name} ({p.Pid})", "info");
                ShowToastSuccess(PT("{0}: priority set to {1}", p.Name, mi.Header?.ToString() ?? cls.ToString()));
            }
            catch (Exception ex) { AppDialog.Show(PT("The priority could not be changed: {0}", ex.Message)); }
        }

        // ── Efficiency mode (EcoQoS + low priority, as in Task Manager) ─────────────────────────────────────────
        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_POWER_THROTTLING_STATE { public uint Version, ControlMask, StateMask; }
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetProcessInformation(IntPtr hProcess, int infoClass, ref PROCESS_POWER_THROTTLING_STATE info, int size);
        private const int ProcessPowerThrottling = 4;
        private const uint PROCESS_POWER_THROTTLING_EXECUTION_SPEED = 0x1;

        private void ProcEfficiency_Click(object s, RoutedEventArgs e)
        {
            if (SelectedProcOrAsk() is not ProcessEntry p) return;
            try
            {
                using var proc = Process.GetProcessById(p.Pid);
                var st = new PROCESS_POWER_THROTTLING_STATE { Version = 1, ControlMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED, StateMask = PROCESS_POWER_THROTTLING_EXECUTION_SPEED };
                if (!SetProcessInformation(proc.Handle, ProcessPowerThrottling, ref st, Marshal.SizeOf<PROCESS_POWER_THROTTLING_STATE>()))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                proc.PriorityClass = ProcessPriorityClass.Idle;
                ToolActivityLog.Add("Processes", $"Efficiency mode: {p.Name} ({p.Pid})", "info");
                ShowToastSuccess(PT("{0} runs in Efficiency mode (until it restarts)", p.Name));
            }
            catch (Exception ex) { AppDialog.Show(PT("Efficiency mode could not be turned on: {0}", ex.Message)); }
        }

        // ── Low disk priority (NtSetInformationProcess, IoPriority = Very low) ───────────────────────────────────
        [DllImport("ntdll.dll")]
        private static extern int NtSetInformationProcess(IntPtr processHandle, int processInformationClass, ref int processInformation, int length);
        private const int ProcessIoPriority = 33;

        private void ProcLowIo_Click(object s, RoutedEventArgs e)
        {
            if (SelectedProcOrAsk() is not ProcessEntry p) return;
            try
            {
                using var proc = Process.GetProcessById(p.Pid);
                int prio = 0;   // 0 = very low (background), the level Windows uses for indexing and defrag
                int status = NtSetInformationProcess(proc.Handle, ProcessIoPriority, ref prio, sizeof(int));
                if (status != 0) throw new InvalidOperationException($"NTSTATUS 0x{status:X8}");
                ToolActivityLog.Add("Processes", $"Low disk priority: {p.Name} ({p.Pid})", "info");
                ShowToastSuccess(PT("{0} now reads and writes the disk after the other programs", p.Name));
            }
            catch (Exception ex) { AppDialog.Show(PT("The disk priority could not be changed: {0}", ex.Message)); }
        }

        private void KillProcessTree_Click(object s, RoutedEventArgs e)
        {
            if (SelectedProcOrAsk() is not ProcessEntry p) return;
            if (!AppDialog.Confirm(PT("End {0} ({1}) and every program it started?", p.Name, p.Pid), _LS("Common", "Confirm"))) return;
            try
            {
                using var proc = Process.GetProcessById(p.Pid);
                proc.Kill(entireProcessTree: true);
                ToolActivityLog.Add("Processes", $"End process tree: {p.Name} ({p.Pid})", "info");
                _ = RefreshProcessesAsync();
            }
            catch (Exception ex) { AppDialog.Show(string.Format(_LS("Common", "ErrorFmt"), ex.Message), "SMD Win"); }
        }

        // ── A list that stays still under the mouse ──────────────────────────────────────────────────────────
        private List<int> _procLastOrder = new();
        private bool _procMenuOpen;
        private bool _procMenuHooked;

        /// <summary>While the pointer is over the list or its menu is open the rows keep their places (the values still
        /// update): a row that jumped away under the cursor made it easy to end the wrong process.</summary>
        private bool ProcOrderFrozen => _procMenuOpen || (ProcessesGrid?.IsMouseOver ?? false);

        private string _procOrderKey = "";

        private List<ProcessEntry> KeepProcOrder(List<ProcessEntry> sorted)
        {
            // a new sort column, tab or search is the user's own action: it always applies
            string key = $"{_procSortColumn}|{_procSortDir}|{_currentProcTab}|{TxtProcSearch?.Text}";
            bool sameView = key == _procOrderKey;
            _procOrderKey = key;
            if (!sameView || !ProcOrderFrozen || _procLastOrder.Count == 0) { _procLastOrder = sorted.Select(p => p.Pid).ToList(); return sorted; }
            var index = new Dictionary<int, int>();
            for (int i = 0; i < _procLastOrder.Count; i++) index[_procLastOrder[i]] = i;
            var kept = sorted.OrderBy(p => index.TryGetValue(p.Pid, out int i) ? i : int.MaxValue).ToList();   // new ones at the end
            _procLastOrder = kept.Select(p => p.Pid).ToList();
            return kept;
        }

        private void HookProcGridMenu()
        {
            if (ProcessesGrid?.ContextMenu is ContextMenu cm)
            {
                cm.Opened += (_, _) => _procMenuOpen = true;
                cm.Closed += (_, _) => _procMenuOpen = false;
            }
        }

        // ── Leak labels ──────────────────────────────────────────────────────────────────────────────────────
        private sealed class HandleTrack { public DateTime First; public int FirstHandles; public int Floor = int.MaxValue; public int FloorAtStart; public string Tip = ""; }
        private readonly Dictionary<int, HandleTrack> _handleTrack = new();
        private DateTime _handleTrackAt = DateTime.MinValue;

        /// <summary>
        /// Every 30 s: a process with over 100,000 handles, or whose lowest handle count keeps rising (after 10 minutes, up by at
        /// least 1,000 and by half of where it started), gets the "Handle leak" label. One-time spikes (opening many windows)
        /// do not count, since only the lowest value is followed.
        /// </summary>
        private void MarkLeaks(IEnumerable<ProcessEntry> all)
        {
            var now = DateTime.UtcNow;
            bool sample = now - _handleTrackAt >= TimeSpan.FromSeconds(30);
            if (sample) _handleTrackAt = now;
            var alive = new HashSet<int>();
            foreach (var p in all)
            {
                alive.Add(p.Pid);
                if (p.Pid <= 4) continue;   // System / Idle
                if (!_handleTrack.TryGetValue(p.Pid, out var t))
                    _handleTrack[p.Pid] = t = new HandleTrack { First = now, FirstHandles = p.Handles, FloorAtStart = p.Handles };
                if (sample) t.Floor = Math.Min(t.Floor == int.MaxValue ? p.Handles : t.Floor, p.Handles);
                bool huge = p.Handles > 100_000;
                bool growing = now - t.First >= TimeSpan.FromMinutes(10) && t.Floor != int.MaxValue
                               && t.Floor - t.FloorAtStart >= 1_000 && t.Floor >= t.FloorAtStart * 1.5;
                if (sample && now - t.First >= TimeSpan.FromMinutes(10))
                {
                    // the floor is measured per 10-minute window: the next window starts from this one's floor
                    if (!growing) { t.First = now; t.FloorAtStart = t.Floor; t.Floor = int.MaxValue; }
                }
                // once seen growing, the label stays for as long as the process runs
                if (growing && t.Tip.Length == 0)
                    t.Tip = PT("Handles keep growing: {0:N0} → {1:N0} in 10 minutes and they are not released", t.FloorAtStart, t.Floor);
                if (huge || t.Tip.Length > 0)
                {
                    p.LeakTag = PT("Handle leak");
                    p.LeakTip = huge ? PT("{0:N0} handles open — far more than a normal program", p.Handles) : t.Tip;
                }
            }
            foreach (int pid in _handleTrack.Keys.Where(k => !alive.Contains(k)).ToList()) _handleTrack.Remove(pid);
        }
    }
}
