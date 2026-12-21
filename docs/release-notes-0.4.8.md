# SMD Win 0.4.8 Beta

More honest results: a test that could not look no longer says "OK". New tests for the processor cores, the video memory and the battery, a reworked Settings page and many fixes in the drive tools.

**Download:** `SMDWin.exe` below — one portable file for Windows 10/11 x64, no installation, no .NET needed.

### New tests
- **Per-core check:** each processor core alone, with calculations whose answers are known and a cache test — names an unstable or slow core (P / E cores compared separately).
- **Video memory test:** most of the graphics card's memory filled with known patterns and checked word by word; choose the card when there are several.
- **CPU stress:** every test thread checks known answers about once a second; a frozen thread is reported.
- **Battery test:** wear as reported, capacity really measured, lowest voltage under load and a plain working / replace verdict.
- **RAM full scan:** a 30 s retention step and the first wrong addresses.

### Benchmark
- Office / Gaming / Workstation marks, the part that holds the PC back, comparison with the last run on this PC.
- A clear outcome (completed / stopped / partial / failed); unstable drive speeds shown with their range.

### No false "OK"
- No SMART data, an unreadable hardware error log, a stopped RAM test or the software renderer in the GPU test are shown as **not checked**, never as passed.
- Health Check: the processor limit comes from its own TjMax; critical problems are shown first and apart from the score.
- The stress report shows the processor load as Task Manager does.

### Drives
- Surface scan, SMART reading and verdicts reworked; SSD life also from the rated endurance (TBW); HardwareDB for processors, memory, graphics cards and drives.
- Firewall: a full backup is saved before duplicate rules are deleted.

### Look
- **Settings:** tabs across the top, larger theme previews, a small dot for changed options.
- Cards with rounder corners and a visible edge in Dark; "Busy" in blue (heavy use, not a fault); "Low space" on the Dashboard apart from the drive's health.
- System Info in three groups; a compact RAM Diagnostics card that says what each test checks and keeps the last result.

Full list: [CHANGELOG](../CHANGELOG.md)

### Good to know
- The exe is **not code-signed yet**, so Windows SmartScreen may warn on first run: **More info → Run anyway**.
- This exe was **built on GitHub Actions** directly from the public source code.
- **SHA-256:** `<to be filled in at release>`
