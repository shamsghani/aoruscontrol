# AORUS 16X ASG — WMI & Control Surface Map

> **Reference Hardware Map:** This document records the empirically verified WMI & hardware control surface for the **GIGABYTE AORUS 16X ASG (BIOS `FF2`)**. The early sections retain Phase 2 discovery notes for provenance; full runtime control is implemented behind the single-writer `AppCoordinator` / `HardwareReconciler` stack and out-of-process `heimdall-failsafe.exe`.
>
> **Adapting to a different laptop?** Do not assume any method, duty scale, or polarity below matches your model. Start with [docs/PORTING.md](PORTING.md), [docs/AGENT_PORTING_PROMPT.md](AGENT_PORTING_PROMPT.md), and `scripts/probe-laptop.ps1`.

---

## 1. Confirmed Hardware Profile
- **Manufacturer / Model:** `GIGABYTE AORUS 16X ASG` (SKU `X6LASG`)
- **BIOS Version:** `FF2` (`2026-01-29`)
- **CPU:** Intel Core `i7-14650HX`
- **GPU:** NVIDIA GeForce `RTX 4070 Laptop GPU` (95 W rated / 140 W max in NVML) + Intel UHD Graphics
- **RAM:** 16 GB

---

## 2. WMI Namespace & Classes (`root\wmi`)
- `GB_WMIACPI_Get` — Read-only EC/BIOS query methods (requires Administrator privilege)
- `GB_WMIACPI_Set` — EC/BIOS write methods *(Phase 2 allows ONLY `SetChargePolicy` & `SetChargeStop`)*
- `GB_WMIACPI_Event` — WMI event notifications
- `GB_WMIACPI_Data` — Data property class

### Empirically Confirmed `GB_WMIACPI_Get` Methods on BIOS `FF2`
*(Verified via `heimdallctl --diff` capture in `gcc-diff-20261210-141214.log`)*

| Method | Return / Out Params | Confirmed Behavior / Units |
|---|---|---|
| `getCpuTemp` | `Data: UInt16` | CPU temperature in °C |
| `getGpuTemp1` | `Data: UInt16` | GPU temperature in °C |
| `getGpuTemp2` | `Data: UInt16` | Returns `0` on this model |
| `getRpm1`, `getRpm2` | `Data: UInt16` | Byte-swapped 16-bit RPM: `((v & 0xFF) << 8) \| ((v >> 8) & 0xFF)` (`48656 -> 4286`) |
| `GetCPUFanDuty`, `GetGPUFanDuty` | `Data: UInt8` | Raw duty `0–229` on AORUS |
| `GetFanIndexValue` | In: `Index: UInt8`<br>Out: `Temperture: UInt8`, `Value: UInt8` | Firmware spelling is `Temperture`. Indices `0..14` form the EC step curve |
| `GetAutoFanStatus` | `Data: UInt8` | `0` or `1` (`1` in Gaming/Creator/Power) |
| `GetFixedFanStatus` | `Data: UInt16` | `0` or `1` (`1` in Turbo or Custom Fixed) |
| `GetStepFanStatus` | `Data: UInt16` | `0` or `1` (`1` in Turbo, Custom Dynamic, or Custom Fixed) |
| `GetFixedFanSpeed`, `GetFanAdjustStatus`, `GetFanPWMStatus` | `Data: UInt16` / `UInt8` | All three echo the fixed duty byte (`0–229`: `229` in Turbo, `171` at 75% Custom Fixed) |
| `GetPEGorSG` | `Data: UInt8` | **Echoes live EC fan duty (`0–229`) on BIOS `FF2`** (e.g., `68` Eco, `75/82/89` Gaming, `229` Turbo, `57` Silence, `132` Dynamic, `171` Fixed). **Do not write `SetPEGorSG`.** |
| `GetNvThermalTarget` | `Data: UInt8` | `1` = Eco/Quiet/Meeting target (`SetQuietMode`), `0` = Off |
| `GetDynamicBoostStatus` | `Data: UInt8` | NVIDIA Dynamic Boost flag |
| `GetAIBoostStatus` | `Data: UInt8` | AI Boost status flag |
| `GetChargePolicy` | `Data: UInt16` | `4` = Charge stop limit active; `0` = Full capacity |
| `GetChargeStop` | `Data: UInt16` | Charge stop % (`60` Health, `80` Balanced, `97` read back when Policy=`0`) |
| `GetBatteryHealth`, `GetSmartCharge`, `GetSleepUSBCharge`, `GetBirightnessOff`, `GetBluetooth`, `GetCamera`, `GetTouchPad`, `GetWiFi`, `GetPEG2orSG2`, `CheckHeavyLoading`, `getAiPowerCtlCapability` | `Data` / `Status` | Supported on BIOS `FF2` |

