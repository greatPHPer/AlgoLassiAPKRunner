#!/usr/bin/env bash
# Read-only snapshot of the currently working WSL2 + LXC + Waydroid-derived lab.
# Run from the repository root inside Ubuntu with:
#   bash scripts/wsl2/collect-runtime-baseline.sh
#
# This script does not mount filesystems, change permissions, edit config,
# stop/start containers, install packages, or write runtime state. It may invoke
# sudo for read-only inspection of LXC configuration and process metadata.

set +e

CONTAINER_NAME="$APK_RUNNER_LXC_NAME"
[ -n "$CONTAINER_NAME" ] || CONTAINER_NAME="apkrunner-android"
RUNTIME_ROOT="$APK_RUNNER_RUNTIME_ROOT"
[ -n "$RUNTIME_ROOT" ] || RUNTIME_ROOT="$HOME/apkrunner-runtime"
SYSTEM_IMAGE="$APK_RUNNER_SYSTEM_IMAGE"
[ -n "$SYSTEM_IMAGE" ] || SYSTEM_IMAGE="/mnt/c/APKRunnerImages/system.img"
VENDOR_IMAGE="$APK_RUNNER_VENDOR_IMAGE"
[ -n "$VENDOR_IMAGE" ] || VENDOR_IMAGE="/mnt/c/APKRunnerImages/vendor.img"
LXC_CONFIG="$APK_RUNNER_LXC_CONFIG"
[ -n "$LXC_CONFIG" ] || LXC_CONFIG="/var/lib/lxc/$CONTAINER_NAME/config"

section() {
    printf '\n========== %s ==========\n' "$1"
}

root_read() {
    if command -v sudo >/dev/null 2>&1; then
        sudo "$@"
    else
        "$@"
    fi
}

section "HOST IDENTITY"
printf 'Collected UTC: '
date -u '+%Y-%m-%dT%H:%M:%SZ' 2>/dev/null
printf 'User: %s\n' "$(id -un 2>/dev/null)"
printf 'Home: %s\n' "$HOME"
uname -a 2>&1
if [ -r /etc/os-release ]; then
    grep -E '^(PRETTY_NAME|ID|VERSION_ID)=' /etc/os-release
fi
if grep -qiE 'microsoft|wsl' /proc/sys/kernel/osrelease 2>/dev/null; then
    echo "Environment: WSL kernel detected"
else
    echo "Environment: WSL kernel marker not detected"
fi

section "SESSION ENVIRONMENT"
for variable in DISPLAY WAYLAND_DISPLAY XDG_RUNTIME_DIR PULSE_SERVER; do
    eval "value=\$$variable"
    if [ -n "$value" ]; then
        printf '%s=%s\n' "$variable" "$value"
    else
        printf '%s=<unset>\n' "$variable"
    fi
done
WAYLAND_RUNTIME="$XDG_RUNTIME_DIR"
[ -n "$WAYLAND_RUNTIME" ] || WAYLAND_RUNTIME="/run/user/$(id -u)"
for path in /mnt/wslg/runtime-dir/wayland-0 "$WAYLAND_RUNTIME/wayland-0"; do
    if [ -S "$path" ]; then
        ls -ln "$path"
    fi
done

section "KERNEL FEATURES"
echo "Kernel release: $(uname -r)"
CONFIG_FILE=""
if [ -r /proc/config.gz ] && command -v zcat >/dev/null 2>&1; then
    CONFIG_FILE="/proc/config.gz"
    zcat "$CONFIG_FILE" 2>/dev/null |
        grep -E '^CONFIG_ANDROID_BINDER_(IPC|FS|DEVICES)='
else
    for candidate in "/boot/config-$(uname -r)" "/lib/modules/$(uname -r)/build/.config"; do
        if [ -r "$candidate" ]; then
            CONFIG_FILE="$candidate"
            break
        fi
    done
    if [ -n "$CONFIG_FILE" ]; then
        grep -E '^CONFIG_ANDROID_BINDER_(IPC|FS|DEVICES)=' "$CONFIG_FILE"
    else
        echo "Kernel config file not readable; Binder config not reported."
    fi
fi
printf 'Cgroup filesystem: '
stat -fc '%T' /sys/fs/cgroup 2>/dev/null || true
printf 'AppArmor enabled: '
if [ -r /sys/module/apparmor/parameters/enabled ]; then
    cat /sys/module/apparmor/parameters/enabled
else
    echo "not detected"
fi

section "HOST MOUNTS"
for mount_path in /dev/binderfs /sys/kernel/security /sys/fs/cgroup; do
    printf '%s: ' "$mount_path"
    if mountpoint -q "$mount_path" 2>/dev/null; then
        echo "mounted"
        findmnt -n -o TARGET,FSTYPE,OPTIONS "$mount_path" 2>/dev/null
    else
        echo "not mounted"
    fi
