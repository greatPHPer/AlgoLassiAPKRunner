#!/usr/bin/env bash
# Launch APK Runner from a native Linux Wayland desktop session.
set -Eeuo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "$0")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"
APP_DLL="$REPO_ROOT/app/APKRunner.Desktop.dll"
PROJECT="$REPO_ROOT/src/APKRunner.Desktop/APKRunner.Desktop.csproj"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

[[ "$EUID" -ne 0 ]] || die "Do not launch the desktop UI as root. Run it from your normal Wayland user session."
[[ -f "$APP_DLL" || -f "$PROJECT" ]] ||
    die "Neither a published desktop assembly nor the desktop project was found in $REPO_ROOT."

echo "========== NATIVE LINUX PREFLIGHT =========="
bash "$SCRIPT_DIR/check-host.sh"

command -v dotnet >/dev/null 2>&1 || die ".NET is not installed or not on PATH."

echo "========== SUDO AUTHORIZATION =========="
sudo -v || die "Could not obtain sudo authorization. APK Runner needs it only to start/stop the Waydroid container."

cd "$REPO_ROOT"
if [[ -f "$APP_DLL" ]]; then
    dotnet --list-runtimes 2>/dev/null | grep -qE '^Microsoft\.NETCore\.App 10\.' ||
        die "The published APK Runner assembly requires the .NET 10 runtime."
    exec dotnet "$APP_DLL"
fi

dotnet --list-sdks 2>/dev/null | grep -qE '^10\.' ||
    die "The source checkout requires the .NET 10 SDK (or use the published desktop assembly)."
exec dotnet run --project "$PROJECT" --configuration Release
