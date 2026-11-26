#!/usr/bin/env bash
# Assemble the Android system/vendor images and persistent /data for LXC.
set -Eeuo pipefail

CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
RUNTIME_ROOT="${APK_RUNNER_RUNTIME_ROOT:-${HOME:?HOME must be set}/apkrunner-runtime}"
SYSTEM_IMAGE="${APK_RUNNER_SYSTEM_IMAGE:-/mnt/c/APKRunnerImages/system.img}"
VENDOR_IMAGE="${APK_RUNNER_VENDOR_IMAGE:-/mnt/c/APKRunnerImages/vendor.img}"
LOWER="${APK_RUNNER_SYSTEM_LOWER:-$RUNTIME_ROOT/mounts/system-lower}"
OVERLAY_ROOT="${APK_RUNNER_OVERLAY_ROOT:-$RUNTIME_ROOT/overlay/system}"
UPPER="${APK_RUNNER_OVERLAY_UPPER:-$OVERLAY_ROOT/upper}"
WORK_PARENT="${APK_RUNNER_OVERLAY_WORK_PARENT:-$OVERLAY_ROOT/work-runtime}"
WORKDIR="${APK_RUNNER_OVERLAY_WORKDIR:-}"
ROOTFS="${APK_RUNNER_ROOTFS:-$RUNTIME_ROOT/rootfs}"
DATA="${APK_RUNNER_ANDROID_DATA:-$RUNTIME_ROOT/data}"
PATCH="$UPPER/system/system_ext/etc/init/init.lineage-system_ext.rc"

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
root() { sudo -- "$@"; }

state="$(root lxc-info -n "$CONTAINER_NAME" -sH 2>/dev/null || true)"
[[ "$state" == STOPPED ]] || die "Container must be STOPPED (state: ${state:-unknown})."

root test -f "$SYSTEM_IMAGE" || die "System image not found: $SYSTEM_IMAGE"
root test -f "$VENDOR_IMAGE" || die "Vendor image not found: $VENDOR_IMAGE"
for directory in "$UPPER" "$ROOTFS" "$DATA"; do
    root test -d "$directory" || die "Required directory missing: $directory"
done

# These are mountpoint/work directories, not data directories.
root mkdir -p "$LOWER"

mounts=("$LOWER" "$ROOTFS" "$ROOTFS/vendor" "$ROOTFS/data")
count=0
for mount_path in "${mounts[@]}"; do
    if mountpoint -q "$mount_path"; then
        ((count += 1))
    fi
done

if (( count == 4 )); then
    [[ "$(findmnt -n -o FSTYPE --mountpoint "$LOWER")" == ext4 ]] ||
        die "Existing system lower mount is not ext4."
    [[ "$(findmnt -n -o FSTYPE --mountpoint "$ROOTFS")" == overlay ]] ||
        die "Existing rootfs mount is not OverlayFS."
    [[ "$(findmnt -n -o FSTYPE --mountpoint "$ROOTFS/vendor")" == ext4 ]] ||
        die "Existing vendor mount is not ext4."
    vendor_options="$(findmnt -n -o OPTIONS --mountpoint "$ROOTFS/vendor")"
    case ",$vendor_options," in
        *,ro,*) ;;
        *) die "Existing vendor mount is not read-only." ;;
    esac
    [[ "$(root stat -c '%d:%i' "$DATA")" == "$(root stat -c '%d:%i' "$ROOTFS/data")" ]] ||
        die "Existing /data bind mount does not match the configured persistent data directory."
    echo "Existing Android filesystem assembly verified."
    findmnt --mountpoint "$LOWER"
    findmnt --mountpoint "$ROOTFS"
    findmnt --mountpoint "$ROOTFS/vendor"
    findmnt --mountpoint "$ROOTFS/data"
    exit 0
fi

(( count == 0 )) ||
    die "Partial mount state ($count/4). Inspect with findmnt -R '$ROOTFS'; refusing automatic repair."

# OverlayFS requires a fresh, empty workdir for each new mount.
# It creates its own internal "work" entries under the supplied directory.
# Allocate a unique directory rather than reusing a previous mount's workdir.
root mkdir -p "$WORK_PARENT"
if [[ -z "$WORKDIR" ]]; then
    WORKDIR="$(root mktemp -d "$WORK_PARENT/session.XXXXXXXX")"
