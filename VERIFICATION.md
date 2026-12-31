# Verification record - LinuxSME Break Reminder v1.0.0

Date: 2026-12-31 (UTC)
Built and tested on an isolated Windows 11 test VM accessed over SSH. No corporate-PC build or execution was performed.

## Artifact

| Item | Value |
| --- | --- |
| Path | `release\LinuxSME-BreakReminder-v1.0.0.exe` |
| Size | 106,496 bytes |
| SHA-256 | `df940ccc19d46d2ccdff911d15039b25dd07cd0e8730e42c7c85eb4d98885217` |
| File version | 1.0.0.0 |
| Product | LinuxSME Break Reminder |
| Authenticode | **NotSigned** (no CA-issued certificate available; see README) |
| Build output | `release\LinuxSME-BreakReminder-v1.0.0.exe` |

Tooling: Windows 11 (10.0.26300.10251), PowerShell 5.1, .NET Framework 4.8 (`csc.exe` 14.8.10001.0), in-box `System.Windows.Forms` / `System.Drawing`. No packages were installed, no network was used by the app, and no administrator rights are required by the app (manifest `requestedExecutionLevel level="asInvoker"`).

## Tests run

1. **Core unit tests** (`test-results\build\core-tests.txt`)
   - Command on the test VM: `build-home.ps1` compiles `BreakCore.cs` + `tests\BreakCoreTests.cs` and executes `BreakCoreTests.exe`.
   - Result: **25 / 25 passed**.
   - Coverage: 57/17 defaults, settings validation/normalization, exact 57-minute and 17-minute deadlines, three full cycles, long sleep, snooze, skip, take-break-now, pause/resume, reset, applying new durations, invalid durations, event counts, zero-clamp, countdown formatting, INI round-trip/atomic overwrite/BOM/comments/invalid values, path helpers.

2. **EXE build** (`test-results\build\build-result.json`)
   - Command on the test VM: `powershell -NoProfile -ExecutionPolicy Bypass -File build-home.ps1`
   - Result: **BUILD OK**; manifest and icon embedded; Authenticode `NotSigned`.

3. **End-to-end EXE self-test, non-admin restricted token** (`test-results\selftest-limited-final\result.json`, `break-overlay-1.png`, `break-overlay-2.png`)
   - Command on the test VM: `runas /trustlevel:0x20000 "LinuxSME-BreakReminder-v1.0.0.exe --test-run <dir> --work-seconds 2 --break-seconds 2 --snooze-seconds 1"`
   - Result: **exit 0; 23 / 23 checks passed; `isAdministrator=false`; `sessionId=0`; `userInteractive=false`**; EXE SHA-256 in result matches the delivered EXE.
   - Coverage: tray icon + context menu, settings dialog defaults/ranges/edited values/normalization, first break overlay visible/topmost/primary-screen bounds/one overlay per monitor/Snooze + Skip buttons present/full break countdown, render capture (checked visually), Snooze closes overlay and resumes work for the snooze delay, break returns after snooze with full length, Skip closes overlay and restarts full work interval, next break occurs after a full work interval, break ends automatically at the configured duration, full work interval restarts, complete phase event sequence.

4. **Normal launch and single-instance**
   - On HOME over SSH (non-interactive): started the EXE normally; first process stayed alive; second launch exited with code 0 while the first stayed alive; no settings file was created just by running; the first process (started by the test) was stopped afterwards.
   - Follow-up process check: **0 stray BreakReminder processes**.

5. **Microsoft Defender scan on HOME** (`test-results\build\defender-scan.txt`)
   - Defender enabled, real-time protection on, signature `1.469.49.0` (updated 2026-12-31 02:49:41 local).
   - `MpCmdRun.exe -Scan -ScanType 3 -File <EXE>`: **"found no threats"**, exit code 0.
   - This is one Defender engine scan; it is not a guarantee about other antivirus/EDR products or SmartScreen reputation.

## Not verified / blocked

- **Interactive RDP desktop display**: the EXE self-test was run in the SSH session 0 (virtual `WinDisc` 1024x768 display, `userInteractive=false`). To exercise the overlay on the logged-on RDP desktop as a Limited (non-elevated) token, `tests\run-interactive-selftest.ps1` registers a temporary scheduled task and removes it in `finally`. The temporary scheduled-task script was not run in this test cycle. Actual topmost z-order over a live desktop, multiple physical monitors, and real DPI scaling remain unverified. The rendered overlay was inspected from `DrawToBitmap` PNGs at 1024x768 and looks correct.
- **Trusted code signing**: no CA-issued code-signing certificate was available. A self-signed certificate would not be trusted by Windows on the target PC and would not stop SmartScreen, so it was not installed. `sign-home.ps1` is provided for use with an OV/EV code-signing certificate (PFX or explicitly named thumbprint); it was syntax-checked with the PowerShell parser but not run against a certificate.
- **Real interactive GUI settings flow**: the Settings dialog was constructed and its values/bounds/normalization checked programmatically; it was not clicked through on a live desktop.
- **Antivirus beyond Defender, SmartScreen, clean-machine testing, ARM64/32-bit** were not tested.

## Reproduce

```powershell
# On the test VM, from the project root:
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-home.ps1
# Then, non-elevated self-test (same SSH or any shell):
runas /trustlevel:0x20000 ".\release\LinuxSME-BreakReminder-v1.0.0.exe --test-run .\test-results\selftest --work-seconds 2 --break-seconds 2 --snooze-seconds 1"
# Optional interactive test (creates and removes a temporary scheduled task; ask before running in a managed environment):
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\run-interactive-selftest.ps1
```
