# AorusControl

A Windows C#/.NET 8 replacement for **Gigabyte Control Center (GCC)** built around safety-first hardware control, deterministic crash recovery, transparent telemetry, and empirical verification.

## Disclaimers & Important Notices

- **Tested on one model and BIOS only:** Verified exclusively on a **GIGABYTE AORUS 16X ASG** (`SKU: X6LASG`, `BIOS: FF2`). The app enforces a **fail-closed DMI hardware gate** (`HardwareCompatibilityGate`): on any unverified model or SKU, it automatically runs **read-only** (monitoring, probe, CSV logging, offline replay, forensics) and refuses all EC, GPU, and power-plan writes with a visible reason.
- **Use at your own risk:** Provided **"AS IS"** without warranty of any kind under the [MIT License](LICENSE). Modifying EC flags, fan speeds, power limits, or clock ceilings carries risk of instability, thermal stress, or hardware damage if misconfigured.
- **No affiliation & trademark notice:** This project is **not affiliated with, endorsed by, or supported by GIGABYTE Technology Co., Ltd. or AORUS**. `GIGABYTE` and `AORUS` are trademarks of their respective owners. *(A neutral project/UI rename is currently under consideration to remove trademark ambiguity.)*
- **Firmware remains the primary protection:** Your laptop's embedded controller (EC), BIOS, and silicon thermal protections remain the primary safeguards. **AorusControl makes no guarantee of preventing thermal throttling, crashes, or hardware shutdowns.**

> **Adapting this to another laptop?**
> Unverified laptops run **read-only by default**—and read-only monitoring + forensics is the **recommended endpoint** unless you carefully verify each write lever one by one.
> Start with the **Porting & Local-Agent Adaptation Kit**:
> - [`scripts/probe-laptop.ps1`](scripts/probe-laptop.ps1) — 100% read-only hardware, WMI, GPU, power-plan, and HWiNFO discovery script
> - [`docs/PORTING.md`](docs/PORTING.md) — Staged porting runbook (`P0 → P7`), recovery plan checklist, exact code touchpoints, and graceful-degradation guide
> - [`docs/AGENT_PORTING_PROMPT.md`](docs/AGENT_PORTING_PROMPT.md) — Copy-paste playbook for using your own local coding agent (Claude Code, Antigravity, Codex, Cursor, Gemini CLI) safely

---

## Reference Hardware

| Component | Specification |
|---|---|
| **Laptop** | GIGABYTE AORUS 16X ASG (`X6LASG`) |
| **BIOS** | `FF2` (`2026-01-29`) |
| **CPU** | Intel Core `i7-14650HX` (8P + 8E, 24 threads) |
| **GPU** | NVIDIA GeForce `RTX 4070 Laptop GPU` (95 W rated / 140 W max in NVML) + Intel UHD Graphics |
| **Adapter** | `230 W` AC |
| **OS / Runtime** | Windows 10/11 x64, `.NET 8.0` (`net8.0-windows`, WPF + WinForms tray) |

Full empirically verified WMI surface, GCC mode table, and early stage notes live in [`docs/wmi-map.md`](docs/wmi-map.md).

---

## Screenshots (`AORUS//GRID-36` Swiss Blueprint UI)

> Rendered from the pure in-memory preview mode (`--ui-swiss-preview <preset>`) at `1280×800`.

### 01 // Overview & Telemetry — 120-sample trend plotter, MemJunc advisory & active overrides
![Overview & Telemetry](docs/screenshots/01-overview.png)

### 02 // Profiles & Curves — Requested vs verified read-back, `5×4` safety matrix & read-only EC curve
![Profiles & Curves](docs/screenshots/02-profiles-curves.png)

### 03 // Thermal Safety — Armed Hard Clamp, Test-Session banner, atomic thresholds & validation status
![Thermal Safety](docs/screenshots/03-thermal-safety.png)

### 04 // Telemetry & Logs — Live recorders, async full-CSV cutoff scan & Recycle-Bin log hygiene
![Telemetry & Logs](docs/screenshots/04-telemetry-logs.png)

<details>
<summary><strong>04 // Hotkey conflict decoding (<code>Win32 1409</code>) & non-admin crash forensics</strong></summary>

![Telemetry Hotkey 1409 & Non-Admin Forensics](docs/screenshots/04-telemetry-hotkey-1409.png)

</details>