else
    root mkdir -p "$WORKDIR"
fi

[[ -z "$(root find "$WORKDIR" -mindepth 1 -maxdepth 1 -print -quit)" ]] ||
    die "OverlayFS work directory is not empty: $WORKDIR. No files were removed."

[[ "$(root stat -c '%d' "$UPPER")" == "$(root stat -c '%d' "$WORKDIR")" ]] ||
    die "OverlayFS upper and work directories are on different filesystems."

echo "Using fresh OverlayFS work directory: $WORKDIR"

root test -f "$PATCH" || die "Persistent keychord patch is missing: $PATCH"

lower_mounted=0
rootfs_mounted=0
vendor_mounted=0
data_mounted=0

cleanup() {
    local rc=$?
    if (( rc != 0 )); then
        echo "Assembly failed; unmounting only mounts created by this run." >&2
        ((data_mounted)) && root umount "$ROOTFS/data" || true
        ((vendor_mounted)) && root umount "$ROOTFS/vendor" || true
        ((rootfs_mounted)) && root umount "$ROOTFS" || true
        ((lower_mounted)) && root umount "$LOWER" || true
    fi
}
trap cleanup EXIT

echo "========== SYSTEM IMAGE (READ-ONLY) =========="
root timeout 90s mount -o loop,ro,noload "$SYSTEM_IMAGE" "$LOWER"
lower_mounted=1
root test -x "$LOWER/system/bin/init" || die "Android init executable missing."
root test -L "$LOWER/init" || die "Expected /init symlink missing."

echo "========== SYSTEM OVERLAY =========="
root mount -t overlay overlay \
    -o "lowerdir=$LOWER,upperdir=$UPPER,workdir=$WORKDIR" \
    "$ROOTFS"
rootfs_mounted=1
[[ "$(findmnt -n -o FSTYPE --mountpoint "$ROOTFS")" == overlay ]] ||
    die "OverlayFS verification failed."
root test -x "$ROOTFS/system/bin/init" || die "Merged Android init is missing."
root test -L "$ROOTFS/init" || die "Merged /init symlink is missing."

# vendor and data mountpoint directories are supplied by the mounted system image.
for target in "$ROOTFS/vendor" "$ROOTFS/data"; do
    root test -d "$target" || die "Android image mountpoint is missing: $target"
    [[ -z "$(root find "$target" -mindepth 1 -maxdepth 1 -print -quit)" ]] ||
        die "Mount target is not empty: $target"
done

echo "========== VENDOR IMAGE (READ-ONLY) =========="
root timeout 90s mount -o loop,ro,noload "$VENDOR_IMAGE" "$ROOTFS/vendor"
vendor_mounted=1
vendor_options="$(findmnt -n -o OPTIONS --mountpoint "$ROOTFS/vendor")"
case ",$vendor_options," in
    *,ro,*) ;;
    *) die "Vendor image is not read-only." ;;
esac
for item in build.prop waydroid.prop bin etc lib lib64; do
    root test -e "$ROOTFS/vendor/$item" || die "Vendor entry missing: $item"
done

echo "========== PERSISTENT ANDROID DATA =========="
root mount --bind "$DATA" "$ROOTFS/data"
data_mounted=1
[[ "$(root stat -c '%d:%i' "$DATA")" == "$(root stat -c '%d:%i' "$ROOTFS/data")" ]] ||
    die "Persistent /data bind verification failed."

echo "========== INIT PATCH =========="
root cmp -s "$PATCH" "$ROOTFS/system/system_ext/etc/init/init.lineage-system_ext.rc" ||
    die "Keychord patch is not visible in the merged rootfs."

echo "========== ASSEMBLY COMPLETE =========="
echo "OverlayFS work directory: $WORKDIR"
findmnt --mountpoint "$LOWER"
findmnt --mountpoint "$ROOTFS"
findmnt --mountpoint "$ROOTFS/vendor"
findmnt --mountpoint "$ROOTFS/data"
trap - EXIT
