# Requires elevated Administrator PowerShell (5.1+).
param(
    [string]$SourceDir = "",
    [switch]$MigrateSettings
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Test-IsAdministrator {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($id)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Set-HardenedDirectoryAcl([string]$Path) {
    $adminsSid = New-Object Security.Principal.SecurityIdentifier([Security.Principal.WellKnownSidType]::BuiltinAdministratorsSid, $null)
    $systemSid = New-Object Security.Principal.SecurityIdentifier([Security.Principal.WellKnownSidType]::LocalSystemSid, $null)
    $usersSid  = New-Object Security.Principal.SecurityIdentifier([Security.Principal.WellKnownSidType]::BuiltinUsersSid, $null)

    $inherit = [Security.AccessControl.InheritanceFlags]::ContainerInherit -bor [Security.AccessControl.InheritanceFlags]::ObjectInherit
    $prop = [Security.AccessControl.PropagationFlags]::None

    $acl = New-Object Security.AccessControl.DirectorySecurity
    $acl.SetOwner($adminsSid)
    $acl.SetAccessRuleProtection($true, $false)

    $ruleAdmins = New-Object Security.AccessControl.FileSystemAccessRule($adminsSid, [Security.AccessControl.FileSystemRights]::FullControl, $inherit, $prop, [Security.AccessControl.AccessControlType]::Allow)
    $ruleSystem = New-Object Security.AccessControl.FileSystemAccessRule($systemSid, [Security.AccessControl.FileSystemRights]::FullControl, $inherit, $prop, [Security.AccessControl.AccessControlType]::Allow)
    $ruleUsers  = New-Object Security.AccessControl.FileSystemAccessRule($usersSid, [Security.AccessControl.FileSystemRights]::ReadAndExecute, $inherit, $prop, [Security.AccessControl.AccessControlType]::Allow)

    $acl.AddAccessRule($ruleAdmins)
    $acl.AddAccessRule($ruleSystem)
    $acl.AddAccessRule($ruleUsers)

    Set-Acl -LiteralPath $Path -AclObject $acl
}

if (-not (Test-IsAdministrator)) {
    Write-Error "install-heimdall.ps1 must be run from an elevated Administrator PowerShell."
    exit 1
}

$running = @(Get-Process -Name "Heimdall.App", "heimdall-failsafe" -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    $names = ($running | ForEach-Object { "$($_.ProcessName)(PID=$($_.Id))" }) -join ", "
    Write-Error "Refusing to install while Heimdall is running: $names. Close them first."
    exit 1
}

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($SourceDir)) {
    $devAppDir = Join-Path $repoRoot "src\Heimdall.App\bin\Release\net8.0-windows"
    $bundleAppDir = Join-Path $repoRoot "app"
    if (Test-Path -LiteralPath $devAppDir) {
        $SourceDir = $devAppDir
    }
    elseif (Test-Path -LiteralPath $bundleAppDir) {
        $SourceDir = $bundleAppDir
    }
    else {
        $SourceDir = $devAppDir
    }
}

if (-not (Test-Path -LiteralPath $SourceDir)) {
    Write-Error "Source directory not found: $SourceDir"
    exit 1
}

$requiredFiles = @(
    "Heimdall.App.exe",
    "heimdall-failsafe.exe",
    "heimdall-failsafe.dll",
    "heimdall-failsafe.runtimeconfig.json",
    "heimdall-failsafe.deps.json"
)
foreach ($req in $requiredFiles) {
    $p = Join-Path $SourceDir $req
    if (-not (Test-Path -LiteralPath $p)) {
        Write-Error "Missing required Release artifact: $p"
        exit 1
    }
}

$installDir = Join-Path $env:ProgramFiles "Heimdall"
$stateRoot = Join-Path $env:ProgramData "Heimdall"
$stateDir = Join-Path $stateRoot "State"
$logsDir = Join-Path $stateDir "logs"

Write-Host "Installing Heimdall from: $SourceDir"
Write-Host "Target install directory    : $installDir"
Write-Host "Writable state directory    : $stateDir"

if (-not (Test-Path -LiteralPath $installDir)) {
    New-Item -ItemType Directory -Path $installDir -Force | Out-Null
}
if (-not (Test-Path -LiteralPath $stateDir)) {
    New-Item -ItemType Directory -Path $stateDir -Force | Out-Null
}
if (-not (Test-Path -LiteralPath $logsDir)) {
    New-Item -ItemType Directory -Path $logsDir -Force | Out-Null
}

# Copy Release binaries only (exclude logs\, heimdall-settings.json*, and legacy board-/aorus-settings.json*)
$copyExtensions = @(".exe", ".dll", ".json", ".pdb")
Get-ChildItem -LiteralPath $SourceDir -File | ForEach-Object {
    if ($_.Name -like "heimdall-settings.json*" -or $_.Name -like "board-settings.json*" -or $_.Name -like "aorus-settings.json*") {
        return
    }
    if ($copyExtensions -contains $_.Extension.ToLowerInvariant()) {
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $installDir $_.Name) -Force
    }
}

