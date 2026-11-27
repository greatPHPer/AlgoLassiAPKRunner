#!/usr/bin/env bash
# Interactive entry point: acquire sudo authorization before opening the GUI.
# A packaged framework-dependent assembly is preferred; source checkouts use dotnet run.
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

PUBLISHED_APP="$REPO_ROOT/app/APKRunner.Desktop.dll"
if [[ -f "$PUBLISHED_APP" ]]; then
    command -v dotnet >/dev/null 2>&1 || {
        echo "ERROR: The packaged APK Runner assembly is present, but the .NET 10 runtime is unavailable." >&2
        exit 1
    }
    APP_COMMAND=(dotnet "$PUBLISHED_APP")
else
    command -v dotnet >/dev/null 2>&1 || {
        echo "ERROR: .NET 10 SDK/runtime is not available in this Ubuntu distribution." >&2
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
