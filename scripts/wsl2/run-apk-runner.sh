#!/usr/bin/env bash
# Interactive entry point: acquire sudo authorization before opening the GUI.
# A packaged self-contained apphost is preferred; source checkouts fall back to dotnet run.
set -Eeuo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "$0")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"
RUNTIME_ENV_FILE="${APK_RUNNER_ENV_FILE:-$REPO_ROOT/.env}"

if [[ -f "$RUNTIME_ENV_FILE" ]]; then
    set -a
    # shellcheck disable=SC1090
    source "$RUNTIME_ENV_FILE"
    set +a
fi

PUBLISHED_APP="$REPO_ROOT/app/APKRunner.Desktop"
if [[ -x "$PUBLISHED_APP" ]]; then
    APP_COMMAND=("$PUBLISHED_APP")
else
    command -v dotnet >/dev/null 2>&1 || {
        echo "ERROR: Packaged APK Runner apphost is missing and the .NET 10 SDK/runtime is unavailable." >&2
        echo "Run this script from a source checkout with .NET 10 installed, or use the official Preview package." >&2
        exit 1
    }
    APP_COMMAND=(dotnet run --project "$REPO_ROOT/src/APKRunner.Desktop/APKRunner.Desktop.csproj" -c Release)
fi

sudo -v || {
    echo "ERROR: APK Runner needs sudo authorization for LXC operations." >&2
    exit 1
}

export APK_RUNNER_REPO_ROOT="$REPO_ROOT"
exec "${APP_COMMAND[@]}"
