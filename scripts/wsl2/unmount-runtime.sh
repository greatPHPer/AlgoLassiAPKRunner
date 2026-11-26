#!/usr/bin/env bash
# Release runtime mounts after Android has stopped. Never deletes files.
set -Eeuo pipefail
CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
RUNTIME_ROOT="${APK_RUNNER_RUNTIME_ROOT:-${HOME:?HOME must be set}/apkrunner-runtime}"
LOWER="${APK_RUNNER_SYSTEM_LOWER:-$RUNTIME_ROOT/mounts/system-lower}"
ROOTFS="${APK_RUNNER_ROOTFS:-$RUNTIME_ROOT/rootfs}"
state="$(sudo lxc-info -n "$CONTAINER_NAME" -sH 2>/dev/null || true)"
[[ "$state" == STOPPED ]] || { echo "Container must be STOPPED (state: ${state:-unknown})." >&2; exit 1; }
for target in "$ROOTFS/data" "$ROOTFS/vendor" "$ROOTFS" "$LOWER"; do
    if mountpoint -q "$target"; then
        echo "Unmounting $target"
        sudo umount -- "$target"
    fi
done
echo "Mounts released. Images, OverlayFS upper/work, and Android data were not deleted."
