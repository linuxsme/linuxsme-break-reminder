<div align="center">

# LinuxSME Break Reminder

**A portable Windows 11 tray app: 57 minutes of focused work, then a 17-minute full-screen break.**

[![License: MIT](https://img.shields.io/badge/License-MIT-2ea44f.svg)](LICENSE.txt)
[![Platform: Windows 11](https://img.shields.io/badge/Platform-Windows%2011-0078d4.svg)](#quick-start)
[![C# / WinForms](https://img.shields.io/badge/C%23-WinForms-512bd4.svg)](#design-notes-for-reviewers)
[![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512bd4.svg)](https://learn.microsoft.com/en-us/dotnet/framework/get-started/system-requirements)
[![Release v1.0.0](https://img.shields.io/badge/Release-v1.0.0-0ea5e9.svg)](#verified-results-2026-12-31-windows-11-test-vm)

[Website](https://linuxsme.com/) · [YouTube](https://www.youtube.com/@linuxsme1776) · [Download portable ZIP](https://filestore.hometunnel.org/posts/2026/12/31/break-reminder-v1/LinuxSME-BreakReminder-v1.0.0-portable.zip)

<img src="https://filestore.hometunnel.org/posts/2026/12/31/break-reminder-v1/break-reminder-overlay.png" alt="LinuxSME Break Reminder full-screen break overlay showing Time for a break, a 17:00 countdown, a progress bar, and Snooze 5 min and Skip break buttons" width="720">

</div>

A portable Windows 11 tray app that reminds you to take a **17 minute break after every 57 minutes of work**. Both times are configurable. When a break starts, a full-screen always-on-top break screen covers every monitor; **Snooze 5 min** and **Skip break** are available on the main display.

No installer. No administrator rights. No network access. No background service. One EXE.

## Table of Contents

- [Quick start](#quick-start)
- [What happens](#what-happens)
- [Settings](#settings)
- [Optional: start with Windows without admin](#optional-start-with-windows-without-admin)
- [Build and test from source](#build-and-test-from-source)
- [Verified results](#verified-results-2026-12-31-windows-11-test-vm)
- [Code signing](#code-signing-status-and-how-to-finish-it)
- [Design notes](#design-notes-for-reviewers)
- [LinuxSME](#linuxsme)
- [License](#license)

## Quick start

1. Copy `LinuxSME-BreakReminder-v1.0.0.exe` anywhere you can write, for example `C:\Users\<you>\Tools\BreakReminder\` or a USB stick.
2. Double-click it. The app starts silently in the notification area (system tray) next to the clock. A tray balloon confirms it is running and shows the first break time.
3. Right-click the tray icon for the menu; double-click it to open Settings.

The first break appears after 57 minutes. You can also choose **Take a break now** from the tray menu.

> Windows hides new tray icons in the overflow chevron (`^`) by default. Drag the blue clock icon onto the taskbar if you want it always visible.

## What happens

| Phase | Default | Behaviour |
| --- | --- | --- |
| Work | 57 minutes | Countdown runs in the tray. Tooltip and menu show "Break in mm:ss". |
| Break | 17 minutes | Borderless full-screen overlay on every monitor, topmost, refreshed every 2 seconds. Big countdown, progress bar, "Snooze 5 min" and "Skip break". |
| End of break | - | Overlay closes automatically; the next 57 minute work interval starts. |

- **Snooze 5 min**: hides the break screen, returns to work for 5 minutes, then shows a fresh full 17 minute break.
- **Skip break**: hides the break screen and starts a full 57 minute work interval.
- **Alt+F4** on the break screen is treated as Skip break.
- **Pause / Resume** (tray menu) freezes the work countdown at its remaining time; it is disabled during a break.
- **Reset timer** restarts the full work interval from now.
- **Take a break now** starts a full break immediately.
- **Settings...** changes work and break minutes. Saving restarts the current phase with the new times.
- **Exit** removes the tray icon and quits; nothing is left running.

The break screen is a normal topmost window, so it covers the desktop, browsers, Office apps and borderless full-screen windows. A game or video player using **true exclusive full-screen DirectX** can still draw above any normal window; switch it to borderless/windowed if you want the break screen on top of it. The app does not install keyboard hooks, block keys, disable the taskbar or use any administrator-only API.

## Settings

Defaults: **57 minutes work / 17 minutes break**.

- Work: 1-480 minutes
- Break: 1-240 minutes

Settings are stored in a plain INI file beside the EXE:

```
BreakReminder.settings.ini
```

If the EXE folder is read-only (for example `C:\Program Files` without rights), the app automatically uses:

```
%LOCALAPPDATA%\LinuxSME\BreakReminder\settings.ini
```

Nothing is written until you press Save in Settings. Delete the file to return to 57/17 defaults. The app never writes the registry, never creates a startup entry and never opens a network connection.

```ini
# LinuxSME Break Reminder settings
# Whole minutes. Defaults: 57 minutes work, 17 minutes break.
# Allowed ranges: work 1-480, break 1-240.
work_minutes=57
break_minutes=17
```

Hand-edited or damaged values outside the allowed ranges fall back to the default for that field.

## Optional: start with Windows without admin

The app deliberately does not install auto-start. If you want it, press `Win+R`, type `shell:startup`, and put a shortcut to the EXE in that folder. That is your per-user Startup folder and needs no administrator rights. Remove the shortcut to disable it.

## Portable package contents

```
LinuxSME-BreakReminder-v1.0.0.exe   portable tray app
README.md                           this file
LICENSE.txt                         MIT license
SHA256SUMS.txt                      hashes of the delivered files
source\                             full C# source, icon, tests, build and signing scripts
test-results\                       verification evidence (unit tests, self-test, Defender scan)
```

The single EXE is self-contained on Windows 11 x64: it uses only .NET Framework 4.8, which ships with Windows 11. No separate runtime install is needed. Other architectures were not tested.

## Build and test from source

Built with the C# compiler that ships with Windows, no NuGet packages and no network:

```
powershell -NoProfile -ExecutionPolicy Bypass -File .\build-home.ps1
```

This compiles and runs the 25 core unit tests, compiles the WinForms EXE with the `app.manifest` (asInvoker, system DPI aware) and `app.ico`, and writes a machine-readable build report to `test-results\build-result.json`.

The app also has a bounded self-test that drives the real tray context and overlay forms with short durations:

```
LinuxSME-BreakReminder-v1.0.0.exe --test-run C:\temp\br-test --work-seconds 2 --break-seconds 2 --snooze-seconds 1
```

It exercises the first break overlay, the Snooze button, the Skip button, the automatic end of a break, settings dialog validation and the tray menu, writes `result.json` and PNG renders, and exits. It never reads or writes user settings.

On the test VM the non-elevated run was done in the same SSH session with a restricted token (`runas /trustlevel:0x20000`), which is why `isAdministrator` is `false` and `userInteractive` is `false`. An interactive RDP run was not performed.

`tests\run-interactive-selftest.ps1` is included for a future interactive check: it registers a temporary scheduled task for the already logged-on user with `RunLevel Limited`, starts one cycle, and always unregisters the task in a `finally` block. It was **not run** in this test cycle. Run it yourself on the Windows test VM if you want the overlay exercised on the live desktop.

## Verified results (2026-12-31, Windows 11 test VM)

- Build OS: Windows 11 (10.0.26300.10251), isolated test VM
- Compiler: .NET Framework `csc.exe` 14.8.10001.0; target: AnyCPU, WinExe, manifest `asInvoker`, icon embedded
- EXE: `LinuxSME-BreakReminder-v1.0.0.exe`, 106,496 bytes
- SHA-256: `df940ccc19d46d2ccdff911d15039b25dd07cd0e8730e42c7c85eb4d98885217`
- Core unit tests: **25 / 25 passed** (details in `test-results\build\core-tests.txt`)
- End-to-end EXE self-test as a non-admin restricted token: **23 / 23 checks passed**, `isAdministrator=false`, exit code 0 (details in `test-results\selftest-limited-final\result.json` and `break-overlay-1.png`, `break-overlay-2.png`)
- Single-instance check: first normal launch stayed alive, second launch exited 0 without creating a second instance, no settings file created by merely running
- Microsoft Defender on test VM (signatures 1.469.49.0, real-time protection on): custom scan of the EXE reported **no threats** (exit code 0)
- Authenticode: **NotSigned** (see below)

### What was not verified

- **Interactive desktop / real monitor display**: launching the EXE inside the logged-on desktop requires creating a temporary scheduled task, which was not executed in this test cycle. The overlay was verified through WinForms form state and `DrawToBitmap` renders in the SSH session (virtual 1024x768 display), not by watching it cover a live desktop or multiple physical monitors.
- **High-DPI and multi-monitor layouts** were not exercised on real hardware; the layout scales from the logical screen size and creates one overlay per `Screen.AllScreens` entry.
- **Other antivirus products, corporate EDR, SmartScreen reputation, clean-machine testing** were not tested. A clean Defender scan is not a guarantee that every security product will stay silent.
- **Code signing** is not complete. Signing needs a certificate issued by a publicly trusted Certificate Authority (OV/EV code-signing certificate); see the next section.

## Code signing status and how to finish it

The delivered EXE is **not Authenticode-signed**, so Windows SmartScreen may show "Windows protected your PC / Unknown publisher" the first time it is downloaded with Mark-of-the-Web or run on a PC that enforces reputation checks. A self-signed certificate does **not** solve this: Windows on other PCs does not trust it, and SmartScreen still warns. Adding the self-signed root to Trusted Root / Trusted Publishers would require a security change on every target PC and was deliberately not done.

To sign once you have a CA-issued code-signing certificate (PFX or already installed in `Cert:\CurrentUser\My`), run on the test VM:

```powershell
# With a PFX (you will be prompted for its password):
.\sign-home.ps1 -PfxPath C:\secure\codesign.pfx

# Or with an already-imported certificate, by thumbprint:
.\sign-home.ps1 -Thumbprint 0123456789ABCDEF0123456789ABCDEF01234567
```

The script uses `Set-AuthenticodeSignature` with SHA-256 and a public timestamp server, prints the resulting status and fails if it is not `Valid`. It is included for convenience and has not been run against a real CA-issued certificate. OV certificates build SmartScreen reputation over time; EV certificates (hardware/token or cloud HSM) usually earn reputation immediately. No free publicly trusted code-signing certificate is known to be available, so no certificate was purchased or requested from a paid service under the free-only constraint.

If you already own a code-signing certificate, provide its PFX file (securely, not in chat) or tell me its thumbprint on the test VM and I can sign and re-verify the build.

## Design notes for reviewers

- **Small, transparent C# 5 / WinForms app** (about 106 KB) compiled directly with the in-box .NET Framework compiler. No packer, no obfuscator, no installer, no downloaded runtime, no network code, no registry writes, no Start-up persistence, no hooks, no elevation, no hidden files.
- **Deadline-based timer** using UTC `DateTime` deadlines in `BreakCore.cs`, so a busy UI thread or clock drift cannot make breaks run early or skip; one transition per tick.
- **Sleep/resume**: if the machine sleeps through the work deadline, the first tick after waking shows one full break immediately; missed breaks are never stacked and a resume after a long gap does not fast-forward future breaks.
- **Portable settings** prefer the EXE folder and fall back to `%LOCALAPPDATA%` only when it is not writable. Writes are atomic with a temporary file and cleanup.
- **Single instance** via a per-session named mutex (`Local\`), so no administrator rights are needed.
- **No security-evasion code**: the source is included so your security team can review exactly what it does.

## LinuxSME

**Linux. Cloud. Automation. AI.**

LinuxSME publishes practical, tested guides and open-source tools for Linux, cloud, automation and AI. Break Reminder is part of the **Projects & Learning Journal**.

- Website: https://linuxsme.com/
- YouTube: https://www.youtube.com/@linuxsme1776
- GitHub: https://github.com/linuxsme

## License

MIT. See `LICENSE.txt`.
