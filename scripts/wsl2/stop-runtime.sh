#!/usr/bin/env bash
# Stop Android while retaining all runtime filesystem mounts and user data.
set -Eeuo pipefail
SCRIPT_DIR="$(cd -- "$(dirname -- "$0")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"
PROJECT="$REPO_ROOT/src/APKRunner.Runtime/APKRunner.Runtime.csproj"
[[ -f "$PROJECT" ]] || { echo "Runtime project missing: $PROJECT" >&2; exit 1; }
command -v dotnet >/dev/null 2>&1 || { echo "dotnet not found." >&2; exit 1; }
dotnet run --project "$PROJECT" -c Release -- stop
echo "Android stopped. Filesystem mounts and persistent /data remain mounted."
echo "Run scripts/wsl2/unmount-runtime.sh separately to release mounts."
