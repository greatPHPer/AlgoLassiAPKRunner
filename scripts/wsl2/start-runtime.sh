#!/usr/bin/env bash
# Prepare WSL host, assemble filesystems, start Android, and open WSLg desktop.
# Packaged builds use the bundled Runtime AppHost; source checkouts use dotnet run.
set -Eeuo pipefail
SCRIPT_DIR="$(cd -- "$(dirname -- "$0")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"

# Optional per-machine settings. Keep .env out of Git; .env.example is the template.
RUNTIME_ENV_FILE="${APK_RUNNER_ENV_FILE:-$REPO_ROOT/.env}"
if [[ -f "$RUNTIME_ENV_FILE" ]]; then
    echo "Loading runtime settings: $RUNTIME_ENV_FILE"
    set -a
    # This is a user-owned shell-compatible configuration file.
    # shellcheck disable=SC1090
    source "$RUNTIME_ENV_FILE"
    set +a
fi

RUNTIME_APP_DLL="$REPO_ROOT/app/runtime/APKRunner.Runtime.dll"
RUNTIME_PROJECT="$REPO_ROOT/src/APKRunner.Runtime/APKRunner.Runtime.csproj"
CONTAINER_NAME="${APK_RUNNER_LXC_NAME:-apkrunner-android}"
LXC_CONFIG="${APK_RUNNER_LXC_CONFIG:-/var/lib/lxc/$CONTAINER_NAME/config}"
WSLG_RUNTIME_DIR="${APK_RUNNER_WSLG_RUNTIME_DIR:-/mnt/wslg/runtime-dir}"
WINDOW_TIMEOUT="${APK_RUNNER_WINDOW_TIMEOUT_SECONDS:-45}"
DESKTOP_MODE="${APK_RUNNER_DESKTOP_MODE:-full-ui}"
RESIZE_INTERVAL_MS="${APK_RUNNER_RESIZE_INTERVAL_MS:-}"
RESIZE_PROPERTY="persist.waydroid.resize_interval_ms"
ROOTFS="${APK_RUNNER_ROOTFS:-${APK_RUNNER_RUNTIME_ROOT:-$HOME/apkrunner-runtime}/rootfs}"

die(){ printf 'ERROR: %s\n' "$*" >&2; exit 1; }
case "$DESKTOP_MODE" in
    full-ui|app-only|bootstrap-app-only) ;;
    *) die "APK_RUNNER_DESKTOP_MODE must be 'full-ui', 'app-only', or 'bootstrap-app-only'." ;;
