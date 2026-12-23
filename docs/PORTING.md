# Porting AorusControl to Another Laptop

This guide walks through adapting AorusControl from the reference **GIGABYTE AORUS 16X ASG (BIOS `FF2`)** to any other Windows laptop—whether another Gigabyte/AORUS model, ASUS ROG, Lenovo Legion, MSI, Acer, HP Omen, Alienware, Clevo/Tongfang, or a laptop with no usable EC WMI interface at all.

If you are working with a local coding agent (Claude Code, Antigravity, Codex, Cursor, Gemini CLI), pair this guide with [`docs/AGENT_PORTING_PROMPT.md`](AGENT_PORTING_PROMPT.md).

---

## Default Endpoint: Read-Only Support

**Read-only support is the safe, recommended endpoint for any new laptop model.** Out of the box, `HardwareCompatibilityGate` (`src/AorusControl.Core/Services/HardwareCompatibilityGate.cs`) matches DMI/SMBIOS (`Manufacturer`, `Model`, `SystemSKUNumber`) against `VerifiedModels`. Any unverified laptop runs **strictly read-only**—all EC, GPU, and power-plan writes are refused in both the GUI and `aorusctl`.

Even without unlocking writes, you still get:
- 1 Hz telemetry logging (`WriteThrough` CSV + HWiNFO64 shared memory)
- Offline replay (`aorusctl --analyze-session <csv> --replay-governor`)
- Full-CSV `guard_state == Cutoff` scanning
- Event 41 & crash forensics (excluding Fast Startup false alarms)
- Read-only `scripts/probe-laptop.ps1` discovery

**Unlocking writes (`P3+`) is optional, opt-in, and strictly per-flag / per-lever.** Never add a model to `HardwareCompatibilityGate.VerifiedModels` until every enabled lever has passed individual idle read-back verification **and** a forced-kill watchdog restore test.

---

## Recovery Plan Before Writing Anything (Mandatory for `P3+`)

Before enabling or testing **any** hardware write on a new laptop:
1. **Create a Windows System Restore Point** and note your current BIOS version.
2. **Back up your current Windows power plans** (`powercfg /export "<backup.pow>" <GUID>`).
3. **Know your laptop's EC hard-reset sequence** (typically unplug AC, shut down, hold power button `15–30 s` until LEDs flash/cycle) in case an EC flag latches fans off or stalls a sensor.
4. **Keep your OEM control utility closed during tests**, but know how to launch it and reset back to its `Normal` / `Default` mode.
5. **Have your BitLocker recovery key accessible** if encrypted (in case a BIOS/EC reset clears TPM state).
6. **Never leave `Auto-Arm` or Task Scheduler autostart enabled** until `P3`–`P6` are complete.

---

## Staged Porting Roadmap (`P0 → P7`)

Never enable hardware writes before completing discovery, a recovery plan, and per-flag kill-tests. Every stage has a hard pass/fail gate.

| Stage | Goal | Writes Allowed | Pass Gate |
|---|---|---|---|
| **P0** | Read-only hardware & WMI discovery (`probe-laptop.ps1`) | **None** | `laptop-probe-report.md` + `.json` generated while elevated |
| **P1** | Passive OEM mode diffing (**Recommended stop point for read-only support**) | **None** | Vendor-specific `docs/wmi-map.md` documents getters, setters, units, and modes |
| **P2** | Code adaptation & unit tests (keep `HardwareCompatibilityGate` locked initially) | **None** (mocked tests) | `dotnet build` (`0` errors) + `CoreTests` green |
| **P3** | *(Optional)* Per-flag idle write tests + watchdog kill-tests | **Idle, 1 lever at a time** | Every writable EC flag/fan/GPU/power lever passes kill-test & restores baseline via getter |
| **P4** | *(Optional)* CPU topology & frequency-cap check | **Idle/short PDH probe** | `PROCFREQMAX` / `PROCFREQMAX1` mapping confirmed on your CPU |
| **P5** | *(Optional)* GPU sweep & profile calibration | **Supervised benchmark** | Measured wattage/temps drive profile defaults & `ProfileSafetyFloor` |
| **P6** | *(Optional)* Log-only soak + lowered-threshold armed test | **Supervised load** | Zero false clamps on real logs; real clamp/ladder/release verified safely |
| **P7** | *(Optional)* Hardened `%ProgramFiles%` install & reboot verification | **Install/Task Scheduler** | `L1`–`L4` + 2-reboot recovery test pass |

