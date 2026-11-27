#!/usr/bin/env bash
# Launch an already-installed Android package in its own Waydroid/WSLg window.
set -Eeuo pipefail

CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
WINDOW_TIMEOUT="${APK_RUNNER_APP_WINDOW_TIMEOUT_SECONDS:-30}"
PACKAGE="${1:-}"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
attach() { sudo lxc-attach -n "$CONTAINER_NAME" -- "$@"; }

[[ "$PACKAGE" =~ ^[A-Za-z0-9_]+(\.[A-Za-z0-9_]+)+$ ]] ||
    die "Usage: bash scripts/wsl2/launch-apk.sh <installed.package.name>"
[[ "$WINDOW_TIMEOUT" =~ ^[0-9]+$ ]] && (( WINDOW_TIMEOUT >= 5 && WINDOW_TIMEOUT <= 180 )) ||
    die "APK_RUNNER_APP_WINDOW_TIMEOUT_SECONDS must be between 5 and 180."
command -v lxc-info >/dev/null 2>&1 || die "LXC tools are missing."

STATE="$(sudo lxc-info -n "$CONTAINER_NAME" -sH 2>/dev/null || true)"
[[ "$STATE" == "RUNNING" ]] || die "Android container is not running. Start it with APK_RUNNER_DESKTOP_MODE=app-only."

BOOT="$(attach /system/bin/getprop sys.boot_completed 2>/dev/null || true)"
[[ "$BOOT" == "1" ]] || die "Android is not boot-complete (sys.boot_completed=${BOOT:-unavailable})."

MULTI_WINDOWS="$(attach /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
[[ "$MULTI_WINDOWS" == "true" ]] ||
    die "Waydroid multi-window mode is disabled. Run configure-window-mode.sh app-only, then restart Android."

INSTALLED="$(attach /system/bin/pm path "$PACKAGE" 2>/dev/null || true)"
[[ "$INSTALLED" == package:* ]] || die "Package '$PACKAGE' is not installed for Android user 0."

RESOLUTION="$(attach /system/bin/cmd package resolve-activity --brief --user 0 \
    -a android.intent.action.MAIN \
    -c android.intent.category.LAUNCHER \
    -p "$PACKAGE" 2>&1 || true)"
ACTIVITY="$(printf '%s\n' "$RESOLUTION" | awk 'index($0, "/") { component=$0 } END { print component }')"
[[ "$ACTIVITY" == */* ]] ||
    die "No launcher activity was resolved for '$PACKAGE'. Android replied: ${RESOLUTION:-<empty>}"

echo "Launching Android package: $PACKAGE"
echo "Resolved launcher: $ACTIVITY"

# Mirror Waydroid's own app launcher sequence: identify the active package,
# launch its main activity, then apply its multi-window immersive policy.
attach /system/bin/setprop waydroid.active_apps "$PACKAGE"
attach /system/bin/am start -W --user 0 -n "$ACTIVITY"
attach /system/bin/settings put global policy_control "immersive.full=*"

echo "Waiting up to $WINDOW_TIMEOUT seconds for the app's Wayland window..."
for (( second=1; second<=WINDOW_TIMEOUT; second++ )); do
    active="$(attach /system/bin/getprop waydroid.active_apps 2>/dev/null || true)"
    windows="$(attach /system/bin/getprop waydroid.open_windows 2>/dev/null || true)"
    if [[ "$active" == "$PACKAGE" && "$windows" =~ ^[1-9][0-9]*$ ]]; then
        echo "App window ready: package=$active waydroid.open_windows=$windows"
        exit 0
    fi
    sleep 1
done

echo "Android launched the activity, but a Wayland app window was not confirmed." >&2
echo "Package: $PACKAGE" >&2
echo "waydroid.active_apps=$(attach /system/bin/getprop waydroid.active_apps 2>/dev/null || true)" >&2
echo "waydroid.open_windows=$(attach /system/bin/getprop waydroid.open_windows 2>/dev/null || true)" >&2
echo "Inspect /tmp/apkrunner-lxc.log and Android logcat before retrying." >&2
exit 2