$runtimesSrc = Join-Path $SourceDir "runtimes"
if (Test-Path -LiteralPath $runtimesSrc) {
    $runtimesDst = Join-Path $installDir "runtimes"
    if (Test-Path -LiteralPath $runtimesDst) {
        Remove-Item -LiteralPath $runtimesDst -Recurse -Force
    }
    Copy-Item -LiteralPath $runtimesSrc -Destination $runtimesDst -Recurse -Force
}

# Copy heimdallctl CLI alongside the app if available in SourceDir or dev CLI output
$cliFiles = @("heimdallctl.exe", "heimdallctl.dll", "heimdallctl.runtimeconfig.json", "heimdallctl.deps.json")
$devCliDir = Join-Path $repoRoot "src\Heimdall.Cli\bin\Release\net8.0-windows"
foreach ($cf in $cliFiles) {
    $srcCli = Join-Path $SourceDir $cf
    if (-not (Test-Path -LiteralPath $srcCli) -and (Test-Path -LiteralPath (Join-Path $devCliDir $cf))) {
        $srcCli = Join-Path $devCliDir $cf
    }
    if (Test-Path -LiteralPath $srcCli) {
        Copy-Item -LiteralPath $srcCli -Destination (Join-Path $installDir $cf) -Force
    }
}

# Create Start Menu shortcut (pin to Start / Taskbar from here)
$shortcutPath = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\Heimdall.lnk"
try {
    $wsh = New-Object -ComObject WScript.Shell
    $sc = $wsh.CreateShortcut($shortcutPath)
    $sc.TargetPath = Join-Path $installDir "Heimdall.App.exe"
    $sc.WorkingDirectory = $installDir
    $sc.IconLocation = (Join-Path $installDir "Heimdall.App.exe") + ",0"
    $sc.Description = "Heimdall — Thermal & Power Control"
    $sc.Save()
    Write-Host "Created Start Menu shortcut: $shortcutPath"
}
catch {
    Write-Warning "Could not create Start Menu shortcut: $($_.Exception.Message)"
}

if ($MigrateSettings) {
    $srcSettings = Join-Path $SourceDir "heimdall-settings.json"
    if (-not (Test-Path -LiteralPath $srcSettings)) { $srcSettings = Join-Path $SourceDir "board-settings.json" }
    if (-not (Test-Path -LiteralPath $srcSettings)) { $srcSettings = Join-Path $SourceDir "aorus-settings.json" }
    $dstSettings = Join-Path $stateDir "heimdall-settings.json"
    if ((Test-Path -LiteralPath $srcSettings) -and (-not (Test-Path -LiteralPath $dstSettings))) {
        Copy-Item -LiteralPath $srcSettings -Destination $dstSettings -Force
        Write-Host "Migrated settings to: $dstSettings"
    }
    elseif (Test-Path -LiteralPath $dstSettings) {
        Write-Host "Settings already exist at $dstSettings (not overwritten)."
    }
    else {
        Write-Host "No workspace settings found at $srcSettings (skipped migration)."
    }
}

# Harden ACLs: Owner=Administrators, inheritance disabled, Admins/SYSTEM=Full, Users=ReadAndExecute
Set-HardenedDirectoryAcl -Path $installDir
Set-HardenedDirectoryAcl -Path $stateDir
Set-HardenedDirectoryAcl -Path $logsDir

Write-Host ""
Write-Host "=== INSTALL VERIFICATION SUMMARY ==="
Write-Host "Files in ${installDir}:"
Get-ChildItem -LiteralPath $installDir -File | Sort-Object Name | ForEach-Object {
    Write-Host ("  {0} ({1:N0} bytes)" -f $_.Name, $_.Length)
}
Write-Host ""
foreach ($dirToCheck in @($installDir, $stateDir, $logsDir)) {
    $acl = Get-Acl -LiteralPath $dirToCheck
    Write-Host "ACL [$dirToCheck] Owner=$($acl.Owner) Protected=$($acl.AreAccessRulesProtected)"
    foreach ($rule in $acl.Access) {
        Write-Host ("  {0} | {1} | {2}" -f $rule.IdentityReference, $rule.AccessControlType, $rule.FileSystemRights)
    }
}
Write-Host ""
Write-Host "Install complete."