---

## P0 — Run the Read-Only Discovery Probe

Run from an **elevated Administrator PowerShell** (works non-admin too, but `root\wmi` enumeration requires Admin):

```powershell
.\scripts\probe-laptop.ps1
```

This writes `laptop-probe-report.md` and `laptop-probe-report.json` under `logs\probe-<timestamp>\` without invoking any WMI write methods or touching the registry.

Inspect:
- **Manufacturer / Model / BIOS / SKU**
- **CPU cores/threads** & whether `PROCFREQMAX` / `PROCFREQMAX1` are readable
- **GPU adapters** & whether `nvidia-smi` reports supported graphics clocks
- **Matched `root\wmi` classes**, separating **read methods** from **write methods**
- **HWiNFO64 Shared Memory** availability

---

## P1 — Passive OEM Mode Diffing

With your OEM utility open (e.g., GCC, Armoury Crate, Lenovo Vantage, MSI Center, Omen Gaming Hub, AWCC):

1. **Log WMI method calls (read-only trace):**
   - Check the current state of `Microsoft-Windows-WMI-Activity/Operational` with `wevtutil gl Microsoft-Windows-WMI-Activity/Operational`.
   - Enable it temporarily (`wevtutil sl Microsoft-Windows-WMI-Activity/Operational /e:true`).
   - Switch through each OEM mode one by one (**Silent/Eco → Balanced/Normal → Performance/Gaming → Turbo**).
   - Read recent events in PowerShell (`Get-WinEvent -LogName "Microsoft-Windows-WMI-Activity/Operational" -MaxEvents 100`) to see exact class/method names your OEM app invokes.
   - Restore the log's original enabled state (`wevtutil sl ... /e:false` if it was disabled).
2. **Snapshot read-only getters per mode:**
   - On Gigabyte/AORUS models, run `aorusctl --diff --log diff.log` while toggling modes and fan presets.
   - On other vendors, write a small PowerShell getter snapshot script calling **only** the read methods discovered in P0.
3. **Check quirks before writing anything:**
   - **Fan RPM encoding:** Gigabyte AORUS byte-swaps 16-bit RPM (`48656 -> 4286`); other vendors often return plain little-endian RPM.
   - **Duty scale:** AORUS uses `0..229`; many laptops use `0..100` (`%`) or `0..255`.
   - **Underflow / idle stall:** Note bogus tach spikes at duty `0` (AORUS emits `>=6800 RPM` at `0` duty).
   - **dGPU sleep (Optimus / D3cold):** Note whether GPU temp returns `0` when sleeping so the governor doesn't misread it as `0°C` or trigger missing-read faults.
   - **Flag polarity (critical lesson from AORUS 16X ASG):** Never assume `SetFoo(1)` makes `GetFoo() == 1`. On the reference AORUS 16X ASG (BIOS `FF2`), **`SetDynamicBoostStatus` is inverted** (`GetDynamicBoostStatus == NOT SetDynamicBoostStatus` — calling `SetDynamicBoostStatus(1)` actually turned Dynamic Boost **OFF** and pinned the RTX 4070 Laptop GPU limit to `95.00 W`!). Record observed polarity per flag and always restore by driving the **getter** back to baseline.
   - **Ordering pitfalls (critical lesson from AORUS 16X ASG):** Calling `SetFixedFanStatus(1)` **before** `SetFixedFanSpeed(duty)` latches **`0 RPM`** on BIOS `FF2`. Always verify exact write ordering at idle with your eyes on RPMs and temps.
   - **Missing getters:** If a setter has no getter (e.g., `SetFanModeNotify` on AORUS), mark it **unverifiable** and do not probe it blind.
4. **Update `docs/wmi-map.md`** with your laptop's confirmed table before editing code.

---

## P2 — Code Touchpoints & Hardcoded Assumptions

Update only the layers that differ for your laptop. Keep `AppCoordinator`, `HardwareReconciler`, `WatchdogSupervisor`, `ThermalGuard`, and the WPF views intact.

| File | Current AORUS 16X ASG Assumption | What to Change for Your Laptop |
|---|---|---|
| `src/AorusControl.Core/Services/HardwareCompatibilityGate.cs` | `VerifiedModels` contains only `GIGABYTE AORUS 16X ASG` (SKU `X6LASG`, BIOS `FF2`) | Keep **unchanged (read-only)** until P3+ kill-tests pass; only then add your exact `Manufacturer` / `Model` / `Sku` / `VerifiedBios` |
| `src/AorusControl.Core/Hardware/GigabyteWmiReader.cs` | `root\wmi` class `GB_WMIACPI_Get`; `ByteSwap16` RPM; `0..229` duty scale; `GetFanIndexValue` (`Temperture` typo, indices `0..14`); `GetChargePolicy`/`GetChargeStop`; `GetDynamicBoostStatus`/`GetAIBoostStatus`/`GetPEGorSG` | Adapt class/method names (or create an `IEcTelemetryReader` adapter for your vendor), fix RPM endianness and duty-to-percent scale, map `GpuTempSleeping` correctly |
| `src/AorusControl.Core/Hardware/GigabyteWmiWriter.cs` | `root\wmi` class `GB_WMIACPI_Set`; `SetFixedFanSpeed` **before** `SetFixedFanStatus(1)`; duty range `57..229`; inverted `SetDynamicBoostStatus` restore; `SetChargePolicy` (`4`/`0`) before `SetChargeStop` (`50..95`) | Implement only levers verified in P1/P3; preserve getter-as-source-of-truth restore loop and polarity check; return unsupported cleanly for missing features |
| `src/AorusControl.Core/Hardware/WindowsPowerController.cs` | `PROCFREQMAX` = E-cores, `PROCFREQMAX1` = P-cores (`i7-14650HX`); `DefaultBasePlanName = "Gaming (3.6GHz Cap)"`; `MinGovernorClampEcoreMHz = 1200`, `MinGovernorClampPcoreMHz = 1600` | Verify core mapping in P4 (on non-hybrid Intel/AMD CPUs both or only `PROCFREQMAX` may apply); set your preferred base Windows power scheme name and safe clamp floors |
| `src/AorusControl.Core/Hardware/PerCoreClockProbe.cs` | Hardcoded thread affinity masks (`0xFFFF` = P-cores `0–15`, `0xFF0000` = E-cores `16–23`) | Compute P-core / E-core masks from your CPU topology (e.g., `GetLogicalProcessorInformationEx`) or use a single mask on homogeneous CPUs |
| `src/AorusControl.Core/Hardware/GpuClockController.cs` | `nvidia-smi --lock-gpu-clocks` range `210..3105 MHz`; `MinGovernorClampMaxMHz = 900`, `MaxGovernorClampMaxMHz = 2400` | Read your GPU's real supported clock range from P0 (`SupportedGfxMinMHz..SupportedGfxMaxMHz`) and adjust safe clamp floors |
| `src/AorusControl.Core/Hardware/NvmlReader.cs` | NVIDIA `nvml.dll` via P/Invoke | Works as-is for NVIDIA GPUs; disable/stub cleanly if AMD/Intel-only |
| `src/AorusControl.Core/Hardware/HwinfoSharedMemoryReader.cs` | Sensor label matching for Intel `i7-14650HX` + RTX 4070 Laptop (`GPU Memory Junction`, `GPU Hotspot`, `CPU Package`, `Core Max`) | Run `aorusctl --list-hwinfo-temps` and adjust label regexes if your CPU/GPU exposes different names |
| `src/AorusControl.Core/Services/CompanionProcessDetector.cs` | Detects `GCC`, `AutoPowerPlan`, `MSIAfterburner` | Add your OEM control app / power-plan helper process names so conflict warnings stay accurate |
| `src/AorusControl.Core/Models/ProfileModels.cs` | Profile GPU clocks (`unlocked / 2100 / 1800 / 1500 MHz`), CPU caps, `FanReleaseLadder` rungs (`183 / 160`), `ThermalGuardSettings` (`88/92 · 82/85 · 98°C` unarmed, `97/89/100°C*` armed) | Recalibrate from P5/P6 data; keep unmeasured caps tagged `AcCpuCapsProvisional = true` / `BatteryCapsProvisional = true` |
| `src/AorusControl.Core/Services/ProfileSafetyFloor.cs` | `5×4` Fan×Power matrix derived from AORUS 16X ASG thermals | Re-derive minimum fan duties from your P5/P6 thermal measurements; keep `Quiet` blocked on high-wattage profiles |
| `src/AorusControl.Core/Services/HardwareFailsafeRestorer.cs` | Safe EC restore sequence (`ReleaseFixedFans` → other EC flags → `StepFan(1)` last → normal caps → original plan → GPU reset) | Match your laptop's verified safe restore sequence (especially any latch ordering pitfall!) |
| `src/AorusControl.Core/Services/TelemetrySanity.cs` | Stall tach filter `>=6800 RPM @ duty=0`; GPU power outlier filter | Tune RPM ceiling and GPU max adapter wattage ceiling for your laptop |
| `src/AorusControl.App/Services/SwissBlueprintPreview.cs` & `SwissBlueprintWindow.xaml` | UI title (`AORUS//GRID-36`), unit label (`i7-14650HX · RTX 4070 · 230W AC`) | Cosmetic branding update after functional verification |

