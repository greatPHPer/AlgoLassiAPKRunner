#!/usr/bin/env bash
# Set the persistent Waydroid multi-window property for app-only desktop mode.
# This does not restart Android or open/close any windows.
set -Eeuo pipefail

CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
MODE="${1:-}"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

case "$MODE" in
    app-only) VALUE=true ;;
    full-ui)  VALUE=false ;;
    *)
        echo "Usage: bash scripts/wsl2/configure-window-mode.sh <app-only|full-ui>" >&2
        exit 64
        ;;
esac

command -v lxc-info >/dev/null 2>&1 || die "LXC tools are missing."
STATE="$(sudo lxc-info -n "$CONTAINER_NAME" -sH 2>/dev/null || true)"
[[ "$STATE" == "RUNNING" ]] || die "Android container must be RUNNING (state: ${STATE:-unknown})."

BOOT="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop sys.boot_completed 2>/dev/null || true)"
[[ "$BOOT" == "1" ]] || die "Android is not boot-complete (sys.boot_completed=${BOOT:-unavailable})."

CURRENT="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
if [[ "$CURRENT" == "$VALUE" ]]; then
    echo "Waydroid window mode is already '$MODE'."
    echo "No property change was needed. If this value was set after the current container booted, restart Android once to apply it."
    exit 0
fi

echo "Changing persist.waydroid.multi_windows from '${CURRENT:-unset}' to '$VALUE'..."
sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/setprop persist.waydroid.multi_windows "$VALUE"
ACTUAL="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
[[ "$ACTUAL" == "$VALUE" ]] || die "Android did not confirm the requested property (read back: ${ACTUAL:-empty})."

echo "Persistent Waydroid property is now: $ACTUAL"
echo "The compositor reads this mode during startup. Restart Android to apply it:"
echo "  bash scripts/wsl2/stop-runtime.sh"
if [[ "$MODE" == "app-only" ]]; then
    echo "  APK_RUNNER_DESKTOP_MODE=app-only bash scripts/wsl2/start-runtime.sh"
else
    echo "  bash scripts/wsl2/start-runtime.sh"
fi
echo "This script deliberately did not stop or restart the running Android container."
