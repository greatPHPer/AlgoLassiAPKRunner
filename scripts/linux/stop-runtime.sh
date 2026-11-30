#!/usr/bin/env bash
# Stop the current user's Waydroid session and container without deleting data.
set -Eeuo pipefail

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
[[ "$EUID" -ne 0 ]] || die "Run this helper as the logged-in desktop user, not as root."
command -v waydroid >/dev/null 2>&1 || die "Waydroid is not installed."
sudo -n true 2>/dev/null || die "No authenticated sudo session. Launch APK Runner with scripts/linux/run-apk-runner.sh."

echo "Stopping Waydroid user session..."
if ! waydroid session stop; then
    echo "Waydroid session stop reported an error; checking container state before continuing." >&2
fi

echo "Stopping Waydroid container..."
sudo -n waydroid container stop
echo "Waydroid stopped. APKs, Android images and persistent user data were retained."