### Graceful Degradation When Your Laptop Lacks a Feature

- **No usable EC WMI interface (or locked BIOS):** Leave `GigabyteWmiReader`/`Writer` reporting unavailable (`IsAvailable = false`). You still get **Windows power plan CPU caps**, **NVIDIA GPU clock locks**, **HWiNFO64 telemetry**, **CSV logging & replay**, **full-CSV cutoff scans**, **Event 41 forensics**, and **tiered `ThermalGuard` alerts**.
- **Non-hybrid CPU (AMD Ryzen / older Intel):** Map both profiles or single cap to `PROCFREQMAX` and update `PerCoreClockProbe` to use all logical cores as one group.
- **AMD / Intel-only GPU (no `nvidia-smi`):** Disable GPU clock locking & NVML polling (`PollNvml = false`); govern on CPU temps (and HWiNFO GPU temp if available).
- **No battery charge-stop WMI method:** Return unsupported from `SetBatteryChargeLimit(...)` and disable `05.1` write buttons.
- **No `AutoPowerPlan.exe`:** Leave `CompanionProcessDetector` harmlessly returning `false`.

---

## P3 — Single-Lever Idle Write Tests & Mandatory Watchdog Kill-Tests

**Rule:** Never test two levers at once. Close your OEM utility first, take a full baseline snapshot (`aorusctl --once`), and test **at idle only**.

