# Start the Ubuntu/WSLg APK Runner desktop application from Windows PowerShell.
# When extracted as a package, the repository path is derived from this script's location.
[CmdletBinding()]
param(
    [string]$Distribution = "Ubuntu-D",
    [string]$WslRepositoryPath = ""
)

$ErrorActionPreference = "Stop"

$wsl = Get-Command wsl.exe -ErrorAction SilentlyContinue
if (-not $wsl) {
    throw "wsl.exe was not found. Install/configure WSL2 before launching APK Runner."
}

if ([string]::IsNullOrWhiteSpace($WslRepositoryPath)) {
    $packageRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
    $WslRepositoryPath = (& $wsl.Source -d $Distribution -- wslpath -a $packageRoot).Trim()
    if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($WslRepositoryPath)) {
        throw "Could not translate the package directory into a WSL path. Check the selected distribution and WSL drive mounting."
    }
}

if ($WslRepositoryPath.Contains([char]10) -or $WslRepositoryPath.Contains([char]13)) {
    throw "The WSL repository path cannot contain line breaks."
}

$escapedPath = $WslRepositoryPath.Replace("'", "'\''")
$command = "cd '$escapedPath' && bash scripts/wsl2/run-apk-runner.sh"

Write-Host "Launching AlgoLassi APK Runner in WSL distribution '$Distribution'..."
Write-Host "Package directory: $WslRepositoryPath"
Write-Host "The Ubuntu terminal will request sudo authorization when required."

& $wsl.Source -d $Distribution -- bash -lc $command
exit $LASTEXITCODE
