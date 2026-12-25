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

        /// <summary>Every selected process (Ctrl / Shift + click selects several); empty = asks the user to select one.</summary>
        private List<ProcessEntry> SelectedProcs()
        {
            var list = ProcessesGrid.SelectedItems.OfType<ProcessEntry>().ToList();
            if (list.Count == 0) AppDialog.Show(_LS("Processes", "SelectProcess"));
            return list;
        }

        private static string ProcNames(List<ProcessEntry> list)
            => list.Count == 1 ? list[0].Name : $"{list.Count} " + PT("processes");

        private void ProcPriority_Click(object s, RoutedEventArgs e)
        {
            var list = SelectedProcs();
            if (list.Count == 0 || s is not MenuItem mi) return;
            var cls = Enum.Parse<ProcessPriorityClass>(mi.Tag?.ToString() ?? "Normal");
            var errors = new List<string>();
            foreach (var p in list)
            {
                try
                {
                    using var proc = Process.GetProcessById(p.Pid);
                    proc.PriorityClass = cls;
                    ToolActivityLog.Add("Processes", $"Priority {cls}: {p.Name} ({p.Pid})", "info");
                }
                catch (Exception ex) { errors.Add($"{p.Name}: {ex.Message}"); }
            }
            if (errors.Count > 0) AppDialog.Show(PT("The priority could not be changed: {0}", string.Join("\n", errors)));
            else ShowToastSuccess(PT("{0}: priority set to {1}", ProcNames(list), mi.Header?.ToString() ?? cls.ToString()));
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
            foreach (var p in SelectedProcs()) EfficiencyOne(p);
        }

        private void EfficiencyOne(ProcessEntry p)
        {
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
            foreach (var p in SelectedProcs()) LowIoOne(p);
        }

        private void LowIoOne(ProcessEntry p)
        {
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
            var list = SelectedProcs();
            if (list.Count == 0) return;
            string who = list.Count == 1 ? $"{list[0].Name} ({list[0].Pid})" : string.Join(", ", list.Take(8).Select(p => p.Name)) + (list.Count > 8 ? " …" : "");
            if (!AppDialog.Confirm(PT("End {0} and every program it started?", who), _LS("Common", "Confirm"))) return;
            var errors = new List<string>();
            foreach (var p in list)
            {
                try
                {
                    using var proc = Process.GetProcessById(p.Pid);
                    proc.Kill(entireProcessTree: true);
                    ToolActivityLog.Add("Processes", $"End process tree: {p.Name} ({p.Pid})", "info");
                }
                catch (Exception ex) { errors.Add($"{p.Name}: {ex.Message}"); }
            }
            if (errors.Count > 0) AppDialog.Show(string.Format(_LS("Common", "ErrorFmt"), string.Join("\n", errors)), "SMD Win");
            _ = RefreshProcessesAsync();
        }

        // ── Find the process of a window: press the button, drag onto any window, release ─────────────────────
        [StructLayout(LayoutKind.Sequential)] private struct FwPoint { public int X, Y; }
        [DllImport("user32.dll", EntryPoint = "GetCursorPos")] private static extern bool FwGetCursorPos(out FwPoint p);
        [DllImport("user32.dll", EntryPoint = "WindowFromPoint")] private static extern IntPtr FwWindowFromPoint(FwPoint p);
        [DllImport("user32.dll", EntryPoint = "GetAncestor")] private static extern IntPtr FwGetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] private static extern uint FwGetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        private const uint FwGaRoot = 2;

        private void FindWindowProc_Down(object s, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (s is not UIElement b) return;
            b.CaptureMouse();
            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Cross;
            e.Handled = true;
        }

        private void FindWindowProc_Up(object s, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (s is not UIElement b || !b.IsMouseCaptured) return;
            b.ReleaseMouseCapture();
            System.Windows.Input.Mouse.OverrideCursor = null;
            e.Handled = true;
            try
            {
                if (!FwGetCursorPos(out var pt)) return;
                IntPtr hwnd = FwGetAncestor(FwWindowFromPoint(pt), FwGaRoot);
                if (hwnd == IntPtr.Zero) return;
                FwGetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0 || pid == (uint)Environment.ProcessId) { ShowToastWarning(PT("Release the button over another program's window")); return; }
                // the process may be outside the current tab or search: show all, then select it
                if (TxtProcSearch != null) TxtProcSearch.Text = "";
                TabAll_Click(this, new RoutedEventArgs());
                var row = ProcessesGrid.Items.OfType<ProcessEntry>().FirstOrDefault(p => p.Pid == pid);
                if (row == null) { ShowToastWarning(PT("Process {0} is not in the list yet — try again in a second", pid)); return; }
                ProcessesGrid.SelectedItem = row;
                ProcessesGrid.ScrollIntoView(row);
                ProcessesGrid.Focus();
                ShowToastSuccess(PT("Found: {0} (PID {1})", row.Name, pid));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "FindWindowProc"); }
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

        /// <summary>The tree view: each process followed by the ones it started (in the current sort order), 16 px deeper per
        /// level. A process whose parent is gone or unknown is a root.</summary>
        private readonly HashSet<int> _procTreeCollapsed = new();

        private List<ProcessEntry> AsProcessTree(List<ProcessEntry> sorted)
        {
            var byPid = new Dictionary<int, ProcessEntry>();
            foreach (var p in sorted) byPid[p.Pid] = p;
            var children = new Dictionary<int, List<ProcessEntry>>();
            var roots = new List<ProcessEntry>();
            foreach (var p in sorted)
            {
                if (p.ParentPid > 0 && p.ParentPid != p.Pid && byPid.ContainsKey(p.ParentPid))
                {
                    if (!children.TryGetValue(p.ParentPid, out var l)) children[p.ParentPid] = l = new List<ProcessEntry>();
                    l.Add(p);
                }
                else roots.Add(p);
            }
            var result = new List<ProcessEntry>(sorted.Count);
            var seen = new HashSet<int>();
            void Walk(ProcessEntry p, int depth)
            {
                if (!seen.Add(p.Pid)) return;   // a PID reused by Windows can make a loop
                p.TreeIndentPx = Math.Min(depth, 8) * 16;
                bool hasKids = children.TryGetValue(p.Pid, out var kids);
                bool collapsed = hasKids && _procTreeCollapsed.Contains(p.Pid);
                // a parent shows ▾ / ▸ (click: fold), a child without children └
                p.TreeGlyph = hasKids ? (collapsed ? $"▸ ({kids!.Count}) " : "▾ ") : depth > 0 ? "└ " : "";
                result.Add(p);
                if (hasKids && !collapsed) foreach (var k in kids!) Walk(k, depth + 1);
                else if (collapsed) foreach (var k in kids!) MarkSeen(k);
            }
            void MarkSeen(ProcessEntry p)
            {
                if (!seen.Add(p.Pid)) return;
                if (children.TryGetValue(p.Pid, out var kids)) foreach (var k in kids) MarkSeen(k);
            }
            foreach (var r in roots) Walk(r, 0);
            foreach (var p in sorted) if (!seen.Contains(p.Pid)) Walk(p, 0);   // anything left in a loop
            return result;
        }

        private void ProcTreeGlyph_Click(object s, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (s is not FrameworkElement fe || fe.DataContext is not ProcessEntry p || !p.TreeGlyph.StartsWith("▸") && !p.TreeGlyph.StartsWith("▾")) return;
            if (!_procTreeCollapsed.Remove(p.Pid)) _procTreeCollapsed.Add(p.Pid);
            e.Handled = true;
            _procOrderKey = "";   // folding is the user's own action: apply it now, even under the mouse
            ApplyProcFilter();
        }

        // ── Optional columns ─────────────────────────────────────────────────────────────────────────────
        private DataGridColumn? ProcColumn(string tag) => tag switch
        {
            "Threads" => ColProcThreads, "Handles" => ColProcHandles, "Parent" => ColProcParent, "Publisher" => ColProcPublisher, _ => null,
        };

        private void ApplyProcColumns()
        {
            var on = (SettingsService.Current.ProcExtraColumns ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
            foreach (var tag in new[] { "Threads", "Handles", "Parent", "Publisher" })
                if (ProcColumn(tag) is DataGridColumn c) c.Visibility = on.Contains(tag) ? Visibility.Visible : Visibility.Collapsed;
            if (MenuProcColumns != null)
                foreach (var mi in MenuProcColumns.Items.OfType<MenuItem>()) mi.IsChecked = on.Contains(mi.Tag?.ToString() ?? "");
        }

        private void ProcColumn_Click(object s, RoutedEventArgs e)
        {
            if (s is not MenuItem mi) return;
            var on = (SettingsService.Current.ProcExtraColumns ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
            string tag = mi.Tag?.ToString() ?? "";
            if (mi.IsChecked) on.Add(tag); else on.Remove(tag);
            SettingsService.Current.ProcExtraColumns = string.Join(",", on);
            try { SettingsService.Save(); } catch (Exception ex) { AppLogger.Debug($"ProcColumns save: {ex.Message}"); }
            ApplyProcColumns();
        }

        // ── Memory dump (for a program that hangs, to send to its maker) ─────────────────────────────────
        [DllImport("dbghelp.dll", SetLastError = true)]
        private static extern bool MiniDumpWriteDump(IntPtr hProcess, uint processId, Microsoft.Win32.SafeHandles.SafeFileHandle hFile,
                                                     uint dumpType, IntPtr exceptionParam, IntPtr userStreamParam, IntPtr callbackParam);
        private const uint MiniDumpWithFullMemory = 0x2, MiniDumpWithHandleData = 0x4, MiniDumpWithThreadInfo = 0x1000;

        private async void ProcDump_Click(object s, RoutedEventArgs e)
        {
            if (SelectedProcOrAsk() is not ProcessEntry p) return;
            string folder = SettingsService.GetEffectiveReportFolder();
            string path = System.IO.Path.Combine(folder, $"{p.Name}_{p.Pid}_{DateTime.Now:yyyyMMdd_HHmmss}.dmp");
            ShowToast(PT("Writing the memory of {0}…", p.Name));
            string err = await System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    System.IO.Directory.CreateDirectory(folder);
                    using var proc = Process.GetProcessById(p.Pid);
                    using var fs = new System.IO.FileStream(path, System.IO.FileMode.Create, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);
                    if (!MiniDumpWriteDump(proc.Handle, (uint)p.Pid, fs.SafeFileHandle, MiniDumpWithFullMemory | MiniDumpWithHandleData | MiniDumpWithThreadInfo,
                                           IntPtr.Zero, IntPtr.Zero, IntPtr.Zero))
                        return new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message;
                    return "";
                }
                catch (Exception ex) { return ex.Message; }
            });
            if (err.Length > 0)
            {
                try { if (System.IO.File.Exists(path)) System.IO.File.Delete(path); } catch (Exception ex) { AppLogger.Debug(ex.Message); }
                AppDialog.Show(PT("The memory dump could not be written: {0}", err));
                return;
            }
            ToolActivityLog.Add("Processes", $"Memory dump: {p.Name} ({p.Pid}) → {path}", "ok");
            ShowToastSuccess(PT("Memory dump saved: {0}", System.IO.Path.GetFileName(path)));
            try { Process.Start(new ProcessStartInfo(SMDWin.Services.WinTool.Exe("explorer.exe"), $"/select,\"{path}\"") { UseShellExecute = true }); }
            catch (Exception ex) { AppLogger.Debug(ex.Message); }
        }
    }
}
