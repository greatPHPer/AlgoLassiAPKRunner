#!/usr/bin/env bash
# Check or install the Ubuntu userspace prerequisites for the APK Runner WSL2 PoC.
# Default mode is read-only. Package installation requires the explicit --install flag.
set -Eeuo pipefail

MODE="check"
EXPECTED_LXC_VERSION="6.0.6"
case "${1:-}" in
    "")
        ;;
    --check|--check-only)
        ;;
    --install)
        MODE="install"
        ;;
    --help|-h)
        cat <<'HELP'
Usage:
  bash scripts/wsl2/provision-ubuntu.sh [--check-only|--install]

Modes:
  --check-only  Read-only prerequisite report (default).
  --install     Install missing Ubuntu packages and the Ubuntu LXC package whose
                candidate version matches the pinned LXC 6.0.6.
                Does not configure WSL, replace the kernel, generate LXC config,
                download Android images, or start/stop the Android container.
HELP
        exit 0
        ;;
    *)
        echo "Unknown argument: $1" >&2
        echo "Use --help for usage." >&2
        exit 64
        ;;
esac

NEEDS=0
BLOCKERS=0
WARNINGS=0

pass() { printf '[PASS] %s\n' "$*"; }
need() {
    printf '[NEEDS] %s\n' "$*"
    NEEDS=$((NEEDS + 1))
}
block() {
    printf '[BLOCKED] %s\n' "$*"
    BLOCKERS=$((BLOCKERS + 1))
}
warn() {
    printf '[WARN] %s\n' "$*"
    WARNINGS=$((WARNINGS + 1))
}

run_root() {
    if (( EUID == 0 )); then
        "$@"
    else
        sudo -- "$@"
    fi
}

is_wsl() {
    grep -qiE 'microsoft|wsl' /proc/sys/kernel/osrelease 2>/dev/null
}

read_os_release() {
    if [[ -r /etc/os-release ]]; then
        # shellcheck disable=SC1091
        . /etc/os-release
    else
        ID=""
        PRETTY_NAME="unknown Linux distribution"
    fi
}

kernel_config_file=""
if [[ -r /proc/config.gz ]] && command -v zcat >/dev/null 2>&1; then
    kernel_config_file="/proc/config.gz"
else
    for candidate in "/boot/config-$(uname -r)" "/lib/modules/$(uname -r)/build/.config"; do
        if [[ -r "$candidate" ]]; then
            kernel_config_file="$candidate"
            break
        fi
    done
fi

kernel_config_value() {
    local key="$1"
    if [[ -z "$kernel_config_file" ]]; then
        return 1
    fi
    if [[ "$kernel_config_file" == *.gz ]]; then
        zcat "$kernel_config_file" 2>/dev/null | grep -m1 -E "^$key=" || true
    else
        grep -m1 -E "^$key=" "$kernel_config_file" 2>/dev/null || true
    fi
}

has_dotnet_10() {
    command -v dotnet >/dev/null 2>&1 &&
        dotnet --list-sdks 2>/dev/null | grep -Eq '^10\.'
}

lxc_apt_candidate() {
    apt-cache policy lxc 2>/dev/null | awk '$1 == "Candidate:" { print $2; exit }'
}

lxc_candidate_matches_baseline() {
    local candidate="$1"
    [[ -n "$candidate" && "$candidate" != "(none)" ]] || return 1
    # Ubuntu package versions may include an epoch (for example, 1:6.0.6-1ubuntu1).
    # Compare the upstream LXC version, not the distribution packaging revision.
    local upstream_version="${candidate#*:}"
    [[ "$upstream_version" == "$EXPECTED_LXC_VERSION" || "$upstream_version" == "$EXPECTED_LXC_VERSION"-* ]]
}

