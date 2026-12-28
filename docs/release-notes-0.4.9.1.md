# SMD Win 0.4.9.1 Beta

A small fix release, after the first laptops tested with 0.4.9.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### Fixed
- The message "Run is not a Visual or Visual3D" after a click in the menu, once a self-test had run.
- A window that could stand still for many seconds at start on some laptops: the network adapters, Wi-Fi and Bluetooth are read in the background now.
- A made-up power of the graphics card (590 W at rest) on laptops whose card falls asleep.
- Settings use the whole width of the page; the battery health bar is thinner and fills up when the page is opened.
- The advice for a slow NVMe drive no longer speaks of a SATA cable.

What is new in 0.4.9 (game test, black box, .NET 10): [release notes of 0.4.9](https://github.com/paulchirila2026/SMDWin/releases/tag/v0.4.9)

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
- **SHA-256:** `<to be filled in at release>`
