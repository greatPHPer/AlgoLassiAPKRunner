#!/usr/bin/env bash
# Ensure Android is running in app-only desktop mode for the APK Runner GUI.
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

CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

grep -qiE 'microsoft|wsl' /proc/sys/kernel/osrelease || die "This experimental launcher currently requires the configured WSL2 host."
sudo -n true 2>/dev/null || die "No authenticated sudo session. Launch through scripts/wsl2/run-apk-runner.sh from an Ubuntu terminal."

STATE="$(sudo -n lxc-info -n "$CONTAINER_NAME" -sH 2>/dev/null || true)"
RESTART_REQUIRED=0

if [[ "$STATE" == "STOPPED" || -z "$STATE" ]]; then
    echo "========== FIRST ANDROID START =========="
    echo "Starting Android quietly; the full Waydroid launcher window will not be opened."
    APK_RUNNER_DESKTOP_MODE=bootstrap-app-only bash "$SCRIPT_DIR/start-runtime.sh"
    RESTART_REQUIRED=1
elif [[ "$STATE" != "RUNNING" ]]; then
    die "Android container is in an unexpected state: ${STATE:-unknown}"
else
    BOOT="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop sys.boot_completed 2>/dev/null || true)"
    [[ "$BOOT" == "1" ]] || die "Android container is running but not boot-complete."
fi

MULTI_WINDOWS="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
if [[ "$MULTI_WINDOWS" != "true" ]]; then
    echo "========== ENABLE APP-ONLY WINDOWS =========="
    bash "$SCRIPT_DIR/configure-window-mode.sh" app-only
    RESTART_REQUIRED=1
fi

ACTIVE_APPS="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop waydroid.active_apps 2>/dev/null || true)"
if [[ "$ACTIVE_APPS" == "Waydroid" ]]; then
    echo "Clearing the stale full-desktop Waydroid launcher request..."
    sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/setprop waydroid.active_apps ""
    CLEARED_ACTIVE_APPS="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop waydroid.active_apps 2>/dev/null || true)"
    [[ -z "$CLEARED_ACTIVE_APPS" ]] || die "Could not clear the stale Waydroid desktop request (value: $CLEARED_ACTIVE_APPS)."
    RESTART_REQUIRED=1
fi

if (( RESTART_REQUIRED )); then
    echo "========== RESTART INTO APP-ONLY MODE =========="
    bash "$SCRIPT_DIR/stop-runtime.sh"
    APK_RUNNER_DESKTOP_MODE=app-only bash "$SCRIPT_DIR/start-runtime.sh"
fi

BOOT="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop sys.boot_completed 2>/dev/null || true)"
MULTI_WINDOWS="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
[[ "$BOOT" == "1" && "$MULTI_WINDOWS" == "true" ]] || die "Android did not reach app-only ready state."

echo "APK Runner session ready. Android is running in app-only multi-window mode."