### Confirmed Unsupported on BIOS `FF2` (23 Getters)
`GetBatteryNCM`, `GetBrightness`, `GetCamera2`, `GetDeepFan`, `GetEcValueBoostStatus`, `GetFanHealth`, `GetHibernationUSBCharge`, `GetMaxCharge`, `GetOnboardLANStatus`, `GetSmartTurbo`, `GetSmartTurboStatus`, `GetTurboMode`, `GetVRStatus`, `GetWhisperMode`, `GetWinkeyBlocking`, `getBatteryLightDisplay`, `getFnKeyLockStatus`, `getHddLightDisplay`, `getKBSetting`, `getPdChargeInStatus`, `getPostAnimate`, `getPwrLightDisplay`, `getSecondDisplay` (plus previously observed `GetSmartCool`, `GetNvPowerConfig`, and `GetThermalData`).

---

## 3. Empirically Confirmed GCC Mode Map

### Fan & Performance Modes
| GCC Mode | `AutoFan` | `FixedFan` | `StepFan` | `NvThermalTarget` | `FixedFanSpeed` | `NVML Limit` | Notes |
|---|---:|---:|---:|---:|---:|---:|---|
| **Eco / Meeting / Power Saving** | `0` | `0` | `0` | `1` | *(ignored)* | ~105–114 W | Quiet EC table |
| **Normal** | `0` | `0` | `0` | `0` | *(ignored)* | ~114–120 W | Standard EC table |
| **Gaming / Creator / Power** | `1` | `0` | `0` | `0` | *(ignored)* | **`140.0 W`** | Aggressive auto-fan + unlocked 140 W GPU limit (`SetTppStatus(1)`) |
| **Turbo** | `0` | `1` | `1` | `0` | `229` | `140.0 W` (on entry) | 100% locked fans (`229/229`) |
| **Custom Dynamic** | `0` | `0` | `1` | `0` | *(ignored)* | ~120 W | Writes all 15 curve points (`00..14`) via `SetFanIndexValue` |
| **Custom Fixed** | `0` | `1` | `1` | `0` | `0–229` | ~120 W | Locked at custom fixed duty (`171` = 75%) |

### Battery Charge Modes (Phase 2 — Active Write Support)
Per `GBTService.Helper.RestoreChargeMode`, `SetChargePolicy` is called **first**, then `SetChargeStop` (`UInt8 Data` argument):
| Mode | `SetChargePolicy` | `SetChargeStop` | Read-Back Observed |
|---|---:|---:|---|
| **Health (60%)** | `4` | `60` | `Policy=4`, `Stop=60` |
| **Balanced (80%)** | `4` | `80` | `Policy=4`, `Stop=80` |
| **Custom (`50–95%`)** | `4` | `50..95` | `Policy=4`, `Stop=<pct>` |
| **Full Capacity** | `0` | `100` | `Policy=0`, `Stop=97` |

### Pure OS-Level Non-WMI Toggles
- **Auto refresh rate, Bluetooth, Brightness, Night Light, Windows Power Mode (`Efficiency -> Performance`):** Zero EC WMI changes; handled via standard Windows APIs (`SetDisplayConfig`, WinRT Radio, monitor brightness, `PowerSetActiveOverlayScheme`).
- **AI Power Gear (`Balanced -> AI Auto Gear`):** Handled in software (`AiPowerGearService.exe` / CPU MSRs), no EC WMI change.