### 05 // Power & Battery — Charge limit, managed plan, `%ProgramFiles%` autostart & boot-loop breaker
![Power & Battery](docs/screenshots/05-power-battery.png)

---

## Why AorusControl Exists

Vendor laptop control apps frequently mix opaque EC writes, aggressive background polling, unverified fan curves, and no crash recovery. If a control app hangs or crashes while fans are pinned low or CPU/GPU clocks are clamped, your laptop is left in a bad state until reboot.

AorusControl takes the opposite approach:
- **Single-writer architecture:** Every hardware mutation (EC flags, fans, power plans, CPU caps, GPU clock locks, battery charge stop) routes exclusively through `AppCoordinator` → `HardwareReconciler`. The UI is a pure view layer with zero direct hardware calls.
- **Out-of-process failsafe watchdog:** Whenever *any* transient hardware override is active—even with Governor Actions disarmed—a separate `aorus-watchdog.exe` process monitors both parent liveness and control-loop freshness, restoring baseline state automatically if the app crashes, is killed, or hangs.
- **Read-back verification & getter-as-source-of-truth:** Writes are verified against live getters. If a flag has inverted polarity (such as `SetDynamicBoostStatus` on BIOS `FF2`, where `getter = NOT setter`), restore drives the **getter** back to baseline.
- **Measured before finalized:** GPU profile caps and clamp tiers are derived from controlled benchmark sweeps. Unmeasured CPU caps (Cool, Efficiency, and Battery) are explicitly tagged **`PROVISIONAL`** in both code and UI.

---

## Architecture & Safety Guarantees

```text
  SwissBlueprintWindow (WPF UI + TrayManager)  <-- pure view, zero hardware writes
                   │
            AppShellRuntime                    <-- 1 Hz poll loop, heartbeat gate, logs, forensics
                   │
            AppCoordinator                     <-- single orchestration entry point
      ┌────────────┼────────────┐
      ▼            ▼            ▼
Temperature   FanRelease   ProfileSafety
 Governor       Ladder        Floor            <-- pure decision / policy engines
      └────────────┼────────────┘
                   ▼
      HardwareDesiredStateResolver             <-- merges user profile, floor, clamp & ladder
                   ▼
          HardwareReconciler                   <-- single writer + EC mutex + write-ahead state
         ╱         │         ╲
        ▼          ▼          ▼
 GigabyteWmi   WindowsPower   GpuClockController
   Writer       Controller     (nvidia-smi)
                   │
         [write-ahead JSON + .bak]
                   ▼
          aorus-watchdog.exe                   <-- out-of-process failsafe restorer
```

### Core Safety Mechanisms

- **Fail-closed DMI hardware gate (`HardwareCompatibilityGate`):** Reads `Win32_ComputerSystem` (`Manufacturer`, `Model`, `SystemSKUNumber`) and `Win32_BIOS` (`SMBIOSBIOSVersion`). Only verified allowlisted models (currently `GIGABYTE AORUS 16X ASG`, SKU `X6LASG`) may execute EC/GPU/power writes; unverified models stay strictly read-only with an amber `UNVERIFIED (RO)` badge and clear refusal reason (in both UI and `aorusctl`).
- **Out-of-process watchdog (`aorus-watchdog.exe`):**
  - Persists write-ahead ownership state (`watchdog-state-*.json` + `.bak`) using `FileOptions.WriteThrough` and OS disk flush (`Flush(true)`).
  - **Poll-completion stall gating:** The heartbeat timer only pulses while the real poll loop has completed within the last `15 s`. A hung UI/poll thread stops heartbeats and triggers failsafe restore automatically.
  - **Deterministic restore order:** Releases fixed fans first, restores other EC flags (re-enabling `StepFan(1)` last if baseline required it), restores normal AC/DC caps on the managed plan *before* switching back to the original Windows plan, resets GPU clocks/power limit, and relaunches paused `AutoPowerPlan.exe`.
  - **Bounded EC mutex (`Global\AorusControl_WmiEcWriteLock`):** Watchdog waits a short bounded time (~`2 s`), handles `AbandonedMutexException`, and proceeds with restore so a hung writer cannot deadlock recovery.
  - **OS shutdown ordering:** App registers `SetProcessShutdownParameters(0x300, 0)` and watchdog registers `0x200` so clean app shutdown executes before watchdog teardown.