1. **Test one lever at a time** (e.g., fixed fan duty, then each EC mode flag, then GPU lock, then power plan).
2. **Immediately verify the getter reflects the write**—and wait a few seconds before concluding a flag is unsupported.
3. **Run the watchdog kill-test for every lever you enable:**
   - `aorusctl --test-fan-watchdog --duty <safe-high-duty>`
   - `aorusctl --test-ec-watchdog --target <flag>`
   - `aorusctl --test-power-watchdog`
   - `aorusctl --test-gpu-watchdog --max-clock 600`
4. **Hard pass requirement:** After force-killing the parent process, `aorus-watchdog.exe` must restore the exact baseline getters, active Windows plan, and GPU lock state. Do **not** proceed to P5/P6 for any lever that fails kill-test recovery.

---

## P4 — CPU Topology & Cap Verification

Run:
```powershell
.\src\AorusControl.Cli\bin\Release\net8.0-windows\aorusctl.exe --verify-cpu-caps
```
Confirm:
- Setting `PROCFREQMAX` caps the expected core group without unexpectedly capping the other (or caps all cores on non-hybrid CPUs).
- Setting `PROCFREQMAX1` behaves as expected for your topology.
- Original Windows power plan is restored afterwards.

---

## P5 — GPU Sweep & Profile Calibration

