# Start the Ubuntu/WSLg APK Runner desktop application from Windows PowerShell.
[CmdletBinding()]
param(
    [string]$Distribution = "Ubuntu-D",
    [string]$WslRepositoryPath = "/mnt/d/AlgoLassiAPKRunner/AlgoLassiAPKRunner"
)

$ErrorActionPreference = "Stop"

$wsl = Get-Command wsl.exe -ErrorAction SilentlyContinue
if (-not $wsl) {
    throw "wsl.exe was not found. Install/configure WSL2 before launching APK Runner."
}

if ($WslRepositoryPath.Contains([char]10) -or $WslRepositoryPath.Contains([char]13)) {
    throw "The WSL repository path cannot contain line breaks."
}

$escapedPath = $WslRepositoryPath.Replace("'", "'\''")
$command = "cd '$escapedPath' && bash scripts/wsl2/run-apk-runner.sh"

Write-Host "Launching AlgoLassi APK Runner in WSL distribution '$Distribution'..."
Write-Host "The Ubuntu terminal will request sudo authorization when required."

& $wsl.Source -d $Distribution -- bash -lc $command
exit $LASTEXITCODE