done
echo "BinderFS entries:"
ls -ln /dev/binderfs 2>&1
echo "SecurityFS:"
findmnt -n -o TARGET,FSTYPE,OPTIONS /sys/kernel/security 2>&1

section "LXC TOOLING AND CONTAINER"
for tool in lxc-start lxc-stop lxc-info lxc-attach; do
    printf '%s: ' "$tool"
    command -v "$tool" 2>/dev/null || echo "not found"
done
lxc-start --version 2>&1
echo "Container name: $CONTAINER_NAME"
CONTAINER_STATE="$(root_read lxc-info -n "$CONTAINER_NAME" -sH 2>/dev/null)"
[ -n "$CONTAINER_STATE" ] || CONTAINER_STATE="UNKNOWN"
echo "Container state: $CONTAINER_STATE"
echo "Container config: $LXC_CONFIG"
if root_read test -r "$LXC_CONFIG"; then
    echo "Relevant LXC settings (paths are machine-specific):"
    root_read grep -E '^(lxc\.rootfs\.path|lxc\.init\.cmd|lxc\.arch|lxc\.autodev|lxc\.mount\.auto|lxc\.mount\.entry|lxc\.environment|lxc\.apparmor\.profile|lxc\.apparmor\.allow_nesting|lxc\.pty\.max|lxc\.tty\.max|lxc\.cap\.drop|lxc\.cap\.keep)' "$LXC_CONFIG" 2>&1
else
    echo "LXC config not readable or not found."
fi

section "ANDROID IMAGE FILES"
for image_path in "$SYSTEM_IMAGE" "$VENDOR_IMAGE"; do
    echo "--- $image_path"
    if [ -f "$image_path" ]; then
        ls -lh "$image_path"
        file "$image_path" 2>&1
        sha256sum "$image_path" 2>&1
    else
        echo "Not found."
    fi
done

section "RUNTIME OVERLAY AND DATA"
for path in \
    "$RUNTIME_ROOT/rootfs" \
    "$RUNTIME_ROOT/overlay/system/upper" \
    "$RUNTIME_ROOT/data"
do
    echo "--- $path"
    if [ -e "$path" ]; then
        ls -ldn "$path"
        findmnt -T "$path" -n -o TARGET,FSTYPE,OPTIONS 2>/dev/null
    else
        echo "Not found."
    fi
done
echo "Persistent keychord overlay copy:"
KEYCHORD_FILE="$RUNTIME_ROOT/overlay/system/upper/system/system_ext/etc/init/init.lineage-system_ext.rc"
if [ -f "$KEYCHORD_FILE" ]; then
    ls -ln "$KEYCHORD_FILE"
    if grep -q 'keycodes 114 115 116' "$KEYCHORD_FILE"; then
        echo "WARNING: bugreport keychord registration is still present."
    else
        echo "Verified: bugreport keycodes 114 115 116 is absent from the upper copy."
    fi
else
    echo "Not found at expected path."
fi

section "ANDROID RUNTIME STATE"
if [ "$CONTAINER_STATE" = "RUNNING" ] && command -v lxc-attach >/dev/null 2>&1; then
    root_read lxc-attach -n "$CONTAINER_NAME" -- /system/bin/sh -c '
        for property in \
            ro.build.version.release \
            ro.build.version.sdk \
            sys.boot_completed \
            init.svc.zygote \
            init.svc.zygote_secondary \
            init.svc.system_server \
            init.svc.idmap2d \
            init.svc.surfaceflinger \
            init.svc.vendor.hwcomposer-2-1 \
            init.svc.vendor.sensors-hal-1-0 \
            waydroid.active_apps \
            waydroid.open_windows \
            waydroid.stub_sensors_hal
        do
            echo "$property=$(getprop "$property")"
        done
        echo "Input directory:"
        ls -ldn /dev/input 2>&1
        echo "Input FIFO entries:"
        ls -ln /dev/input 2>&1
        echo "Detected Wayland input devices:"
        dumpsys input 2>&1 |
            grep -E "wayland_keyboard|wayland_pointer|wayland_touch|wayland_tablet" || true
        echo "Installed F-Droid package:"
        pm list packages 2>/dev/null | grep -i "org.fdroid.fdroid" || true
        echo "SurfaceFlinger renderer:"
        dumpsys SurfaceFlinger 2>&1 |
            grep -i -m 3 -E "GLES:|renderer|SwiftShader|ANGLE" || true
    ' 2>&1
else
    echo "Container is not running; Android properties were not queried."
fi

section "END OF SNAPSHOT"
echo "This report is read-only. Review machine-specific paths before sharing it."
