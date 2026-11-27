#!/usr/bin/env bash
# Read-only capture of the WSL kernel build inputs used by this APK Runner host.
# No files are changed, no mounts are created, and no services are restarted.
set -Eeuo pipefail

KERNEL_SOURCE="${APK_RUNNER_KERNEL_SOURCE:-$HOME/src/WSL2-Linux-Kernel-APKRunner}"

section() {
    printf '\n========== %s ==========\n' "$1"
}

report_file() {
    local label="$1"
    local path="$2"
    if [[ -f "$path" ]]; then
        local name bytes digest
        name="$(basename "$path")"
        bytes="$(stat -c '%s' "$path" 2>/dev/null || printf 'unknown')"
        digest="$(sha256sum "$path" | awk '{print $1}')"
        printf '[FOUND] %s: %s | bytes=%s | sha256=%s\n' "$label" "$name" "$bytes" "$digest"
    else
        printf '[MISSING] %s\n' "$label"
    fi
}

section "ACTIVE WSL KERNEL"
printf 'Kernel release: %s\n' "$(uname -r)"
printf 'Architecture: %s\n' "$(uname -m)"
printf 'Kernel build: %s\n' "$(cat /proc/version 2>/dev/null || printf 'unavailable')"

ACTIVE_CONFIG=""
if [[ -r /proc/config.gz ]] && command -v zcat >/dev/null 2>&1; then
    ACTIVE_CONFIG="/proc/config.gz"
elif [[ -r "/boot/config-$(uname -r)" ]]; then
    ACTIVE_CONFIG="/boot/config-$(uname -r)"
fi

if [[ -n "$ACTIVE_CONFIG" ]]; then
    printf 'Active kernel config: %s\n' "$ACTIVE_CONFIG"
    for key in \
        CONFIG_ANDROID_BINDER_IPC \
        CONFIG_ANDROID_BINDERFS \
        CONFIG_SECURITY \
        CONFIG_SECURITYFS \
        CONFIG_SECURITY_APPARMOR \
        CONFIG_LSM \
        CONFIG_IKCONFIG_PROC; do
        if [[ "$ACTIVE_CONFIG" == *.gz ]]; then
            value="$(zcat "$ACTIVE_CONFIG" 2>/dev/null | grep -E "^($key=|# $key is not set)" | head -n 1 || true)"
        else
            value="$(grep -E "^($key=|# $key is not set)" "$ACTIVE_CONFIG" | head -n 1 || true)"
        fi
        printf '  %s\n' "${value:-$key=<not present>}"
    done
else
    printf '[WARN] Active kernel config is not exposed through /proc/config.gz or /boot.\n'
fi

if [[ -r /sys/module/apparmor/parameters/enabled ]]; then
    printf 'AppArmor enabled: %s\n' "$(cat /sys/module/apparmor/parameters/enabled)"
else
    printf 'AppArmor enabled: unavailable (/sys/module/apparmor not found)\n'
fi
if grep -q '^binder_linux ' /proc/modules 2>/dev/null; then
    printf 'binder_linux module: loaded\n'
elif [[ -d /dev/binderfs ]]; then
    printf 'binder_linux module: not listed in /proc/modules; BinderFS path exists (built-in/module state needs config review)\n'
else
    printf 'binder_linux module: not listed and /dev/binderfs is absent\n'
fi
if command -v lxc-start >/dev/null 2>&1; then
    printf 'LXC version: %s\n' "$(lxc-start --version 2>/dev/null || printf 'unknown')"
else
    printf 'LXC version: not installed\n'
fi

section "KERNEL SOURCE CHECKOUT"
if [[ -d "$KERNEL_SOURCE/.git" ]] && git -C "$KERNEL_SOURCE" rev-parse --is-inside-work-tree >/dev/null 2>&1; then
    printf 'Source directory: found (path intentionally not printed)\n'
    printf 'Git commit: %s\n' "$(git -C "$KERNEL_SOURCE" rev-parse HEAD)"
    printf 'Git description: %s\n' "$(git -C "$KERNEL_SOURCE" describe --tags --always --dirty 2>/dev/null || printf 'unavailable')"
    printf 'Git branch: %s\n' "$(git -C "$KERNEL_SOURCE" branch --show-current 2>/dev/null || printf 'detached')"
    changed="$(git -C "$KERNEL_SOURCE" status --porcelain 2>/dev/null | wc -l | tr -d '[:space:]')"
    printf 'Working tree changed/untracked entries: %s\n' "${changed:-unknown}"
    report_file "Build .config" "$KERNEL_SOURCE/.config"
    report_file "Microsoft base config" "$KERNEL_SOURCE/Microsoft/config-wsl"
    report_file "WSL kernel Makefile" "$KERNEL_SOURCE/Makefile"
else
    printf '[MISSING] Kernel source checkout: %s\n' "$KERNEL_SOURCE"
    printf 'Set APK_RUNNER_KERNEL_SOURCE to the source checkout used to build the active kernel.\n'
fi

section "WINDOWS .WslCONFIG KERNEL INPUTS"
if command -v powershell.exe >/dev/null 2>&1 && command -v wslpath >/dev/null 2>&1; then
    # Read only the two WSL2 kernel path settings; do not print unrelated settings.
    ps_script='$p=Join-Path $env:USERPROFILE ".wslconfig"; $section=""; if(Test-Path -LiteralPath $p){ foreach($line in Get-Content -LiteralPath $p){ $t=$line.Trim(); if($t -match "^\[(.+)\]$"){ $section=$Matches[1]; continue }; if($section -ieq "wsl2" -and $t -match "^(kernel|kernelModules)\s*=\s*(.+)$"){ "$($Matches[1])=$($Matches[2].Trim())" } } }'
    config_entries="$(powershell.exe -NoProfile -NonInteractive -Command "$ps_script" 2>/dev/null | tr -d '\r' || true)"
    if [[ -z "$config_entries" ]]; then
        printf '[WARN] .wslconfig could not be read or contains no kernel/kernelModules entries.\n'
    else
        for key in kernel kernelModules; do
            win_path="$(printf '%s\n' "$config_entries" | awk -F= -v wanted="$key" 'tolower($1)==tolower(wanted){sub(/^[^=]*=/,""); print; exit}')"
            if [[ -z "$win_path" ]]; then
                printf '[INFO] .wslconfig %s: not configured\n' "$key"
                continue
            fi
            # WSL config examples escape Windows path separators as doubled backslashes.
            normalized_path="$(printf '%s' "$win_path" | sed -E 's#\\+#/#g')"
            unix_path="$(wslpath -u "$normalized_path" 2>/dev/null || true)"
            if [[ -n "$unix_path" ]]; then
                report_file ".wslconfig $key" "$unix_path"
            else
                printf '[WARN] .wslconfig %s is set, but its path could not be translated.\n' "$key"
            fi
        done
    fi
else
    printf '[WARN] powershell.exe or wslpath is unavailable; .wslconfig paths were not inspected.\n'
fi

section "READ-ONLY SUMMARY"
printf 'This collector did not modify the kernel, modules VHDX, .wslconfig, WSL settings, LXC, or Android runtime data.\n'
printf 'Review the output before sharing it; hashes and versions are safe to compare, but local filesystem paths are deliberately omitted.\n'