1. Run the guided sweep at fixed high fans (`aorusctl --gpu-sweep`) using a repeatable built-in benchmark (same camera/scene, cool-down target between runs, final repeat of Run 1 to detect heat drift).
2. Record **average/peak watts, EC temp, NVML temp, hotspot temp, enforced power limit, and FPS** (label FPS with the specific benchmark name—never as a universal percentage).
3. Update `ProfileModels.cs` and `ProfileSafetyFloor.cs` from your measured curves.
4. Keep any unmeasured CPU caps or battery caps tagged **`PROVISIONAL`**.

---

## P6 — Log-Only Soak & Safe Armed Validation

1. **Log-only thermal soak:** Play a demanding game for `10–15 min` with Governor Actions **OFF**, CSV logging **ON**, and `HWiNFO64` SHM enabled.
2. **Offline replay:**
   ```powershell
   .\src\AorusControl.Cli\bin\Release\net8.0-windows\aorusctl.exe --analyze-session <telemetry.csv> --replay-governor
   ```
   Tune `GovernorThresholds` until there are **zero false Clamps and zero false SensorFaults** on real steady gaming loads.
3. **Lowered-threshold armed run (Test-Session Mode):** Using the non-persisted Test-Session preset on page `03`, safely trigger real `Warning → Clamp(Moderate) → Clamp(Hard) → StepDown → Ladder Release` at safe temperatures (e.g., GPU Warn `70` / Clamp `74°C`).
4. **Confirm full-CSV cutoff scan** shows expected results across all transitions and gaps.
5. **Restore default thresholds** and verify `aorus-settings.json` has zero test-session residue.

---

## P7 — Hardened `%ProgramFiles%` Install & Daily-Use Verification

1. Build Release: `dotnet build AorusControl.sln -c Release`
2. Run all unit tests: `.\tests\AorusControl.Core.Tests\bin\Release\net8.0-windows\AorusControl.Core.Tests.exe`
3. Install elevated: `.\scripts\install-aoruscontrol.ps1`
4. Verify:
   - `C:\Program Files\AorusControl\AorusControl.App.exe` + sibling `aorus-watchdog.{exe,dll,runtimeconfig.json,deps.json}`
   - `C:\ProgramData\AorusControl\State\logs` ACLs (`Owner=BUILTIN\Administrators`, inheritance disabled, `Users=RX`)
   - `--start-minimized` starts hidden in tray and a second launch wakes it cleanly
   - Optional Zero-UAC Task Scheduler logon task starts elevated with zero prompt
   - Leave `Auto-arm` OFF until you have completed P6 cleanly!

### Manual Rollback Steps (After Reboot / Autostart Testing)

If an autostart, auto-arm, or reboot recovery test is interrupted at any stage, run these steps from an **elevated Administrator PowerShell**:

1. **Stop running processes:**
   ```powershell
   Get-Process -Name "AorusControl.App","aorus-watchdog" -ErrorAction SilentlyContinue | Stop-Process -Force
   ```
2. **Remove the scheduled logon task:**
   ```powershell
   schtasks.exe /Delete /TN "\AorusControl\AorusControlElevatedAutostart" /F
   ```
3. **Reset Auto-Arm & the boot-loop breaker** in `C:\ProgramData\AorusControl\State\aorus-settings.json` (set `Stage7.AutostartEnabled = false`, `AutoArmGovernorOnLaunch = false`, `ConsecutiveUncleanAutoArmBoots = 0`, `BootLoopBreakerTripped = false` — or click **Disable** / **Reset Breaker** on page `05.4`).
4. **Confirm active Windows power plan is not stranded on `AorusControl`:**
   ```powershell
   powercfg /getactivescheme
   # If stranded, restore your original plan GUID:
   powercfg /setactive <ORIGINAL_PLAN_GUID>
   ```
5. **Reset any leftover GPU clock lock & marker:**
   ```powershell
   nvidia-smi --reset-gpu-clocks
   Remove-Item "C:\ProgramData\AorusControl\State\logs\gpu-clock-lock.marker" -Force -ErrorAction SilentlyContinue
   ```
6. **Confirm baseline getters:**
   ```powershell
   .\src\AorusControl.Cli\bin\Release\net8.0-windows\aorusctl.exe --once
   nvidia-smi -q -d PERFORMANCE | Select-String "Applications Clocks Setting"
   ```
   *(To remove the installed binaries too, run `.\scripts\uninstall-aoruscontrol.ps1`.)*
