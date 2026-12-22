# Read-only Windows laptop discovery probe for porting AorusControl.
# ZERO hardware writes, ZERO WMI Set* invocations, ZERO registry modifications.
# PowerShell 5.1+ compatible. Works non-admin (marks elevated sections) and Admin.
param(
    [string]$OutputDir = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Continue"

function Test-IsAdministrator {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($id)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Safe-Cmd([scriptblock]$Block) {
    try {
        return (& $Block | Out-String).Trim()
    }
    catch {
        return "ERROR: $($_.Exception.Message)"
    }
}

$timestamp = Get-Date -Format "yyyyMMdd-HHmmss"
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $OutputDir = Join-Path $repoRoot "logs\probe-$timestamp"
}
if (-not (Test-Path -LiteralPath $OutputDir)) {
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
}

$isAdmin = Test-IsAdministrator
$warnings = New-Object System.Collections.Generic.List[string]

# 1. System / BIOS / OS
$cs = Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction SilentlyContinue
$bios = Get-CimInstance -ClassName Win32_BIOS -ErrorAction SilentlyContinue
$os = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction SilentlyContinue
$csp = Get-CimInstance -ClassName Win32_ComputerSystemProduct -ErrorAction SilentlyContinue

$systemInfo = [ordered]@{
    Manufacturer = if ($cs) { $cs.Manufacturer } else { "Unknown" }
    Model        = if ($cs) { $cs.Model } else { "Unknown" }
    Sku          = if ($cs) { $cs.SystemSKUNumber } else { "Unknown" }
    ProductName  = if ($csp) { $csp.Name } else { "Unknown" }
    BiosVersion  = if ($bios) { $bios.SMBIOSBIOSVersion } else { "Unknown" }
    BiosDate     = if ($bios -and $bios.ReleaseDate) { $bios.ReleaseDate.ToString("yyyy-MM-dd") } else { "Unknown" }
    OsCaption    = if ($os) { $os.Caption } else { "Unknown" }
    OsVersion    = if ($os) { $os.Version } else { "Unknown" }
    OsBuild      = if ($os) { $os.BuildNumber } else { "Unknown" }
    IsAdmin      = $isAdmin
    Timestamp    = (Get-Date).ToString("o")
}

# 2. CPU & Windows Power Plans
$cpuObj = Get-CimInstance -ClassName Win32_Processor -ErrorAction SilentlyContinue | Select-Object -First 1
$activePlan = Safe-Cmd { & powercfg.exe /getactivescheme }
$allPlansRaw = Safe-Cmd { & powercfg.exe /list }
$planLines = @($allPlansRaw -split "`r?`n" | Where-Object { $_ -match "Power Scheme GUID:" })

$subProc = "54533251-82be-4824-96c1-47b60b740d00"
$procFreqMax  = "75b0ae3f-bce0-45a7-8c89-c9611c25e100"
$procFreqMax1 = "75b0ae3f-bce0-45a7-8c89-c9611c25e101"
$qFreq0 = Safe-Cmd { & powercfg.exe /qh SCHEME_CURRENT $subProc $procFreqMax }
$qFreq1 = Safe-Cmd { & powercfg.exe /qh SCHEME_CURRENT $subProc $procFreqMax1 }

$cpuInfo = [ordered]@{
    Name                  = if ($cpuObj) { $cpuObj.Name.Trim() } else { "Unknown" }
    PhysicalCores         = if ($cpuObj) { [int]$cpuObj.NumberOfCores } else { 0 }
    LogicalProcessors     = if ($cpuObj) { [int]$cpuObj.NumberOfLogicalProcessors } else { 0 }
    MaxClockMHz           = if ($cpuObj) { [int]$cpuObj.MaxClockSpeed } else { 0 }
    ActivePlan            = $activePlan
    PowerSchemes          = $planLines
    ProcFreqMaxReadable   = ($qFreq0 -match "PROCFREQMAX|Current AC Power Setting Index")
    ProcFreqMax1Readable  = ($qFreq1 -match "PROCFREQMAX1|Current AC Power Setting Index")
    ProcFreqMaxSnippet    = (($qFreq0 -split "`r?`n" | Where-Object { $_ -match "Power Setting GUID|Current AC|Current DC|Minimum|Maximum" }) -join " | ")
    ProcFreqMax1Snippet   = (($qFreq1 -split "`r?`n" | Where-Object { $_ -match "Power Setting GUID|Current AC|Current DC|Minimum|Maximum" }) -join " | ")
}

# 3. GPUs & nvidia-smi
$adapters = @(Get-CimInstance -ClassName Win32_VideoController -ErrorAction SilentlyContinue | ForEach-Object {
    [ordered]@{
        Name          = $_.Name
        DriverVersion = $_.DriverVersion
        Status        = $_.Status
    }
})

$nvidiaSmiCmd = Get-Command "nvidia-smi.exe" -ErrorAction SilentlyContinue
$nvidiaInfo = [ordered]@{
    Available = ($null -ne $nvidiaSmiCmd)
}
if ($nvidiaSmiCmd) {
    $nvidiaInfo.CsvSummary = Safe-Cmd {
        & nvidia-smi.exe --query-gpu=name,driver_version,temperature.gpu,power.draw,power.limit,power.min_limit,power.max_limit,clocks.sm,clocks.max.sm,pstate --format=csv,noheader
    }
    $appClkLine = Safe-Cmd {
        & nvidia-smi.exe -q -d PERFORMANCE | Select-String "Applications Clocks Setting"
    }
    $nvidiaInfo.ApplicationsClocksSetting = $appClkLine
    $supRaw = Safe-Cmd { & nvidia-smi.exe -q -d SUPPORTED_CLOCKS }
    $gfxMatches = [regex]::Matches($supRaw, "Graphics\s*:\s*(\d+)\s*MHz")
    if ($gfxMatches.Count -gt 0) {
        $vals = @($gfxMatches | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
        $nvidiaInfo.SupportedGfxMinMHz = $vals[0]
        $nvidiaInfo.SupportedGfxMaxMHz = $vals[$vals.Count - 1]
        $nvidiaInfo.SupportedGfxStepCount = $vals.Count
    }
    else {
        $nvidiaInfo.SupportedGfxMinMHz = $null
        $nvidiaInfo.SupportedGfxMaxMHz = $null
        $nvidiaInfo.SupportedGfxStepCount = 0
    }
}
else {
    $warnings.Add("nvidia-smi.exe not found on PATH; NVIDIA GPU controls unavailable.")
}

# 4. Battery
$batts = @(Get-CimInstance -ClassName Win32_Battery -ErrorAction SilentlyContinue | ForEach-Object {
    [ordered]@{
        Name               = $_.Name
        EstimatedChargePct = $_.EstimatedChargeRemaining
        BatteryStatus      = $_.BatteryStatus
        DesignVoltage      = $_.DesignVoltage
    }
})
$battFull = $null
$battDesign = $null
$battStatus = $null
if ($isAdmin) {
    try {
        $bf = Get-CimInstance -Namespace root\wmi -ClassName BatteryFullChargedCapacity -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($bf) { $battFull = $bf.FullChargedCapacity }
        $bd = Get-CimInstance -Namespace root\wmi -ClassName BatteryStaticData -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($bd) { $battDesign = $bd.DesignedCapacity }
        $bs = Get-CimInstance -Namespace root\wmi -ClassName BatteryStatus -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($bs) { $battStatus = [ordered]@{ PowerOnline = $bs.PowerOnline; Charging = $bs.Charging; Discharging = $bs.Discharging; ChargeRate = $bs.ChargeRate; DischargeRate = $bs.DischargeRate; RemainingCapacity = $bs.RemainingCapacity } }
    }
    catch {
        $warnings.Add("Battery WMI query failed: $($_.Exception.Message)")
    }
}

$batteryInfo = [ordered]@{
    Count          = $batts.Count
    Adapters       = $batts
    FullChargeMWh  = $battFull
    DesignMWh      = $battDesign
    WmiStatus      = $battStatus
}

# 5. Vendor WMI ACPI Discovery (METADATA ONLY — NEVER CALLS ANY WRITE METHOD)
$wmiPattern = "WMIACPI|GB_|GIGABYTE|AORUS|ASUS|ATK|LENOVO|LEGION|MSI|MICROSTAR|ACER|PREDATOR|NITRO|HPQ|OMEN|AWCC|ALIENWARE|DELL|CLEVO|TONGFANG|XMG|RAZER|THERMAL|FAN|CHARGE|BATTERY"
$discoveredClasses = New-Object System.Collections.Generic.List[object]
$wmiEnumStatus = "OK"

if ($isAdmin) {
    try {
        $allClasses = @(Get-CimClass -Namespace root\wmi -ErrorAction Stop | Where-Object { $_.CimClassName -match $wmiPattern } | Sort-Object CimClassName)
        foreach ($cls in $allClasses) {
            $readMethods = New-Object System.Collections.Generic.List[string]
            $writeMethods = New-Object System.Collections.Generic.List[string]
            $otherMethods = New-Object System.Collections.Generic.List[string]
            foreach ($m in $cls.CimClassMethods) {
                $params = @($m.Parameters | ForEach-Object { "$($_.Name):$($_.CimType)" }) -join ", "
                $sig = "$($m.Name)($params)"
                if ($m.Name -match "^(Get|get|Query|Read|Check|Is)") {
                    $readMethods.Add($sig)
                }
                elseif ($m.Name -match "^(Set|set|Write|Put|Apply|Enable|Disable|Reset|Update|Control)") {
                    $writeMethods.Add($sig)
                }
                else {
                    $otherMethods.Add($sig)
                }
            }
            $props = @($cls.CimClassProperties | ForEach-Object { "$($_.Name):$($_.CimType)" })
            $discoveredClasses.Add([ordered]@{
                ClassName    = $cls.CimClassName
                PropertyCount = $props.Count
                Properties   = $props
                ReadMethods  = @($readMethods)
                WriteMethods = @($writeMethods)
                OtherMethods = @($otherMethods)
            })
        }
    }
    catch {
        $wmiEnumStatus = "ERROR: $($_.Exception.Message)"
        $warnings.Add("root\wmi enumeration failed: $($_.Exception.Message)")
    }
}
else {
    $wmiEnumStatus = "SKIPPED (run as Administrator to enumerate root\wmi classes and methods)"
    $warnings.Add("Non-admin launch: root\wmi vendor class discovery was skipped.")
}

# 6. Companion OEM apps & HWiNFO64 Shared Memory
$companionNames = @(
    "GCC", "GbtCloud", "ControlCenter", "AutoPowerPlan", "MSIAfterburner",
    "RTSS", "HWiNFO64", "ArmouryCrate", "ArmouryCrate.Service", "GHelper",
    "LenovoVantage", "LenovoLegionToolkit", "DragonCenter", "MSICenter",
    "OmenCommandCenter", "AWCC", "PredatorSense", "NitroSense", "RazerSynapse"
)
$runningCompanions = @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $companionNames -contains $_.ProcessName } | Select-Object -ExpandProperty ProcessName -Unique | Sort-Object)

