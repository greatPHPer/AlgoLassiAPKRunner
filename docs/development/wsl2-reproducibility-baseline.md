# WSL2 reproducibility baseline

**Status: interactive Android 13 proof of concept and automated cold start verified on one Windows 11 + WSL2 development machine (2026-11-27). Not yet a portable release.**

This document separates what has actually been demonstrated from the work required to reproduce it on another machine.

## Verified on the development machine

- Windows 11 x64, WSL2, Ubuntu distribution Ubuntu-D, WSLg, and a custom WSL2 kernel.
- Linux kernel Binder IPC and BinderFS support; cgroup v2 and AppArmor.
- LXC 6.0.6, running a Waydroid-derived LineageOS Android 13 x86-64 userspace.
- System and vendor ext4 images kept outside Git; system image presented through OverlayFS with a writable upper layer; vendor image mounted read-only; Android data stored separately.
- Binder context managers, Zygote, SurfaceFlinger, sensor stub service, Android framework and Package Manager reached a working state.
- A cold LXC stop/start reached sys.boot_completed=1 after a persistent init configuration fix.
- WSLg Wayland connection established; Waydroid HWC registered its desktop window; the user confirmed that the Android home screen was visible.
- F-Droid (a multi-ABI APK including x86_64) installed through Android Package Manager and launched successfully; the app displayed content.
- Rendering used ANGLE with SwiftShader Vulkan. This is software rendering, not proof of hardware GPU acceleration.

## Cold-boot fixes established

### 1. Dedicated input tmpfs

The LXC configuration now mounts a small tmpfs at /dev/input, owned by Android UID/GID 1000:

~~~ini
lxc.mount.entry = tmpfs dev/input tmpfs rw,nosuid,nodev,noexec,mode=770,uid=1000,gid=1000,size=1m,create=dir 0 0
~~~

This lets the Waydroid hardware-composer process create FIFO endpoints without making the entire /dev writable.

On the latest cold boot, the composer automatically created the keyboard and pointer FIFOs. The touch and tablet FIFOs were **not** present in that capture; do not claim that all input channels are cold-boot complete yet.

### 2. Avoid init blocking while opening a Wayland FIFO

The init main thread was observed blocked in openat(O_RDONLY | O_CLOEXEC) on /dev/input/wl_pointer_events. The LineageOS system_ext init file contained a keycodes 114 115 116 registration in the bugreport service. Removing that one registration in the system OverlayFS upper layer allowed the next cold boot to complete.

The active upper-layer file is:

~~~text
~/apkrunner-runtime/overlay/system/upper/system/system_ext/etc/init/init.lineage-system_ext.rc
~~~

The original lower image remained read-only and unchanged. The bugreport volume-key chord is disabled in this development overlay. This patch must be represented as a versioned, checksummed runtime patch in the bootstrap implementation, rather than as an undocumented manual edit.

## Development-only host setup

The current environment still depends on machine-specific setup:

- Custom WSL kernel with Binder IPC and BinderFS options enabled.
- BinderFS and securityfs mounts restored after a WSL restart.
- Binder device nodes prepared with permissions suitable for the container's Android services.
- WSLg runtime socket bind-mounted into the Android container.
- Hand-maintained LXC config, capabilities, bind mounts, and tmpfs mounts.
- Android system/vendor images downloaded separately and mounted manually.
- Writable OverlayFS upper/work and Android data directories.

The exact working LXC configuration must be captured and converted into a parameterized template before a second-machine setup can be claimed.

## Reproduce the diagnostic snapshot

From the repository root inside the WSL Ubuntu distribution:

~~~bash
bash scripts/wsl2/collect-runtime-baseline.sh
~~~

The script is read-only. It reports host/kernel capabilities, WSLg session visibility, BinderFS/securityfs mount state, LXC config entries, image file sizes and SHA-256 hashes, OverlayFS locations, Android boot properties, input FIFOs, and installed F-Droid package state.

The report includes machine-specific paths and usernames. Review it before sharing. It does not dump environment variables wholesale, credentials, APK contents, or Android user data.

Optional environment overrides:

