#!/usr/bin/env bash
# Stream an APK into Android Package Manager through LXC stdin.
# The APK is never copied into the Android rootfs or committed to the repository.
set -Eeuo pipefail

CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
APK_FILE="${1:-}"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

[[ -n "$APK_FILE" ]] || die "Usage: bash scripts/wsl2/install-apk.sh <path-to.apk>"
[[ -f "$APK_FILE" && -r "$APK_FILE" ]] || die "APK file is missing or unreadable: $APK_FILE"
[[ "${APK_FILE,,}" == *.apk ]] || die "Only .apk files are supported. Split APK bundles are not supported yet."
command -v lxc-info >/dev/null 2>&1 || die "LXC tools are missing."

STATE="$(sudo -n lxc-info -n "$CONTAINER_NAME" -sH 2>/dev/null || true)"
[[ "$STATE" == "RUNNING" ]] || die "Android container is not running."
BOOT="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop sys.boot_completed 2>/dev/null || true)"
[[ "$BOOT" == "1" ]] || die "Android is not boot-complete."
MULTI_WINDOWS="$(sudo -n lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
[[ "$MULTI_WINDOWS" == "true" ]] || die "Start APK Runner in app-only window mode before installing an APK."

APK_SIZE="$(stat -c '%s' -- "$APK_FILE")"
[[ "$APK_SIZE" =~ ^[1-9][0-9]*$ ]] || die "The selected APK is empty or its size could not be read."

echo "Streaming $(basename -- "$APK_FILE") ($APK_SIZE bytes) to Android Package Manager..."
echo "No temporary copy is created inside the Android container."

sudo -n lxc-attach -n "$CONTAINER_NAME" -- \
    /system/bin/pm install -r -S "$APK_SIZE" - < "$APK_FILE"
