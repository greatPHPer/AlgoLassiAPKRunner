#!/usr/bin/env bash
# Prepare WSL host, assemble filesystems, start Android, and open WSLg desktop.
set -Eeuo pipefail
SCRIPT_DIR="$(cd -- "$(dirname -- "$0")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"
PROJECT="$REPO_ROOT/src/APKRunner.Runtime/APKRunner.Runtime.csproj"
CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
LXC_CONFIG="${APK_RUNNER_LXC_CONFIG:-/var/lib/lxc/$CONTAINER_NAME/config}"
WSLG_RUNTIME_DIR="${APK_RUNNER_WSLG_RUNTIME_DIR:-/mnt/wslg/runtime-dir}"
WINDOW_TIMEOUT="${APK_RUNNER_WINDOW_TIMEOUT_SECONDS:-45}"
DESKTOP_MODE="${APK_RUNNER_DESKTOP_MODE:-full-ui}"

die(){ printf 'ERROR: %s\n' "$*" >&2; exit 1; }
case "$DESKTOP_MODE" in
    full-ui|app-only) ;;
    *) die "APK_RUNNER_DESKTOP_MODE must be 'full-ui' or 'app-only'." ;;
esac
grep -qiE 'microsoft|wsl' /proc/sys/kernel/osrelease || die "WSL2 is required."
[[ -f "$PROJECT" ]] || die "Runtime project not found: $PROJECT"
command -v dotnet >/dev/null 2>&1 || die ".NET command not found."
command -v lxc-info >/dev/null 2>&1 || die "LXC tools not found."
[[ "$WINDOW_TIMEOUT" =~ ^[0-9]+$ ]] && (( WINDOW_TIMEOUT >= 5 && WINDOW_TIMEOUT <= 180 )) ||
    die "Window timeout must be 5-180 seconds."
[[ -S "$WSLG_RUNTIME_DIR/wayland-0" ]] ||
    die "WSLg socket missing: $WSLG_RUNTIME_DIR/wayland-0"
sudo test -r "$LXC_CONFIG" || die "LXC config is missing: $LXC_CONFIG"
sudo grep -Fq "lxc.mount.entry = $WSLG_RUNTIME_DIR run/user/1000 none bind" "$LXC_CONFIG" ||
    die "LXC config must bind $WSLG_RUNTIME_DIR to run/user/1000."

echo "========== PREPARE WSL HOST =========="
dotnet run --project "$PROJECT" -c Release -- prepare-host

echo "========== ASSEMBLE ANDROID FILESYSTEM =========="
bash "$SCRIPT_DIR/assemble-runtime.sh"

echo "========== START ANDROID =========="
dotnet run --project "$PROJECT" -c Release -- start

if [[ "$DESKTOP_MODE" == "full-ui" ]]; then
    echo "========== REQUEST FULL WAYDROID DESKTOP =========="
    sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/setprop waydroid.active_apps Waydroid

    echo "Waiting up to $WINDOW_TIMEOUT seconds for a WSLg window..."
    for (( second=1; second<=WINDOW_TIMEOUT; second++ )); do
        active="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop waydroid.active_apps 2>/dev/null || true)"
        windows="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop waydroid.open_windows 2>/dev/null || true)"
        if [[ "$active" == Waydroid && "$windows" =~ ^[1-9][0-9]*$ ]]; then
            echo "Android full UI ready: waydroid.active_apps=$active waydroid.open_windows=$windows"
            exit 0
        fi
        sleep 1
    done

    echo "Android booted, but no Waydroid desktop window registered." >&2
    echo "Container left running for diagnosis. Check Runtime status and logs." >&2
    exit 2
fi

echo "========== APP-ONLY DESKTOP MODE =========="
MULTI_WINDOWS="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
[[ "$MULTI_WINDOWS" == "true" ]] ||
    die "App-only mode requires persist.waydroid.multi_windows=true. Run scripts/wsl2/configure-window-mode.sh app-only while Android is running, stop Android, then restart in app-only mode."
echo "Android runtime ready without opening the Waydroid launcher."
echo "Launch an installed package with: bash scripts/wsl2/launch-apk.sh <package.name>"
