#!/usr/bin/env bash
# Start an initialized native Waydroid container and its current-user Wayland session.
set -Eeuo pipefail

die() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }
[[ "$EUID" -ne 0 ]] || die "Run this helper as the logged-in desktop user, not as root."
command -v waydroid >/dev/null 2>&1 || die "Waydroid is not installed."
command -v sudo >/dev/null 2>&1 || die "sudo is required to control the Waydroid container."
sudo -n true 2>/dev/null || die "No authenticated sudo session. Launch APK Runner with scripts/linux/run-apk-runner.sh."

[[ -n "${XDG_RUNTIME_DIR:-}" && -n "${WAYLAND_DISPLAY:-}" ]] ||
    die "A Wayland desktop session is required."
wayland_socket="$WAYLAND_DISPLAY"
[[ "$wayland_socket" == /* ]] || wayland_socket="$XDG_RUNTIME_DIR/$wayland_socket"
[[ -S "$wayland_socket" ]] || die "Wayland socket is unavailable: $wayland_socket"

status_text() { waydroid status 2>&1; }
status_value() {
    local key="$1" value
    value="$(status_text | sed -nE "s/^$key:[[:space:]]*//p" | head -n 1)"
    printf '%s' "$value"
}

echo "========== WAYDROID CONTAINER =========="
container_state="$(status_value Container || true)"
if [[ "$container_state" != "RUNNING" ]]; then
    sudo -n waydroid container start
fi

for ((second=1; second<=90; second++)); do
    [[ "$(status_value Container || true)" == "RUNNING" ]] && break
    sleep 1
done
[[ "$(status_value Container || true)" == "RUNNING" ]] ||
    die "Waydroid container did not reach RUNNING. Inspect: sudo waydroid log"

start_session() {
    if command -v systemctl >/dev/null 2>&1         && systemctl --user cat waydroid-session.service >/dev/null 2>&1; then
        systemctl --user start waydroid-session.service
    else
        local state_dir="${XDG_STATE_HOME:-$HOME/.local/state}/algolassi-apk-runner"
        mkdir -p "$state_dir"
        nohup waydroid session start >> "$state_dir/waydroid-session.log" 2>&1 </dev/null &
        echo "Started Waydroid session command in the background (log: $state_dir/waydroid-session.log)."
    fi
}

wait_for_session() {
    for ((second=1; second<=120; second++)); do
        [[ "$(status_value Session || true)" == "RUNNING" ]] && return 0
        sleep 1
    done
    return 1
}

echo "========== WAYDROID WAYLAND SESSION =========="
if [[ "$(status_value Session || true)" != "RUNNING" ]]; then
    start_session
fi
wait_for_session || die "Waydroid session did not become RUNNING. Inspect 'waydroid log' and the user service journal."

multi_windows="$(waydroid prop get persist.waydroid.multi_windows 2>/dev/null | tr -d '\r' || true)"
if [[ "$multi_windows" != "true" ]]; then
    echo "========== ENABLE MULTI-WINDOW MODE =========="
    waydroid prop set persist.waydroid.multi_windows true
    if command -v systemctl >/dev/null 2>&1         && systemctl --user cat waydroid-session.service >/dev/null 2>&1; then
        systemctl --user restart waydroid-session.service
    else
        waydroid session stop
        start_session
    fi
    wait_for_session || die "Waydroid session did not return after enabling multi-window mode."
fi

[[ "$(status_value Container || true)" == "RUNNING" ]] || die "Waydroid container stopped unexpectedly."
[[ "$(status_value Session || true)" == "RUNNING" ]] || die "Waydroid session stopped unexpectedly."
[[ "$(waydroid prop get persist.waydroid.multi_windows 2>/dev/null | tr -d '\r')" == "true" ]] ||
    die "Waydroid multi-window mode could not be confirmed."

echo "APK Runner native Linux session ready. Waydroid is running in multi-window mode."