check_environment() {
    echo "========== PLATFORM =========="
    if is_wsl; then
        pass "WSL kernel detected: $(uname -r)"
    else
        block "WSL2 was not detected. Run this script inside a WSL2 Ubuntu distribution."
    fi

    read_os_release
    if [[ "${ID:-}" == "ubuntu" ]]; then
        pass "Ubuntu detected: ${PRETTY_NAME:-Ubuntu}"
    else
        block "Ubuntu is required for this experimental provisioning path (detected: ${PRETTY_NAME:-unknown})."
    fi

    if [[ "$(uname -m)" == "x86_64" ]]; then
        pass "x86-64 architecture detected."
    else
        block "The current Android image baseline targets x86-64 (detected: $(uname -m))."
    fi

    if [[ "$(ps -p 1 -o comm= 2>/dev/null | tr -d '[:space:]')" == "systemd" ]]; then
        pass "systemd is PID 1."
    else
        block "systemd is not PID 1. Enable systemd in /etc/wsl.conf, then run 'wsl --shutdown' from Windows."
    fi

    echo
    echo "========== KERNEL CAPABILITIES =========="
    if [[ "$kernel_config_file" ]]; then
        pass "Kernel config readable: $kernel_config_file"
        for key in CONFIG_ANDROID_BINDER_IPC CONFIG_ANDROID_BINDERFS CONFIG_SECURITY_APPARMOR; do
            value="$(kernel_config_value "$key")"
            if [[ "$value" == "$key=y" ]]; then
                pass "$key is enabled."
            elif [[ -n "$value" ]]; then
                block "$key is not enabled ($value). A compatible custom WSL2 kernel is required."
            else
                block "$key was not found in $kernel_config_file."
            fi
        done
    else
        warn "Kernel config is not readable. Binder/AppArmor kernel options cannot be confirmed from this script."
    fi

    if [[ -r /sys/module/apparmor/parameters/enabled ]] &&
        grep -qi '^Y' /sys/module/apparmor/parameters/enabled; then
        pass "AppArmor is enabled by the running kernel."
    else
        block "The running kernel does not report AppArmor enabled."
    fi

    if [[ "$(stat -fc '%T' /sys/fs/cgroup 2>/dev/null || true)" == "cgroup2fs" ]]; then
        pass "Unified cgroup v2 is mounted."
    else
        block "Unified cgroup v2 is not mounted at /sys/fs/cgroup."
    fi

    if [[ -S /mnt/wslg/runtime-dir/wayland-0 ]]; then
        pass "WSLg Wayland socket detected."
    elif [[ -n "${XDG_RUNTIME_DIR:-}" && -n "${WAYLAND_DISPLAY:-}" && -S "$XDG_RUNTIME_DIR/$WAYLAND_DISPLAY" ]]; then
        pass "Wayland socket detected: $XDG_RUNTIME_DIR/$WAYLAND_DISPLAY"
    else
        warn "No WSLg Wayland socket detected in this session. Desktop display needs WSLg."
    fi
}

REQUIRED_PACKAGES=(
    apparmor
    ca-certificates
    curl
    e2fsprogs
    git
    libfontconfig1
    libice6
    libsm6
    libx11-6
    python3
    uidmap
    util-linux
)

check_packages() {
    echo
    echo "========== UBUNTU PACKAGES =========="
    local package
    for package in "${REQUIRED_PACKAGES[@]}"; do
        if dpkg-query -W -f='${db:Status-Status}' "$package" 2>/dev/null | grep -qx 'installed'; then
            pass "Package installed: $package"
        else
            need "Package missing: $package"
        fi
    done
}

check_runtime_tools() {
    echo
    echo "========== RUNTIME TOOL VERSIONS =========="
    if command -v lxc-start >/dev/null 2>&1; then
        local version
        version="$(lxc-start --version 2>/dev/null || true)"
        if [[ "$version" == "$EXPECTED_LXC_VERSION" ]]; then
            pass "LXC $version matches the recorded runtime baseline."
        else
            block "LXC version is '$version'; this runtime baseline requires exactly $EXPECTED_LXC_VERSION."
        fi
    else
        local candidate
        candidate="$(lxc_apt_candidate)"
        if lxc_candidate_matches_baseline "$candidate"; then
            need "LXC $EXPECTED_LXC_VERSION is missing; Ubuntu apt candidate $candidate is available. Use --install to install it."
        else
            block "LXC $EXPECTED_LXC_VERSION is missing and the configured Ubuntu apt candidate ('$candidate') does not match the required baseline."
        fi
    fi

    if has_dotnet_10; then
        pass ".NET 10 SDK detected."
    else
        need ".NET 10 SDK is missing. Install it using Microsoft's Ubuntu instructions: https://learn.microsoft.com/dotnet/core/install/linux-ubuntu"
    fi
}

