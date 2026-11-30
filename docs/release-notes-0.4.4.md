# SMD Win 0.4.4 Beta

A new look, closer to Windows 11, plus several fixes for Storage, Event Viewer and Network.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### New look
- **Windows 11 style:** neutral grey colours on both themes, cards with small corners and a fine edge, no shadows and no coloured lights behind the pages; on Windows 11 the window uses Mica, as Settings does.
- **Accent colour:** follows the Windows accent by default; Settings › Appearance offers presets or any colour. Charts use it too (they stay blue when the accent looks like a warning colour).
- **Labels in normal letters** instead of capitals, Windows-style toggles and search fields, a retouched logo and app icon.

### New and changed
- **Storage › Space usage:** right-click on a block to open the folder, copy its path or move it to the Recycle Bin (Windows, program and user profile folders are protected).
- **Storage › SMART:** an estimate of the SSD's life left at today's writing rate (after a few days of history).
- **Surface Scan:** pauses while the disk is too hot and stops if sectors start being reallocated during the scan.
- **Network › Apps:** "Group by program" puts all processes of one program in one row.
- **Wi-Fi channel analysis:** the map uses the whole width.
- **Event Viewer:** the year map follows the level buttons and uses the whole width.
- **Process analysis:** the CPU chart uses a fixed 0–100 % scale.

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
