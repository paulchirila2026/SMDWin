# SMD Win 0.4.6 Beta

A big step for the disk checks, the device drawings and the look: no more false disk alarms, a new Network › Settings page, four themes on light and dark, and a clearer Drivers page.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### Storage you can trust
- **No more false alarms** on SK hynix, WD, Kingmax and other drives: the verdict now follows the attributes that really mean wear or bad sectors, and the drive's own life counter only when it is reliable for that model.
- Data written, SSD life and the years left are checked for sense before they are shown.
- The verdict also counts a failed self-test, smartctl's own warning and unreadable areas found by a recent surface scan.

### Network › Settings (new)
- Address, mask and gateway for each network card, with a check that the address is free and "Find a free one".
- **DNS in one click:** the router and 10 ready choices (Cloudflare, Google, Quad9, OpenDNS, AdGuard and five family filters), each timed from your PC.
- **A backup before every change** and an **automatic undo after 30 seconds** if the change is not confirmed — as Windows does for the screen resolution.
- Adapter order, encrypted DNS (Windows 11), the hosts file, the proxy, the MAC address and the quick repairs (flush DNS, renew IP, winsock, MTU, full network reset) on the same page.

### Themes
- **Settings › Appearance › Style:** Blue (the classic look), Graphite (neutral grey), Duotone (indigo and cyan, with an indigo menu) and Spectrum (every page has its own colour) — each on light and dark.
- The chart colour now comes from the theme; the accent colours moved to the Experiments window.
- Window transparency (Mica) is a simple on / off switch.

### Drivers, processes, drawings
- **Drivers:** problems first, the main components in one card, the rest grouped and folded; details open right under a device; a context menu on every device, with wake-from-sleep and power saving.
- **Process Monitor:** tree view, several processes at once, priority, efficiency mode, low disk priority, end process tree, memory dump, "Find window", the program's full name, a tooltip on every action, possible memory leaks marked.
- **Device drawings:** drives drawn at their real size — seen from the back in a desktop bay, from above in laptops, mini PCs and all-in-ones; M.2 SATA and NVMe told apart; the power supply of an all-in-one seen from above.
- **Benchmark:** no more absurd graphics scores on older or very new cards; marks from 1 to 10.

### Steadier
- Fixed a crash when opening Drivers on some PCs.
- Works on PCs where Windows' WMI is broken (the basic information is read another way, and the self-test says so).
- Sensors are read every 3 s while the window is in the background (unless a test runs).
- About shows the version and the build ("0.4.6 · build N").

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
- **SHA-256:** `<to be filled in at release>`
