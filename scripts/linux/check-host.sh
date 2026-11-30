#!/usr/bin/env bash
# Read-only validation for the native Linux + Waydroid backend.
set -Eeuo pipefail

failures=0
warnings=0
pass() { printf '[PASS] %s\n' "$1"; }
warn() { printf '[WARN] %s\n' "$1"; warnings=$((warnings + 1)); }
fail() { printf '[FAIL] %s\n' "$1" >&2; failures=$((failures + 1)); }

if [[ "$(uname -m)" == "x86_64" ]]; then
    pass "x86_64 host architecture"
else
    fail "Expected x86_64; detected $(uname -m)"
fi

if [[ -r /etc/os-release ]]; then
    # shellcheck disable=SC1091
    . /etc/os-release
    pass "Linux distribution: ${PRETTY_NAME:-${ID:-unknown}}"
else
    warn "/etc/os-release is unavailable; distribution could not be identified"
fi

if [[ -n "${WAYLAND_DISPLAY:-}" && -n "${XDG_RUNTIME_DIR:-}" ]]; then
    socket="$WAYLAND_DISPLAY"
    [[ "$socket" == /* ]] || socket="$XDG_RUNTIME_DIR/$socket"
    if [[ -S "$socket" ]]; then
        pass "Wayland socket: $socket"
    else
        fail "Wayland socket is not available: $socket"
    fi
else
    fail "A Wayland desktop session is required (WAYLAND_DISPLAY and XDG_RUNTIME_DIR must be set)"
fi

if command -v waydroid >/dev/null 2>&1; then
    pass "Waydroid command: $(command -v waydroid)"
    if status="$(waydroid status 2>&1)"; then
        printf '%s\n' "$status"
        if grep -qE '^Container:[[:space:]]' <<< "$status"; then
            pass "Waydroid status command is responding"
        else
            warn "Waydroid is installed, but its container status is not reported. Complete Waydroid initialization using the upstream instructions."
        fi
    else
        warn "Waydroid is installed but status could not be queried: $status"
    fi
else
    fail "Waydroid is not installed. Follow the official Waydroid installation guide first."
fi

if [[ -n "${DBUS_SESSION_BUS_ADDRESS:-}" || -S "${XDG_RUNTIME_DIR:-/nonexistent}/bus" ]]; then
    pass "User D-Bus session is available"
else
    fail "No user D-Bus session detected. Run APK Runner from your graphical desktop login."
fi

if command -v dotnet >/dev/null 2>&1; then
    pass ".NET command: $(command -v dotnet)"
    if dotnet --list-runtimes 2>/dev/null | grep -qE '^Microsoft\.NETCore\.App 10\.'; then
        pass ".NET 10 runtime is installed"
    else
        warn ".NET 10 runtime was not found; the published desktop assembly needs it"
    fi
else
    fail ".NET is not installed or is not on PATH"
fi

printf '\nNative Linux preflight: %s failure(s), %s warning(s).\n' "$failures" "$warnings"
if (( failures > 0 )); then
    exit 2
fi
printf 'This check is read-only. It does not install packages, initialize Waydroid, or change host settings.\n'