$hwinfoShmPresent = $false
try {
    $mmf = [System.IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting("Global\HWiNFO_SENS_SM2")
    $mmf.Dispose()
    $hwinfoShmPresent = $true
}
catch {
    $hwinfoShmPresent = $false
}

# 7. Compatibility summary matrix
$hasGbWmi = @($discoveredClasses | Where-Object { $_.ClassName -match "^GB_WMIACPI_" }).Count -gt 0
$hasOtherVendorWmi = @($discoveredClasses | Where-Object { $_.ClassName -match "ASUS|ATK|LENOVO|MSI|ACER|HPQ|OMEN|AWCC|CLEVO|TONGFANG|RAZER" }).Count -gt 0
$ecStatus = if (-not $isAdmin) { "Unknown (re-run elevated)" }
            elseif ($hasGbWmi) { "Needs BIOS verification (GB_WMIACPI_* present)" }
            elseif ($hasOtherVendorWmi) { "Needs Adaptation (non-Gigabyte vendor WMI found)" }
            else { "Unsupported / No vendor WMI matched" }

$compat = @(
    [ordered]@{ Subsystem = "Windows Power Plan & CPU Caps"; Status = $(if ($cpuInfo.ProcFreqMaxReadable -and $cpuInfo.ProcFreqMax1Readable) { "Works As-Is (verify P/E mapping)" } else { "Needs Adaptation" }) },
    [ordered]@{ Subsystem = "NVIDIA GPU Clocks & NVML";      Status = $(if ($nvidiaInfo.Available) { "Works As-Is" } else { "Unsupported / Disable (no nvidia-smi)" }) },
    [ordered]@{ Subsystem = "HWiNFO64 Shared Memory";        Status = $(if ($hwinfoShmPresent) { "Works As-Is (SHM active)" } else { "Optional (enable SHM in HWiNFO64)" }) },
    [ordered]@{ Subsystem = "EC Fans / Flags / Charge Stop"; Status = $ecStatus },
    [ordered]@{ Subsystem = "Profiles & Thermal Thresholds"; Status = "Needs Calibration (run P5 sweep + P6 soak)" }
)

$reportObj = New-Object System.Collections.Specialized.OrderedDictionary
$reportObj.Add("System", $systemInfo)
$reportObj.Add("Cpu", $cpuInfo)
$reportObj.Add("Gpus", $adapters)
$reportObj.Add("Nvidia", $nvidiaInfo)
$reportObj.Add("Battery", $batteryInfo)
$reportObj.Add("WmiStatus", $wmiEnumStatus)
$reportObj.Add("WmiClasses", $discoveredClasses.ToArray())
$reportObj.Add("Companions", $runningCompanions)
$reportObj.Add("HwinfoShm", $hwinfoShmPresent)
$reportObj.Add("Compatibility", $compat)
$reportObj.Add("Warnings", $warnings.ToArray())

$jsonPath = Join-Path $OutputDir "laptop-probe-report.json"
$mdPath   = Join-Path $OutputDir "laptop-probe-report.md"

$reportObj | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $jsonPath -Encoding UTF8

# Build concise Markdown summary
$md = New-Object System.Collections.Generic.List[string]
$md.Add("# Laptop Discovery Probe Report (Read-Only)")
$md.Add("")
$md.Add("> Generated: $($systemInfo.Timestamp) | Admin: ``$isAdmin`` | Zero hardware writes performed.")
$md.Add("")
$md.Add("## 1. System Summary")
$md.Add("- **Manufacturer / Model:** ``$($systemInfo.Manufacturer)`` / ``$($systemInfo.Model)`` (SKU ``$($systemInfo.Sku)``)")
$md.Add("- **BIOS:** ``$($systemInfo.BiosVersion)`` (``$($systemInfo.BiosDate)``)")
$md.Add("- **OS:** ``$($systemInfo.OsCaption)`` (Build ``$($systemInfo.OsBuild)``)")
$md.Add("- **CPU:** ``$($cpuInfo.Name)`` ($($cpuInfo.PhysicalCores) cores / $($cpuInfo.LogicalProcessors) threads)")
$md.Add("- **Active Power Plan:** ``$($cpuInfo.ActivePlan)``")
$md.Add("- **PROCFREQMAX / PROCFREQMAX1 readable:** ``$($cpuInfo.ProcFreqMaxReadable)`` / ``$($cpuInfo.ProcFreqMax1Readable)``")
$md.Add("- **HWiNFO64 Shared Memory:** ``$hwinfoShmPresent``")
function Format-CodeList([object[]]$Items, [string]$EmptyText = "None") {
    if ($null -eq $Items -or $Items.Count -eq 0) { return $EmptyText }
    return ($Items | ForEach-Object { '`' + $_ + '`' }) -join ', '
}

$compText = Format-CodeList -Items $runningCompanions -EmptyText "None detected"
$md.Add("- **Running OEM/Companion Apps:** $compText")
$md.Add("")
$md.Add("## 2. Out-of-the-Box Compatibility Matrix")
$md.Add("| Subsystem | Status |")
$md.Add("|---|---|")
foreach ($c in $compat) {
    $md.Add("| $($c.Subsystem) | $($c.Status) |")
}
$md.Add("")
$md.Add("## 3. GPU & NVIDIA Summary")
foreach ($g in $adapters) {
    $md.Add("- Adapter: ``$($g.Name)`` (Driver ``$($g.DriverVersion)``, Status ``$($g.Status)``)")
}
if ($nvidiaInfo.Available) {
    $md.Add("- **nvidia-smi CSV:** ``$($nvidiaInfo.CsvSummary)``")
    $md.Add("- **Supported SM Clocks:** ``$($nvidiaInfo.SupportedGfxMinMHz)..$($nvidiaInfo.SupportedGfxMaxMHz) MHz`` ($($nvidiaInfo.SupportedGfxStepCount) steps)")
    $md.Add("- **Applications Clocks:** ``$($nvidiaInfo.ApplicationsClocksSetting)``")
}
else {
    $md.Add("- ``nvidia-smi.exe`` not detected.")
}
$md.Add("")
$md.Add("## 4. Battery Summary")
$md.Add("- **Battery count:** $($batteryInfo.Count) | **Full/Design mWh:** ``$battFull`` / ``$battDesign``")
foreach ($b in $batts) {
    $md.Add("- ``$($b.Name)`` — $($b.EstimatedChargePct)% (Status ``$($b.BatteryStatus)``)")
}
$md.Add("")
$md.Add("## 5. Discovered Vendor WMI Classes (``root\wmi``)")
$md.Add("- **Status:** $wmiEnumStatus")
$md.Add("- **Matched classes:** $($discoveredClasses.Count)")
if ($discoveredClasses.Count -gt 0) {
    $md.Add("")
    foreach ($cls in $discoveredClasses) {
        $propsText = Format-CodeList -Items @($cls.Properties | Select-Object -First 15) -EmptyText "None"
        $readsText = Format-CodeList -Items @($cls.ReadMethods) -EmptyText "None"
        $writesText = Format-CodeList -Items @($cls.WriteMethods) -EmptyText "None"
        $md.Add("### ``$($cls.ClassName)``")
        $md.Add("- **Properties ($($cls.PropertyCount)):** $propsText")
        $md.Add("- **Read Methods ($($cls.ReadMethods.Count)):** $readsText")
        $md.Add("- **Write Methods ($($cls.WriteMethods.Count) - NOT CALLED):** $writesText")
        if ($cls.OtherMethods.Count -gt 0) {
            $othersText = Format-CodeList -Items @($cls.OtherMethods) -EmptyText "None"
            $md.Add("- **Other Methods ($($cls.OtherMethods.Count) - NOT CALLED):** $othersText")
        }
        $md.Add("")
    }
}
if ($warnings.Count -gt 0) {
    $md.Add("## 6. Warnings")
    foreach ($w in $warnings) { $md.Add("- $w") }
}

$md | Set-Content -LiteralPath $mdPath -Encoding UTF8

Write-Host "PROBE_ADMIN=$isAdmin"
Write-Host "PROBE_WMI_CLASSES=$($discoveredClasses.Count)"
Write-Host "PROBE_NVIDIA=$($nvidiaInfo.Available)"
Write-Host "PROBE_HWINFO_SHM=$hwinfoShmPresent"
Write-Host "PROBE_MD=$mdPath"
Write-Host "PROBE_JSON=$jsonPath"