---

### Stage 3a-1 Empirical Fan Control Verification (`logs/3a-fan-verify.json`)
Verified one WMI call at a time at idle on battery (`2026-12-13`, GCC closed, `CpuTemp=49..52°C`):
1. `0_Baseline`: `FixedFan=0`, `FixedSpeed=0`, `CpuDuty=0`, `GpuDuty=0`, `Rpm1=0`, `Rpm2=0`.
2. `1_FixedStatus_1` (`SetFixedFanStatus(1)`): `FixedFan` flipped `0 -> 1`, fans remained `0 RPM` because `FixedSpeed` was `0`. **Pitfall:** calling `SetFixedFanStatus(1)` before `SetFixedFanSpeed` latches `0 RPM`.
3. `2_FixedSpeed_229` (`SetFixedFanSpeed(229)`): **Both fans** ramped to max (`Rpm1=6573`, `Rpm2=6091`, `CpuDuty=229`, `GpuDuty=229`, `PEGorSG=229`, `FixedSpeed/FanAdjust/FanPWM=229`) without requiring `SetStepFanStatus(1)` or `SetGPUFanDuty(229)`.
4. `3_GpuDuty_229` (`SetGPUFanDuty(229)`): No additional change (both fans already at `229`).
5. `4_Release_5s` & `5_Release_11s` (`SetFixedFanStatus(0)`): `FixedFan=0` immediately released `CpuDuty/GpuDuty/PEGorSG` back to `0` (`870/811 RPM` at 5s spin-down, `0/0 RPM` at 11s). `FixedSpeed/FanAdjust/FanPWM` remain `229` persistently while `FixedFan=0`.
6. **Safe override order:** Always call `SetFixedFanSpeed(duty)` (`57..229`) **first**, then `SetFixedFanStatus(1)` **second**. Release with `SetFixedFanStatus(0)`.
7. **Unexpected finding:** On battery with the dGPU asleep (Optimus D3), `getGpuTemp1` returns `0` — must be treated as sleeping/unavailable rather than `0°C` in Stage 3d.

---

### Stage 3b Empirical CPU Frequency Cap & Power-Plan Watchdog Verification (`logs/3b-cpu-verify.json`, `watchdog-pwr-20261213-220018.log`)
Verified on `2026-12-13` on Battery (`AutoPowerPlan.exe` stopped) using thread-pinned PDH probes (`0xFFFF` = P-core threads `0–15`, `0xFF0000` = E-cores `16–23`):
1. **Plan clone & activation:** Cloned `'Balanced'` (`381b4222-f694-41f0-9685-ff5bb260df2e`) to `'Heimdall'` (`42adf2ea-aca5-4f1e-b47c-9c75b185ea18`) and verified read-back via `powercfg /q`.
2. **Test A (`PROCFREQMAX=1800`, `PROCFREQMAX1=0`, DC):**
   - Pinned P-cores (`0xFFFF`): `P-peak=2203 MHz` (avg `1723`), `E-peak=1442 MHz`.
   - Pinned E-cores (`0xFF0000`): `P-peak=2141 MHz`, `E-peak=1450 MHz` (avg `1262`).
   - Result: E-cores stayed capped below `1800 MHz` while P-cores boosted uncapped above `1800 MHz`.
3. **Test B (`PROCFREQMAX=0`, `PROCFREQMAX1=1800`, DC):**
   - Pinned P-cores (`0xFFFF`): `P-peak=1454 MHz` (avg `1228`), `E-peak=2143 MHz`.
   - Pinned E-cores (`0xFF0000`): `P-peak=1413 MHz`, `E-peak=2198 MHz` (avg `1586`).
   - Result: P-cores stayed capped below `1800 MHz` while E-cores boosted uncapped above `1800 MHz`.
