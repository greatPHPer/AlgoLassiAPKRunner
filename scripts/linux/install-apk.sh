#!/usr/bin/env bash
# Install an APK into the user's existing Waydroid instance.
set -Eeuo pipefail

APK_FILE="${1:-}"
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

[[ -n "$APK_FILE" ]] || die "Usage: bash scripts/linux/install-apk.sh <path-to.apk>"
[[ -f "$APK_FILE" && -r "$APK_FILE" ]] || die "APK file is missing or unreadable: $APK_FILE"
[[ "${APK_FILE,,}" == *.apk ]] || die "Only ordinary .apk files are supported; split APK bundles are not supported."
command -v waydroid >/dev/null 2>&1 || die "Waydroid is not installed."

status="$(waydroid status 2>&1)" || die "Could not query Waydroid status: $status"
grep -qE '^Container:[[:space:]]*RUNNING$' <<< "$status" || die "Waydroid container is not running."
grep -qE '^Session:[[:space:]]*RUNNING$' <<< "$status" || die "Waydroid graphical session is not running."
multi_windows="$(waydroid prop get persist.waydroid.multi_windows 2>/dev/null | tr -d '\r' || true)"
[[ "$multi_windows" == "true" ]] || die "Waydroid multi-window mode is disabled. Start Android from APK Runner first."

echo "Installing $(basename -- "$APK_FILE") through Waydroid..."
waydroid app install "$APK_FILE"
echo "APK installation completed."