esac
if [[ -n "$RESIZE_INTERVAL_MS" ]]; then
    [[ "$RESIZE_INTERVAL_MS" =~ ^[0-9]{1,5}$ ]] ||
        die "APK_RUNNER_RESIZE_INTERVAL_MS must be an integer from 0 to 60000."
    (( 10#$RESIZE_INTERVAL_MS <= 60000 )) ||
        die "APK_RUNNER_RESIZE_INTERVAL_MS must be an integer from 0 to 60000."
fi
grep -qiE 'microsoft|wsl' /proc/sys/kernel/osrelease || die "WSL2 is required."
command -v dotnet >/dev/null 2>&1 || die ".NET 10 runtime/command not found."

# Invoke the packaged runtime controller assembly through dotnet. CloudRunner
# explicitly marks only the selected desktop entrypoint executable; using the
# DLL here avoids depending on ZIP/DrvFS preserving the runtime AppHost mode.
# Source checkouts retain the SDK-based fallback for development.
if [[ -f "$RUNTIME_APP_DLL" ]]; then
    RUNTIME_COMMAND=(dotnet "$RUNTIME_APP_DLL")
elif [[ -f "$RUNTIME_PROJECT" ]]; then
    dotnet --list-sdks 2>/dev/null | grep -qE '^10\.' ||
        die "The source checkout requires the .NET 10 SDK; the packaged runtime assembly is not present."
    RUNTIME_COMMAND=(dotnet run --project "$RUNTIME_PROJECT" -c Release --)
else
    die "Runtime controller is missing. Expected bundled assembly at $RUNTIME_APP_DLL or source project at $RUNTIME_PROJECT."
fi

run_runtime() {
    "${RUNTIME_COMMAND[@]}" "$@"
}

command -v lxc-info >/dev/null 2>&1 || die "LXC tools not found."
[[ "$WINDOW_TIMEOUT" =~ ^[0-9]+$ ]] && (( WINDOW_TIMEOUT >= 5 && WINDOW_TIMEOUT <= 180 )) ||
    die "Window timeout must be 5-180 seconds."
[[ -S "$WSLG_RUNTIME_DIR/wayland-0" ]] ||
    die "WSLg socket missing: $WSLG_RUNTIME_DIR/wayland-0"
sudo test -r "$LXC_CONFIG" || die "LXC config is missing: $LXC_CONFIG"
sudo grep -Fq "lxc.mount.entry = $WSLG_RUNTIME_DIR run/user/1000 none bind" "$LXC_CONFIG" ||
    die "LXC config must bind $WSLG_RUNTIME_DIR to run/user/1000."

echo "========== PREPARE WSL HOST =========="
run_runtime prepare-host

echo "========== ASSEMBLE ANDROID FILESYSTEM =========="
bash "$SCRIPT_DIR/assemble-runtime.sh"

if [[ -n "$RESIZE_INTERVAL_MS" ]]; then
    HWC_PATH="$ROOTFS/vendor/lib64/hw/hwcomposer.waydroid.so"
    sudo test -r "$HWC_PATH" || die "Configured vendor image is missing $HWC_PATH."
    sudo grep -aFq "$RESIZE_PROPERTY" "$HWC_PATH" ||
        die "A resize interval was requested, but the selected vendor HWC does not expose $RESIZE_PROPERTY. Use a PR #92-enabled HWC image or leave APK_RUNNER_RESIZE_INTERVAL_MS unset."
    echo "PR #92 resize support detected in the selected vendor HWC."
fi

echo "========== START ANDROID =========="
run_runtime start

# The HWC reads this persistent property during device initialization.
# On a fresh /data directory, set it after the first boot and restart once.
# Later starts find the persisted value already present and do not restart.
if [[ -n "$RESIZE_INTERVAL_MS" ]]; then
    CURRENT_RESIZE_INTERVAL="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop "$RESIZE_PROPERTY" 2>/dev/null || true)"
    if [[ "$CURRENT_RESIZE_INTERVAL" != "$RESIZE_INTERVAL_MS" ]]; then
        echo "========== PERSIST HWC RESIZE INTERVAL =========="
        sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/setprop "$RESIZE_PROPERTY" "$RESIZE_INTERVAL_MS"
        ACTUAL_RESIZE_INTERVAL="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop "$RESIZE_PROPERTY" 2>/dev/null || true)"
        [[ "$ACTUAL_RESIZE_INTERVAL" == "$RESIZE_INTERVAL_MS" ]] ||
            die "Android did not confirm $RESIZE_PROPERTY=$RESIZE_INTERVAL_MS (read back: ${ACTUAL_RESIZE_INTERVAL:-empty})."

        # Allow init to persist the property under /data/property before stopping.
        sleep 2
        echo "Restarting Android once so the HWC reads the persisted resize interval..."
        run_runtime stop
        run_runtime start

        ACTUAL_RESIZE_INTERVAL="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop "$RESIZE_PROPERTY" 2>/dev/null || true)"
        [[ "$ACTUAL_RESIZE_INTERVAL" == "$RESIZE_INTERVAL_MS" ]] ||
            die "Resize interval did not survive Android restart (read back: ${ACTUAL_RESIZE_INTERVAL:-empty})."
    fi
    echo "HWC resize interval active: $RESIZE_INTERVAL_MS ms"
fi

if [[ "$DESKTOP_MODE" == "bootstrap-app-only" ]]; then
    echo "========== QUIET APP-ONLY BOOTSTRAP =========="
    echo "Android is booted without requesting the Waydroid launcher window."
    echo "The caller can now enable persistent multi-window mode and restart into app-only mode."
    exit 0
fi

if [[ "$DESKTOP_MODE" == "full-ui" ]]; then
    echo "========== REQUEST FULL WAYDROID DESKTOP =========="
    sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/setprop waydroid.active_apps Waydroid

    echo "Waiting up to $WINDOW_TIMEOUT seconds for a WSLg window..."
    for (( second=1; second<=WINDOW_TIMEOUT; second++ )); do
        active="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop waydroid.active_apps 2>/dev/null || true)"
        windows="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop waydroid.open_windows 2>/dev/null || true)"
        if [[ "$active" == Waydroid && "$windows" =~ ^[1-9][0-9]*$ ]]; then
            echo "Android full UI ready: waydroid.active_apps=$active waydroid.open_windows=$windows"
            exit 0
        fi
        sleep 1
    done

    echo "Android booted, but no Waydroid desktop window registered." >&2
    echo "Container left running for diagnosis. Check Runtime status and logs." >&2
    exit 2
fi

echo "========== APP-ONLY DESKTOP MODE =========="
MULTI_WINDOWS="$(sudo lxc-attach -n "$CONTAINER_NAME" -- /system/bin/getprop persist.waydroid.multi_windows 2>/dev/null || true)"
[[ "$MULTI_WINDOWS" == "true" ]] ||
    die "App-only mode requires persist.waydroid.multi_windows=true. Run scripts/wsl2/configure-window-mode.sh app-only while Android is running, stop Android, then restart in app-only mode."
echo "Android runtime ready without opening the Waydroid launcher."
echo "Launch an installed package with: bash scripts/wsl2/launch-apk.sh <package.name>"