4. **Confirmed Core-Type Mapping (`i7-14650HX`):** `PROCFREQMAX` controls **E-cores** (`16–23`); `PROCFREQMAX1` controls **P-cores** (`0–15`).
5. **Test C (Configured Defaults):** Verified AC read-back `PROCFREQMAX=2800 MHz, PROCFREQMAX1=3600 MHz` and DC read-back `PROCFREQMAX=2200 MHz, PROCFREQMAX1=2800 MHz`, then restored `'Balanced'`.
6. **Watchdog Power-Plan Kill-Test:** Launched `heimdallctl --test-power-watchdog` (`PID=21696`, `Heimdall` active), force-killed `heimdallctl`; `heimdall-failsafe` (`PID=10964`) detected `PARENT_EXITED_UNCLEAN` and verified restore back to `'Balanced'` (`381b4222-f694-41f0-9685-ff5bb260df2e`).
7. **Base Plan & Live AC/Battery/Sleep/External-Change Verification (`3b-reclone-diff.json`, `app-power-events-20261213-221703.log`):**
   - Added configurable `BasePlanName` (default `'Gaming (3.6GHz Cap)'`), re-cloned `'Heimdall'` (`7d48fb93-fa12-4117-8c24-084d9867c3ce`), confirmed **`0` non-frequency differences** (`powercfg /qh`).
   - AC/Battery switch applied & verified in `42–395 ms` (`P-peak=3499 / E-peak=2750 MHz` AC; `P-peak=2131 / E-peak=2194 MHz` Battery).
   - Modern Standby (S0) wake re-applied in `54–65 ms` while watchdog granted wake grace (`8271 ms` OS stall); `AutoPowerPlan.exe` override triggered external-change warning + amber banner within ~`1.7 s`.
   - Added `PowerEventDebouncer` (`PowerEventDebouncer.cs`) to ignore `0xA` when AC/DC is unchanged and coalesce S0 wake bursts (`2500 ms`) into one re-apply + one clock probe.

---

### Stage 3c Empirical GPU Clock Lock & Reset Verification (`logs/3c-gpu-verify.json`, `logs/3c-power-limit.json`, `watchdog-gpu-20261213-233637.log`)
Verified on `2026-12-13` on `NVIDIA GeForce RTX 4070 Laptop GPU` (Driver `617.14`, CUDA `13.4`):
1. **Supported Clocks (`nvidia-smi -q -d SUPPORTED_CLOCKS`):** Graphics `210..3105 MHz` (`194` steps in `15 MHz` increments); Memory tiers `405 / 810 / 6001 / 7001 / 8001 MHz`.
2. **Pre-Test GPU Background Users (`nvidia-smi pmon -c 1`):** `LockApp.exe`, `NVIDIA Overlay.exe` (x2), `Makalu Monitor.exe`, `Discord.exe`, `TextInputHost.exe`, `dwm.exe`, `explorer.exe`, `WindowsTerminal` — explaining transient `840–2175 MHz` P5/P0 wake-ups at desktop idle.
3. **Lock (`210..600 MHz`) + `CudaLightProbe` (`3.5 s` throttled `nvcuda.dll` copy loop):**
   - `nvidia-smi --lock-gpu-clocks=210,600` succeeded (`LockedProbe`: `17` samples, **`SM = 600..600 MHz`**, `PeakTemp = 39°C`, `PeakPower = 11.1 W`, `Util = 14%`).
   - **Important quirk:** `nvidia-smi -q -d PERFORMANCE` still prints `Applications Clocks Setting : Not Active` even while `--lock-gpu-clocks` is active, so crash-recovery detection relies on `logs/gpu-clock-lock.marker`.
4. **Reset (`--reset-gpu-clocks`) + Read-Back Probe:**
   - Succeeded; unlocked `CudaLightProbe` immediately returned to normal scaling (`17` samples, **`SM = 2175..2175 MHz`**, `PeakTemp = 40°C`, `PeakPower = 16.43 W`), settling back to `525 MHz / P5 / MaxSM = 3105 MHz`.