- **2-Tier Graduated Governor Clamp & Staged Fan Release Ladder:**
  - **Moderate Clamp:** CPU `2400 / 3000 MHz` (`PROVISIONAL`), GPU `<= 1800 MHz` (measured).
  - **Hard Clamp:** CPU `2000 / 2400 MHz`, GPU `<= 1500 MHz` (measured).
  - **Staged Fan Release Ladder:** Steps down `229 → 183 → 160 → firmware` with a `45 s` hold, slope guard (`<= 0.05°C/s`), and `180 s` re-trigger hold to prevent Warning → release → Warning oscillation. Precedence rule: **higher fan duty always wins** (the ladder never lowers fans below a user's fixed selection or safety floor).
- **Governor-State-Tiered `ThermalGuard` Alerts:**
  - Evaluated **after** `Coordinator.Tick(...)` so a `SensorFault` or watchdog exit drops back to `UNARMED` thresholds on the same poll tick.
  - **Unarmed / Log-Only / Fault fallback:** Advisory `88 / 82°C`, Critical Cutoff `92 / 85°C`, Hotspot `98°C`.
  - **Armed (Governor Active):** Advisory kept at `88 / 82°C`, Critical Cutoff `97 / 89°C`, Hotspot `100°C*` (`*` provisional).
  - **Test-Session Mode:** Non-persisted explicit presets (e.g., `88/85/98°C` or `88/82/98°C`) that override both tiers and expire on exit.
  - `"QUIT GAME / STOP LOAD NOW"` wording is strictly reserved for latched `Cutoff` alerts, which flash continuously until acknowledged.
  - **GPU Memory Junction (HWiNFO64):** Logged and displayed with an advisory badge at `>= 92°C`; intentionally excluded from cutoff logic.
- **Hardened Lifecycle & Zero-UAC Autostart:**
  - Per-session single-instance guard (`Local\AorusControl_SingleInstance_v1` + `Local\AorusControl_ShowWindowEvent_v1` wake event).
  - `--start-minimized` starts polling, global hotkey, `WM_POWERBROADCAST`, and `TaskbarCreated` tray-icon recovery silently via `EnsureHandle()` without showing a window.
  - Zero-UAC Task Scheduler logon autostart (`\AorusControl\AorusControlElevatedAutostart`, `InteractiveToken`, `HighestAvailable`, `Delay=PT5S`, battery-safe, `ExecutionTimeLimit=PT0S`) **refuses registration** unless installed inside an Admin-ACL'd `%ProgramFiles%\AorusControl` with sibling `aorus-watchdog.exe` and writable state routed to `%ProgramData%\AorusControl\State`.
  - Unconditional `BootPlanRecoveryService` scrubs stranded clamp caps on startup without activating the managed plan.
  - Deferred opt-in auto-arm waits for `>= 3` valid EC ticks (`60 s` timeout) and trips a boot-loop breaker after `2` unclean auto-armed boots (resetting after `120 s` healthy hold or clean exit).
- **Configurable Global Event-Mark Hotkey:**
  - Default `Ctrl+Shift+M`, live capture on page `04 // TELEMETRY & LOGS`, ping-pong Win32 registration IDs (`0xA002`/`0xA003`) so failed re-registration keeps the previous hotkey active, explicit `Win32 1409` conflict decoding, rejects unsafe chords (0-mod, Shift-only alphanumerics, `F12`, reserved OS chords), and persists via disk-isolated save so transient profile selections are never written to disk.

---

## Power Profiles & Measured Data

> **Note:** FPS and wattage numbers below are **Cyberpunk 2077 built-in benchmark measurements** at **Fixed 229/229 fans** on the reference AORUS 16X ASG—not universal performance guarantees across games or laptops.

| Profile | GPU Max Clock | Benchmark Avg W | Benchmark GPU EC (Avg/Peak) | Benchmark Hotspot Peak | Benchmark Avg FPS* | AC CPU Caps (E/P) | Battery CPU Caps (E/P) |
|---|---:|---:|---:|---:|---:|---:|---:|
| **Performance** | Unlocked *(optional DynBoost OFF ≈ 95 W)* | `96.7 W` *(91.3 W DynBoost OFF)* | `~66 / 70°C` | `~75°C` | `134.6` *(134.5)* | `2800 / 3600 MHz` | `2200 / 2800 MHz` *(PROVISIONAL)* |
| **Balanced** | `2100 MHz` | `75.6 W` (`-21 W`) | `60.9 / 64°C` | `~68°C` | `127.4` | `2800 / 3600 MHz` | `2200 / 2800 MHz` *(PROVISIONAL)* |
| **Cool** | `1800 MHz` | `60.6 W` (`-36 W`) | `56.3 / 59°C` | `~62°C` | `115.1` | `2400 / 3000 MHz` *(PROVISIONAL)* | `2000 / 2400 MHz` *(PROVISIONAL)* |
| **Efficiency** | `1500 MHz` | `46.4 W` (`-50 W`) | `51.3 / 54°C` | `~56°C` | `101.8` | `2000 / 2400 MHz` *(PROVISIONAL)* | `1800 / 2200 MHz` *(PROVISIONAL)* |

- `Efficiency` is intentionally named to avoid colliding with GCC's firmware `Eco` mode.
- The `140 W` GPU limit requires GCC/firmware TPP signaling; no profile is labeled `140 W`.
- Custom EC fan-curve writes (`SetFanIndexValue`) and `SetFanModeNotify` (no getter, unverifiable) are intentionally omitted; EC curve viewing is read-only.

---

## Validation Status Matrix

| Feature | Status | Notes |
|---|---|---|
| EC telemetry, RPM decode, tach-underflow filter (`>=6800 @ duty=0`) | **Validated live** | Verified against GCC modes and HWiNFO64 |
| Fixed fan control, `Step`/`Auto`/`Quiet`, `DynamicBoost` inverted restore | **Validated live + kill-tested** | Full Stage 5b/5c/6d matrix on `HardwareReconciler` |
| CPU frequency caps (`PROCFREQMAX`=E, `PROCFREQMAX1`=P) | **Validated live + kill-tested** | Thread-pinned PDH probe verified |
| GPU clock locks & power limit restore | **Validated live + kill-tested** | `nvidia-smi` + `CudaLightProbe` + stale marker recovery |
| Battery charge stop (`Policy=4` / `Policy=0`) | **Validated live** | Read-back verified on write (`60% ↔ 80%`) |
| Out-of-process watchdog & deterministic mid-write kills | **Validated live** | App kill, watchdog kill, 10 s hang (no trigger), 40 s hang (trigger), pause-point kills |
| 2-tier clamp & staged fan release ladder | **Validated on real sensors** | Real-sensor runs (`Run A` 15-min soak, `Run B` lowered-threshold clamp triggers) |
| Sensor fault paths (missing read, freeze, HWiNFO divergence, fan-duty cross-check) | **Unit-tested & Sim-only** | Not yet validated against a real failing hardware sensor |
| `%ProgramFiles%` install, ACLs, `--start-minimized`, single-instance, zero-UAC Task Scheduler | **Validated live** | Stage 7b idle verification (`L1`–`L4` all PASS) |
| Cool / Efficiency / Battery CPU caps | **Provisional** | Pending a dedicated CPU-bound sweep |

---

## Swiss Blueprint Desktop UI (`AORUS//GRID-36`)

Launch `AorusControl.App.exe` (works **read-only** without Admin; run elevated for hardware writes):

| Page | Purpose |
|---|---|
| **`01 // OVERVIEW & TELEMETRY`** | Live CPU/GPU/fan/battery KPI cards, 120-sample trend chart, MemJunc advisory pill, active overrides summary, Reset Peaks |
| **`02 // PROFILES & CURVES`** | Performance/Balanced/Cool/Efficiency selector, `5×4` Fan×Power safety matrix sourced straight from `ProfileSafetyFloor`, requested vs verified read-back table, Dynamic Boost toggle, read-only EC fan curve |
| **`03 // THERMAL SAFETY`** | Governor Arm/Disarm (OFF on launch unless opted in), atomic threshold editor (no LostFocus snap), 2-tier clamp caps, ladder settings, validation badges, non-persisted Test-Session presets, Sim Input bar (`Alarms Stay Real`) |
| **`04 // TELEMETRY & LOGS`** | Start/stop CSV (`gov_armed` & `guard_tier` trailing columns) & governor logs, configurable global Mark Event hotkey (`Win32 1409` decoding), streaming background full-CSV cutoff scan, Recycle-Bin log hygiene preview, non-admin Event 41 & stale-watchdog forensics |
| **`05 // POWER & BATTERY`** | EC-persistent battery charge stop (`Health 60%`, `Balanced 80%`, `Full 100%`, custom `50–95%`) with read-back verification, AC drain tracker, managed power plan controls, pinned clock probe, and **Stage 7b `05.4` Startup, Autostart & Boot Recovery** card |

### Pure In-Memory Preview Mode (Zero Hardware / Zero Settings Writes)
Render any page state without constructing `AppCoordinator`, `WatchdogSupervisor`, or hardware adapters:

```powershell
.\src\AorusControl.App\bin\Release\net8.0-windows\AorusControl.App.exe --ui-swiss-preview <preset>
```

Available presets:
- Overview: `overview-normal`, `overview-warning`, `overview-clamp-mod`, `overview-clamp-hard`, `overview-sensor-fault`, `overview-cutoff`, `overview-dgpu-sleep`, `overview-full-120`
- Profiles: `profiles-normal`, `profiles-floor-lift-mismatch`
- Thermal Safety: `safety-log-only`, `safety-armed-clamp-test-mode`, `safety-fault-validation-err`
- Telemetry & Logs: `logs-idle-clean`, `logs-recording-cutoff-found`, `logs-nonadmin-forensics-hotkey-fail`
- Power & Battery: `power-normal-80`, `power-managed-ac-drain`, `power-nonadmin-mismatch`, `power-stage7b-autostart-locked`, `power-stage7b-autostart-ready`

---

## `aorusctl` CLI Reference

Built at `src\AorusControl.Cli\bin\Release\net8.0-windows\aorusctl.exe`:

| Command | Mode | Description |
|---|---|---|
| `aorusctl --once [--no-nvml]` | Read-only | One-shot snapshot of EC, NVML, Windows power, HWiNFO64, and `ThermalGuard` |
| `aorusctl --cli [--interval <ms>] [--cpu-cutoff <C>] [--gpu-cutoff <C>] [--log <path>] [--no-nvml]` | Read-only | Continuous console monitor + optional CSV log |
| `aorusctl --diff [--interval <ms>] [--log <path>] [--no-nvml]` | Read-only | Live EC/WMI state differ for reverse-engineering OEM mode switches |
| `aorusctl --governor [--interval <ms>] [--cpu-warn/clamp/stepdown <C>] [--gpu-warn/clamp/stepdown <C>] [--log <path>] [--csv <path>] [--no-nvml]` | Log-only | Runs temperature governor without writing hardware |
| `aorusctl --analyze-session <telemetry.csv> [--hwinfo-csv <hwinfo.csv>] [--replay-governor] [--no-hwinfo]` | Offline | Summarizes peaks, thresholds, manual marks, full-CSV cutoff scan, and governor replay |
| `aorusctl --replay-legacy-gpu <legacy-gpu.csv>` | Offline | Replays older HWiNFO/CSV GPU logs through governor logic |
| `aorusctl --list-hwinfo-temps` | Read-only | Lists HWiNFO64 shared-memory temperature sensors |
| `aorusctl --sample-cpu-temp [--samples <1..30>] [--no-nvml]` | Read-only | Samples CPU temperature sources for cross-check tuning |
| `aorusctl --check-crash` / `--check-stale-gpu-lock` | Read-only | Checks Event 41, stale watchdog state files, and stale GPU clock markers |
| `aorusctl --set-charge-limit <50..95>` / `--set-charge-full` | Write (Admin) | Sets EC-persistent battery charge stop (`Policy=4` / `Policy=0`) with read-back |
| `aorusctl --verify-cpu-caps` | Write (Admin) | Verifies `PROCFREQMAX` / `PROCFREQMAX1` mapping via pinned PDH probes |
| `aorusctl --verify-gpu-lock [--max-clock <210..600>]` / `--probe-gpu-boost` | Write (Admin) | Verifies `nvidia-smi --lock-gpu-clocks` with `CudaLightProbe` |
| `aorusctl --gpu-sweep` | Write (Admin) | Guided benchmark sweep (unlocked / DynBoost OFF / `2100` / `1800` / `1500 MHz` + heat-drift repeat) |
| `aorusctl --test-fan-watchdog [--duty <57..229>]` | Kill-test (Admin) | Exercises fan override + watchdog crash recovery |
| `aorusctl --test-ec-watchdog --target <nvthermal\|autofan\|stepfan\|dynamicboost\|aiboost>` | Kill-test (Admin) | Exercises individual EC flag watchdog recovery |
| `aorusctl --test-power-watchdog` / `--test-gpu-watchdog [--max-clock <210..600>]` | Kill-test (Admin) | Exercises power-plan / GPU-lock watchdog recovery |
| `aorusctl --probe-wmi-coupling` / `--restore-dynamic-boost` | Probe (Admin) | Tests EC flag coupling and restores Dynamic Boost baseline via getter |
| `aorusctl --reclone-plan [--base-plan "<name>"]` | Write (Admin) | Re-clones managed `AorusControl` Windows power scheme |
| `aorusctl --test-gpu-power-limit [--watts <45..140>]` | Write (Admin) | Tests GPU power limit write/restore |

---

## Build, Test, Install & Uninstall

### Prerequisites
- Windows 10/11 x64
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Optional (recommended): [HWiNFO64](https://www.hwinfo.com/) with **Shared Memory Support** enabled (for CPU package power, GPU hotspot, and GPU memory junction)
- Optional (for GPU control): NVIDIA driver with `nvidia-smi`

### Build & Run Unit Tests
```powershell
dotnet build AorusControl.sln -c Release
.\tests\AorusControl.Core.Tests\bin\Release\net8.0-windows\AorusControl.Core.Tests.exe
```
Expected result: `Build succeeded (0 errors)`, **`139 passed, 0 failed`**, and all 4 sibling `aorus-watchdog.{exe,dll,runtimeconfig.json,deps.json}` files copied next to `AorusControl.App.exe`.

### Hardened `%ProgramFiles%` Install (Optional — Required for Zero-UAC Autostart)
From an **elevated Administrator PowerShell** (with `AorusControl.App` closed):
```powershell
.\scripts\install-aoruscontrol.ps1
# Optional: pass -MigrateSettings to copy workspace aorus-settings.json once
```
This installs binaries to `C:\Program Files\AorusControl`, creates `C:\ProgramData\AorusControl\State\logs`, and applies Admin/SYSTEM-write-only ACLs (`BUILTIN\Users` = `ReadAndExecute`).

### Uninstall
From an **elevated Administrator PowerShell**:
```powershell
.\scripts\uninstall-aoruscontrol.ps1
# Optional: pass -PurgeState to also delete C:\ProgramData\AorusControl\State
```

---

## Repository Structure

```text
├── LICENSE                        # MIT License
├── docs/
│   ├── wmi-map.md                 # Empirically verified AORUS 16X ASG (BIOS FF2) WMI map
│   ├── PORTING.md                 # Staged P0→P7 guide & touchpoints for other laptops
│   ├── AGENT_PORTING_PROMPT.md    # Drop-in playbook & prompts for local coding agents
│   └── screenshots/               # Stage 7 Swiss Blueprint UI screenshots (1280×800)
├── scripts/
│   ├── probe-laptop.ps1           # 100% read-only discovery tool for any Windows laptop
│   ├── install-aoruscontrol.ps1   # Hardened %ProgramFiles% + %ProgramData% installer
│   └── uninstall-aoruscontrol.ps1 # Clean Task Scheduler + binary remover
├── src/
│   ├── AorusControl.Core/         # Hardware adapters, models, policy, reconciler, watchdog protocol
│   ├── AorusControl.App/          # WPF Swiss Blueprint shell, ViewModels, tray, single-instance
│   ├── AorusControl.Cli/          # aorusctl CLI monitor, diff, sweep, analyzer & kill-tests
│   └── AorusControl.Watchdog/     # Standalone out-of-process failsafe restorer
├── tests/
│   └── AorusControl.Core.Tests/   # 139 standalone unit & mocked-hardware tests
└── AorusControl.sln
```

---

## License & Disclaimer

Licensed under the [MIT License](LICENSE). Not affiliated with, endorsed by, or supported by GIGABYTE Technology Co., Ltd. or AORUS. Controlling laptop Embedded Controllers (EC), fans, power limits, and clock ceilings carries hardware risk if misconfigured. Your laptop's firmware and silicon protections remain the primary thermal safeguard; this software makes no guarantee of preventing throttling, crashes, or hardware shutdowns. Always keep unverified models read-only, verify getters per flag, test single levers at idle with the watchdog armed, and prepare a recovery plan before writing hardware state.