echo "AlgoLassi APK Runner - Ubuntu/WSL2 prerequisite provisioner"
echo "Mode: $MODE"
echo "This script does not edit WSL settings or touch Android runtime data."

if [[ "$MODE" == "install" ]]; then
    read_os_release
    if ! is_wsl || [[ "${ID:-}" != "ubuntu" ]]; then
        echo "Refusing package installation outside Ubuntu on WSL2." >&2
        exit 2
    fi

    echo
    echo "========== INSTALL UBUNTU PACKAGES =========="
    run_root apt-get update

    INSTALLED_LXC_VERSION=""
    if command -v lxc-start >/dev/null 2>&1; then
        INSTALLED_LXC_VERSION="$(lxc-start --version 2>/dev/null || true)"
    fi

    INSTALL_PACKAGES=("${REQUIRED_PACKAGES[@]}")
    if [[ "$INSTALLED_LXC_VERSION" == "$EXPECTED_LXC_VERSION" ]]; then
        echo "Existing LXC $INSTALLED_LXC_VERSION matches the baseline; leaving it unchanged."
    elif [[ -n "$INSTALLED_LXC_VERSION" ]]; then
        echo "Refusing to replace installed LXC $INSTALLED_LXC_VERSION automatically. Remove or reconcile that installation manually, then rerun this script." >&2
        exit 2
    else
        LXC_CANDIDATE="$(lxc_apt_candidate)"
        if ! lxc_candidate_matches_baseline "$LXC_CANDIDATE"; then
            echo "Refusing package installation: the configured Ubuntu apt candidate for lxc ('$LXC_CANDIDATE') does not match the required LXC $EXPECTED_LXC_VERSION baseline." >&2
            echo "Enable the Ubuntu repository that provides the supported LXC package, then review apt-cache policy lxc." >&2
            exit 2
        fi
        INSTALL_PACKAGES+=("lxc=$LXC_CANDIDATE")
        echo "Pinned LXC package candidate: $LXC_CANDIDATE (upstream LXC $EXPECTED_LXC_VERSION)"
    fi
    if ! has_dotnet_10 && apt-cache show dotnet-sdk-10.0 >/dev/null 2>&1; then
        INSTALL_PACKAGES+=(dotnet-sdk-10.0)
        echo "A configured apt source provides dotnet-sdk-10.0; it will also be installed."
    fi

    printf '  - %s\n' "${INSTALL_PACKAGES[@]}"
    run_root apt-get install -y --no-install-recommends "${INSTALL_PACKAGES[@]}"
fi

check_environment
check_packages
check_runtime_tools

echo
echo "========== SUMMARY =========="
printf 'Missing items: %s\n' "$NEEDS"
printf 'Blocked checks: %s\n' "$BLOCKERS"
printf 'Warnings: %s\n' "$WARNINGS"

if (( BLOCKERS > 0 )); then
    echo "Host provisioning is blocked. Resolve the kernel/WSL requirements above before continuing."
    exit 2
fi
if (( NEEDS > 0 )); then
    if [[ "$MODE" == "check" ]]; then
        echo "Prerequisites are incomplete. Review the [NEEDS] items; use --install to install the listed Ubuntu packages."
    else
        echo "Prerequisites are still incomplete. .NET 10 may need to be installed separately."
    fi
    exit 2
fi

echo "Ubuntu userspace prerequisites are present. LXC configuration and Android images are still separate provisioning steps.";
