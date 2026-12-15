# SMD Win 0.4.7 Beta

The result of testing on about ten laptops: more exact drive readings, a new Health window, a tidier Power page and Process Monitor, and many small fixes.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### Drives
- SATA drives: the data written and read come from the **drive's own statistics** when the usual attributes count in unknown units — exact on Samsung OEM drives, for example.
- Fewer false alarms: a few command timeouts or a maker's own counter no longer lower the health.
- 17 real drives are kept as test samples, so a change to the SMART rules cannot break a drive that already reads correctly.

### Health window
- **Hardware** and **Software** side by side, one card per category, each opening its page.
- A score bar that fills while checking; its colour follows the score.
- New checks: two antivirus programs at once, a battery read wrongly or dead, a tiny page file. A one-page **client report** (PDF).

### Pages
- **Process Monitor:** five live cards (processor, memory, disk, network, graphics card), shaded usage, a side panel with this PC or the chosen process.
- **Power:** "Keep awake" for 30 min / 1 h / 2 h / always, "No Turbo" processor step, charts over 30 minutes; both tabs fit on one screen.
- **Drivers:** power switches in the details (wake the PC, power saving, magic packet only); all actions on right-click.
- **Firewall:** rules grouped by program, Block / Allow per rule or for the whole program.
- **Settings:** cards in rows; new installs start with reduced background monitoring and close to the notification area.
- One search box style on every page.

### Themes
- **Metal** (aluminium menu) and a brighter **Duotone**; no black flash when switching.

### Lighter
- Nothing animates while the window is minimized or in the notification area.
- Weak PCs (≤ 4 threads or ≤ 4.5 GB) start once in a light mode.

### Fixed
- Network › Apps did not open; LAN details blurred; memory shown as 12 GB on 2 × 8 GB laptops; single-channel memory no longer a warning.

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
- **SHA-256:** `<to be filled in at release>`