5. **Watchdog Kill-Test & Startup Stale-Lock Recovery:**
   - Force-killing `heimdallctl --test-gpu-watchdog --max-clock 600` (`PID=20360`) triggered `heimdall-failsafe` (`PID=11652`) -> `PARENT_EXITED_UNCLEAN` -> `ResetGpuClocks: Success=True Verified=True` + marker deletion.
   - Injecting `gpu-clock-lock.marker` with dead `PID=999999` while locked `210..600 MHz` -> `heimdallctl --check-stale-gpu-lock` (`TryRecoverStaleLockOnStartup`) recovered and cleared the marker.
6. **Power Limit (`nvidia-smi -pl 95`):** Returned `ExitCode=0` with stdout `"Changing power management limit is not supported in current scope for GPU: 00000000:01:00.0."` — confirmed unsupported/blocked; `enforced.power.limit` fluctuates dynamically via Dynamic Boost (`112–140 W`).

---

### Stage 3d Sensor Sanity, dGPU Sleep & Idle Baseline (`logs/3d-idle-cpu-sample.json`)
Implemented & unit-tested (`35 passed, 0 failed`):
1. **Power Outlier Filtering (`TelemetrySanity`):** NVML power reads outside `0..220 W` (e.g., the `590 W` transient) are rejected (`PowerWatts = null`, `RejectedPowerWatts` recorded, `FilteredPowerOutlierCount` incremented) across `NvmlReader`, `ThermalGuard`, and `TemperatureGovernor`, preventing false active-load stuck faults or skewed peak power.
2. **dGPU Sleep Handling (`getGpuTemp1 = 0`):** Treated as `GpuTempSleeping = true` / unavailable (`null`) instead of `0°C`. When sleeping (`GpuAsleep = true`), `TemperatureGovernor` skips missing-GPU, stuck-GPU, and 120 s idle-freeze fault checks while continuing CPU governance normally. Missing GPU reads while awake on AC still trigger `SensorFault` after 5 s.
3. **AC/Battery Tracking:** `PowerPlanTelemetry.OnAcPower` is passed into `TemperatureGovernor.Evaluate(...)` (`OnAcPower`, `PowerSourceLabel`) and recorded in `GovernorDecisionLogger`, `SwissBlueprintWindow` / `AppShellRuntime`, and `--governor`.
4. **Idle Baseline & HWiNFO Offset (`--sample-cpu-temp`, AC, read-only):**
   - Run 1 (`01:19:59..01:20:10`, `n=10`): `getCpuTemp` `49–50°C` (avg **`49.6°C`**), `getGpuTemp1` `37–38°C`, `NVML` `37°C` (`2.9–3.2 W`), Fans `3115–3134 / 2986–2994 RPM`.
   - Run 2 simultaneous with HWiNFO64 (`01:22:11..01:22:16`, `n=5`): `getCpuTemp` **`48–49°C`** (avg **`48.6°C`**), `getGpuTemp1` `37–38°C`, `NVML` `36–37°C`.
   - HWiNFO64 (`CPU [#0]: Intel Core i7-14650HX: DTS`): `CPU Package` **`47°C`** current / **`48°C`** avg (`46–51°C` range); `Core Max` `42°C` (`44°C` avg); `Core Temperatures` `39°C` (`41°C` avg) with `Core Distance to TjMAX` `61°C` (confirming `TjMax = 100°C`).
   - **Measured offset (`getCpuTemp - CPU Package`):** **`+0.6 to +1.6°C`** (~**`+1°C`**, slightly conservative; zero calibration offset needed).

---

## 4. Phased Build Roadmap
1. **Stage 1 (Done):** Read-only telemetry monitor (`heimdallctl`, WPF dashboard, tray, CSV logger, `--diff`).
2. **Stage 2 (Done):** Temperature Governor in log-only mode + Battery Charge Limit (`SetChargePolicy`/`SetChargeStop`).
3. **Stage 3 (Done):** Fan override + standalone watchdog (`3a`, done), Windows power plan / CPU freq caps (`3b`, done), GPU clock lock (`3c`, done), and sensor sanity/validation (`3d`, done).
4. **Stage 4 (Next):** Tune governor thresholds with real gaming data in log-only mode, then enable active governor actions & separate fan/power profiles with safety floor.
