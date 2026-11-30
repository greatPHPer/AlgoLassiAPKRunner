#!/usr/bin/env bash
# Launch an installed Android app in a Waydroid multi-window desktop window.
set -Eeuo pipefail

PACKAGE="${1:-}"
die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

[[ "$PACKAGE" =~ ^[A-Za-z0-9_]+(\.[A-Za-z0-9_]+)+$ ]] ||
    die "Usage: bash scripts/linux/launch-apk.sh <installed.package.name>"
command -v waydroid >/dev/null 2>&1 || die "Waydroid is not installed."

status="$(waydroid status 2>&1)" || die "Could not query Waydroid status: $status"
grep -qE '^Container:[[:space:]]*RUNNING$' <<< "$status" || die "Waydroid container is not running."
grep -qE '^Session:[[:space:]]*RUNNING$' <<< "$status" || die "Waydroid graphical session is not running."
multi_windows="$(waydroid prop get persist.waydroid.multi_windows 2>/dev/null | tr -d '\r' || true)"
[[ "$multi_windows" == "true" ]] || die "Waydroid multi-window mode is disabled."

echo "Launching Android package: $PACKAGE"
waydroid app launch "$PACKAGE"
echo "Launch request sent to Waydroid."
