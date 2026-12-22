# Requires elevated Administrator PowerShell (5.1+).
param(
    [switch]$PurgeState
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Test-IsAdministrator {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($id)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-IsAdministrator)) {
    Write-Error "uninstall-aoruscontrol.ps1 must be run from an elevated Administrator PowerShell."
    exit 1
}

$running = @(Get-Process -Name "AorusControl.App", "aorus-watchdog" -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    $names = ($running | ForEach-Object { "$($_.ProcessName)(PID=$($_.Id))" }) -join ", "
    Write-Error "Refusing to uninstall while AorusControl is running: $names. Close them first."
    exit 1
}

$taskName = "\AorusControl\AorusControlElevatedAutostart"
$deleteOut = & schtasks.exe /Delete /TN $taskName /F 2>&1
if ($LASTEXITCODE -eq 0) {
    Write-Host "Removed scheduled task: $taskName"
}
else {
    $msg = ($deleteOut | Out-String).Trim()
    if ($msg -match "cannot find|does not exist") {
        Write-Host "Scheduled task already absent: $taskName"
    }
    else {
        Write-Warning "schtasks /Delete returned exit ${LASTEXITCODE}: $msg"
    }
}

$installDir = Join-Path $env:ProgramFiles "AorusControl"
if (Test-Path -LiteralPath $installDir) {
    Remove-Item -LiteralPath $installDir -Recurse -Force
    Write-Host "Removed install directory: $installDir"
}
else {
    Write-Host "Install directory already absent: $installDir"
}

$stateDir = Join-Path $env:ProgramData "AorusControl\State"
if ($PurgeState) {
    if (Test-Path -LiteralPath $stateDir) {
        Remove-Item -LiteralPath $stateDir -Recurse -Force
        Write-Host "Purged state directory: $stateDir"
    }
    else {
        Write-Host "State directory already absent: $stateDir"
    }
}
else {
    Write-Host "Preserved state directory (pass -PurgeState to remove): $stateDir"
}

Write-Host "Uninstall complete."
