# Read-only Windows/WSL host preflight for AlgoLassi APK Runner.
# Compatible with Windows PowerShell 5.1. This script makes no system changes.
[CmdletBinding()]
param()

$ErrorActionPreference = "Continue"
$script:Failures = 0
$script:Warnings = 0

function Write-Check {
    param(
        [ValidateSet("PASS", "WARN", "BLOCKED")]
        [string]$Status,
        [string]$Message
    )

    switch ($Status) {
        "PASS"    { Write-Host "[PASS] $Message" -ForegroundColor Green }
        "WARN"    { Write-Host "[WARN] $Message" -ForegroundColor Yellow; $script:Warnings++ }
        "BLOCKED" { Write-Host "[BLOCKED] $Message" -ForegroundColor Red; $script:Failures++ }
    }
}

Write-Host "AlgoLassi APK Runner - Windows/WSL host preflight"
Write-Host "Mode: read-only"
Write-Host ""

try {
    $os = Get-CimInstance -ClassName Win32_OperatingSystem -ErrorAction Stop
    $computer = Get-CimInstance -ClassName Win32_ComputerSystem -ErrorAction Stop

    Write-Host "========== WINDOWS HOST =========="
    Write-Host "OS: $($os.Caption)"
    Write-Host "Version: $($os.Version)"
    Write-Host "Build: $($os.BuildNumber)"
    Write-Host "Architecture: $($os.OSArchitecture)"
    Write-Host "Hypervisor present: $($computer.HypervisorPresent)"

    if ([Environment]::OSVersion.Version.Major -ge 10 -and $os.OSArchitecture -match "64") {
        Write-Check PASS "64-bit Windows 10/11 family detected."
    }
    else {
        Write-Check BLOCKED "This proof-of-concept targets 64-bit Windows 10/11."
    }

    if ($computer.HypervisorPresent) {
        Write-Check PASS "Windows reports a hypervisor is present."
    }
    else {
        Write-Check WARN "Windows does not report an active hypervisor. Check firmware virtualization and Windows Virtual Machine Platform before WSL2 setup."
    }
}
catch {
    Write-Check WARN "Could not read full Windows host information: $($_.Exception.Message)"
}

Write-Host ""
Write-Host "========== WSL COMMAND =========="
$wsl = Get-Command wsl.exe -ErrorAction SilentlyContinue
if (-not $wsl) {
    Write-Check BLOCKED "wsl.exe was not found."
}
else {
    Write-Check PASS "wsl.exe found at $($wsl.Source)"
    Write-Host ""
    Write-Host "--- wsl.exe --status ---"
    & wsl.exe --status 2>&1 | ForEach-Object { Write-Host $_ }

    Write-Host ""
    Write-Host "--- wsl.exe --list --verbose ---"
    $listOutput = & wsl.exe --list --verbose 2>&1
    $listExitCode = $LASTEXITCODE
    $listOutput | ForEach-Object { Write-Host $_ }

    # WSL's console output can contain embedded NUL characters in Windows PowerShell 5.1.
    $listText = (($listOutput | ForEach-Object { [string]$_ }) -join [Environment]::NewLine)
    $listText = $listText.Replace([string][char]0, "")
    $wsl2Rows = @(
        $listText -split "`r?`n" |
            Where-Object { $_ -match '^\s*\*?\s*\S+\s+\S+\s+2\s*

    Write-Host ""
    Write-Host "--- wsl.exe --version (optional) ---"
    & wsl.exe --version 2>&1 | ForEach-Object { Write-Host $_ }
}

Write-Host ""
Write-Host "========== SUMMARY =========="
Write-Host "Blocked checks: $script:Failures"
Write-Host "Warnings: $script:Warnings"
Write-Host "Next: run scripts/wsl2/provision-ubuntu.sh inside the target Ubuntu WSL2 distribution."
Write-Host "This preflight did not enable Windows features, install WSL, or modify any configuration."

if ($script:Failures -gt 0) {
    exit 2
}
exit 0
 }
    )

    if ($listExitCode -ne 0) {
        Write-Check WARN "Could not enumerate WSL distributions. Run 'wsl --list --verbose' manually."
    }
    elseif ($wsl2Rows.Count -gt 0) {
        $names = $wsl2Rows | ForEach-Object { (($_ -replace '^\s*\*?\s*', '') -split '\s+')[0] }
        Write-Check PASS ("WSL2 distribution(s) detected: " + ($names -join ", "))
    }
    else {
        Write-Check WARN "No WSL2 distribution was clearly identified. Install an Ubuntu distribution and confirm VERSION 2."
    }

    Write-Host ""
    Write-Host "--- wsl.exe --version (optional) ---"
    & wsl.exe --version 2>&1 | ForEach-Object { Write-Host $_ }
}

Write-Host ""
Write-Host "========== SUMMARY =========="
Write-Host "Blocked checks: $script:Failures"
Write-Host "Warnings: $script:Warnings"
Write-Host "Next: run scripts/wsl2/provision-ubuntu.sh inside the target Ubuntu WSL2 distribution."
Write-Host "This preflight did not enable Windows features, install WSL, or modify any configuration."

if ($script:Failures -gt 0) {
    exit 2
}
exit 0