~~~bash
APK_RUNNER_LXC_NAME=apkrunner-android \
APK_RUNNER_SYSTEM_IMAGE=/mnt/c/APKRunnerImages/system.img \
APK_RUNNER_VENDOR_IMAGE=/mnt/c/APKRunnerImages/vendor.img \
bash scripts/wsl2/collect-runtime-baseline.sh
~~~

## Portability stages and acceptance criteria

### Stage 1 — Capture a reproducible baseline (current)

- [x] Record successful cold boot and APK install/launch evidence.
- [x] Record the persistent input tmpfs and init-overlay fixes.
- [x] Add a read-only runtime baseline collector.
- [x] Capture the current working machine's complete active LXC directives and image hashes.
- [ ] Pin image provenance, licenses, versions, and checksums in a runtime manifest.

### Stage 2 — Rebuild the WSL2 development environment

- [x] Add first-pass read-only Windows and Ubuntu/WSL2 prerequisite checks, plus opt-in Ubuntu package installation.
- [x] Run the first-pass Windows and Ubuntu checks on the development machine; review found and corrected a Windows WSL-list parsing bug.
- [x] Re-run the corrected Windows preflight and verify the package list on the development machine.
- [x] Add explicit, opt-in host preparation for BinderFS and securityfs (implemented by the prepare-host command).
- [x] Pin the development baseline to LXC 6.0.6 and add an opt-in Ubuntu apt installer that verifies the candidate version and refuses automatic replacement of a different installed version.
- [x] Add a parameterized LXC configuration template and non-overwriting preview renderer.
- [x] Compare the rendered LXC directives with the current development config (same active directives; differences were comments and blank lines only).
- [ ] Validate the rendered config with LXC tooling on a separate test container before enabling automated config writes.
- [ ] Apply the init overlay patch idempotently and verify its source hash.
- [x] Add start, stop, status, logs, and doctor commands.
- [x] Verify automated cold start on the development machine from a stopped container and unmounted filesystems (2026-11-27).
- [x] Add a read-only collector for the active WSL kernel, source revision/config, and configured kernel/modules artifact hashes.
- [ ] Pin the exact custom WSL kernel source revision/config and automate a reproducible kernel + modules VHDX build.
- [ ] Prove a clean WSL distribution can reproduce the runtime from documented inputs.

### Stage 3 — APK Runner-owned runtime and APK workflow

- [x] Add an opt-in Waydroid multi-window property configurator and app-only startup mode (end-to-end WSLg window behavior still needs validation).
- [x] Add an installed-package launcher that resolves MAIN/LAUNCHER activity and invokes it through Android Activity Manager.
- [ ] Validate that an installed APK appears in its own WSLg window with no Android launcher window.
- [ ] Test closing an APK window and opening a second APK independently.
- [ ] Move container lifecycle and readiness checks into maintained project code.
- [ ] Install APKs, query package metadata, resolve launch activities, and launch apps.
- [ ] Capture structured diagnostics and actionable errors.
- [ ] Keep Android user data separate from immutable image files.

### Stage 4 — Native Linux and desktop packaging

- [ ] Validate on a physical x86-64 Linux Wayland host, without WSLg.
- [ ] Verify keyboard, pointer, touch, and tablet behavior where capabilities exist.
- [ ] Validate app window lifecycle and investigate independent per-app windows.
- [ ] Package a relocatable launcher and first-run runtime provisioning.
- [ ] Test moving the application/data directory to another compatible machine.

## Portability claims we must not make yet

- A GitHub clone alone can install and run Android.
- The custom WSL kernel or Android images are bundled with the repository.
- The runtime works on every Linux distribution or Windows machine.
- Hardware GPU acceleration is available.
- Every APK or ARM-only native library is compatible.
- Individual Android apps already open in independent desktop windows.

## Artifact policy

Do not commit Android system/vendor images, kernel images/modules, VHDX files, writable Android data, user APKs, logs containing personal data, or machine-specific credentials. Store image URLs, licenses, versions, and checksums in a manifest only after the provenance and redistribution rights have been checked.
