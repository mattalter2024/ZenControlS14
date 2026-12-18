# ZenControl S14 — Fan, Thermal & CPU Control for ASUS Zenbook S 14 (UX5406AA)

A lightweight, native Windows 11 desktop & system tray utility engineered specifically for the **2026 ASUS Zenbook S 14 (UX5406AA)** (Intel Core Ultra Series 3 / Panther Lake, dual-fan vapor-chamber cooling, 77 Wh battery).

It communicates directly with ASUS's preinstalled signed kernel driver (`\\.\ATKACPI`, IOCTL `0x0022240C`) and native Windows 11 Power & Energy Meter APIs — **no unsigned ring-0 drivers (like WinRing0) and no Armoury Crate / MyASUS bloat required**.

---

## Features

- **Clean, DPI-Safe 8-Tab Interface** (designed for 14" 3K OLED displays at 150%–200% Windows scaling):
  `Overview` · `Live Monitor` · `Fan Curves` · `Fan Tuning` · `CPU & Boost` · `Power Limits` · `Automation` · `Diagnostics`
- **4 Native Zenbook Thermal & Acoustic Profiles** (`0x00110019`, with automatic `0x00120075` fallback):
  - **Whisper** (`1`) — ~12 W sustained, <28 dBA, maximum battery life
  - **Standard** (`0`) — ~17 W sustained, ~35 dBA, daily balance
  - **Performance** (`2`) — ~28 W sustained, ~45 dBA, full sustained load
  - **Full-Speed** (`3`) — maximum dual-fan vapor-chamber airflow
- **Live Hardware Telemetry & Dedicated Live Monitor Tab**:
  - CPU & Secondary ACPI temperatures (`0x00120094` / `0x00120097` + `AsusWinIO64` + Windows Thermal Zone fallback)
  - Multi-source Dual-Fan live RPM: `ATKACPI` (`0x00110013` / `0x00110014`, supporting both 100-RPM ticks and direct RPM), automatic discovery of ASUS's preinstalled `AsusWinIO64.dll` (`HealthyTable_FanRPM`), and `root\wmi` `AsusAtkWmi_WMNB` fallback
  - Live Intel RAPL CPU Package Wattage via Windows 11 Energy Meter Interface (`RAPL_Package0_PKG`)
  - Live CPU clock (MHz via `CallNtPowerInformation`), CPU load %, and battery charge/discharge wattage
  - Full-height rolling thermal & fan sparkline chart plus live sensor readout table
- **Interactive Dual-Fan 8-Point Curve Editor & Dedicated Fan Tuning Tab**:
  - Drag-and-drop 8-point curves for Fan 1 & Fan 2 (`0x00110024` / `0x00110025`) with monotonic safety clamping, live temperature crosshair, and BIOS floor readback (`0x00110026`)
  - Automatic min/max PWM range fallback (`0x00110022` / `0x00110023`)
  - **2026 Fan Hysteresis (`0x00110034`)** spin-up and spin-down lag sliders
  - **Smart Thermal-Mode Auto-Governor Fallback**: works on *every* Zenbook BIOS revision (even if ASUS locks direct custom curves) by dynamically steering Whisper / Standard / Performance / Full-Speed using user temperature thresholds and hysteresis
- **CPU Power & Scheduling Controls**:
  - Windows 11 Power Mode overlays (`Best Power Efficiency` / `Balanced` / `Best Performance`)
  - CPU Turbo Boost policy (`Disabled`, `Enabled`, `Aggressive`, `Efficient Aggressive`, etc.)
  - Intel HWP **Energy Performance Preference (EPP)** (`0–100`)
  - Processor Min/Max State % and **Maximum CPU Frequency MHz Cap** (great for silencing short Panther Lake turbo spikes)
  - Optional ASUS ACPI **SPL / PL1** (`0x001200A3`, safe 8–35 W) & **sPPT / PL2** (`0x001200A0`, safe 15–65 W) limits when exposed by BIOS
- **System Tray, Automation & Battery Care**:
  - Color-coded vector tray icon with live hover tooltip (`Mode | °C | RPM`) & right-click quick switcher
  - Automatic AC vs Battery profile switching & Modern Standby (`S0ix`) resume re-apply
  - Battery Health Charge Cap (`60% / 80% / 100%` via `0x00120057`)
  - Conflicting ASUS background service detector (`AsusOptimization` / `ArmouryCrate`)
- **UX5406AA ATKACPI Diagnostic Scanner**:
  - Startup capability matrix + read-only `DSTS` endpoint scanner (`Quick Scan` or full `0x00000000..0x001600FF`) with `.txt` and `.json` report export

---

## Requirements (Windows 11)

1. **ASUS System Control Interface v3** driver installed (comes preinstalled on the Zenbook S 14 UX5406AA; provides `\\.\ATKACPI`).
2. **If using the lightweight `.exe` (`dist/win-x64-lite/ZenControlS14.exe`)**: [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0).
3. **If using the standalone `.exe` (`dist/win-x64-standalone/ZenControlS14.exe`)**: zero prerequisites — just double-click and run.

> **Tip on MyASUS / `AsusOptimization`**: Both MyASUS and ZenControl S14 write to the same ASUS ATKACPI hardware registers ("last writer wins"). If you notice your fan mode reverting, open `services.msc` and set **ASUS Optimization** (`AsusOptimization`) to *Manual* or *Disabled*.

---

## Building from Source

```powershell
# Run unit tests + build lightweight single-file exe
.\build-windows.ps1

# Or build a fully self-contained single-file exe (no .NET runtime needed)
.\build-windows.ps1 -SelfContained
```

Configuration is saved automatically to `%AppData%\ZenControlS14\config.json`.
