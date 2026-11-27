# WSL2 runtime bootstrap (experimental)

**Status: automated cold start validated on one Windows 11 + WSL2 + WSLg development machine on 2026-11-27. Not a portable release or a clean-machine installation claim.**

## What is automated and verified (2026-11-27)

The complete `scripts/wsl2/start-runtime.sh` path was run with the container stopped and the runtime filesystems unmounted. It completed successfully with exit code 0, created a fresh OverlayFS work directory, prepared BinderFS/SecurityFS and AppArmor, mounted the system/vendor images and persistent /data, and reported `sys.boot_completed=1`, `waydroid.active_apps=Waydroid`, and `waydroid.open_windows=1`. The Android desktop appeared for the user. This is a successful repeatable development-machine cold-start test, not a second-machine test.

## What is automated

- Explicit host preparation via the .NET prepare-host command (BinderFS, SecurityFS, Binder permissions, AppArmor).
- Read-only system image mount and OverlayFS assembly with the persistent upper layer. Each new assembly creates a fresh, empty work directory on the same filesystem as the upper layer; prior OverlayFS work directories are retained and never reused or deleted.
- Read-only vendor image mount and bind mount of persistent Android /data.
- Android LXC start and sys.boot_completed readiness check.
- Setting waydroid.active_apps=Waydroid and waiting for waydroid.open_windows to become nonzero.
- Graceful stop and optional unmount without deleting persistent files.

These scripts do not download images, create the custom WSL kernel, or install LXC. A parameterized LXC config template and a non-overwriting preview renderer are provided, but the renderer does not replace an existing machine config.

## First-time Ubuntu prerequisite check

From Windows PowerShell, inspect the Windows/WSL installation without changing it:

~~~powershell
.\scripts\windows\Test-WslHost.ps1
~~~

Inside the target Ubuntu WSL2 distribution, run the default read-only check:

~~~bash
bash scripts/wsl2/provision-ubuntu.sh
~~~

To install the listed Ubuntu apt packages after reviewing the report:

~~~bash
bash scripts/wsl2/provision-ubuntu.sh --install
~~~


Before attempting to reproduce the custom kernel, capture the working machine's build inputs (no sudo required):

~~~bash
bash scripts/wsl2/collect-kernel-baseline.sh
~~~

The collector reports the running kernel release and exposed config options, the local WSL kernel source commit/tag and tracked config hashes, plus SHA-256/size metadata for the kernel image and modules VHDX referenced by the Windows `.wslconfig`. It does not print local absolute paths, edit `.wslconfig`, rebuild the kernel, or restart WSL. Use this output to pin the exact source revision/config before writing an installer or builder; do not replace the known-good kernel with a newer upstream release without a separate runtime validation.

The package installer uses sudo/apt and is explicitly opt-in. It installs base Ubuntu tools and the configured Ubuntu `lxc` package only when its apt candidate has upstream version 6.0.6, the recorded development baseline. It refuses to replace a different LXC version automatically. It does not modify Windows features, `/etc/wsl.conf`, the running kernel, AppArmor policy, or the LXC config; it does not download Android images or touch Android data. It installs .NET 10 only if a .NET 10 apt package is already available from the distribution's configured package sources. If not, install the SDK using Microsoft's official Ubuntu instructions. Custom-kernel provisioning and LXC configuration remain separate.

## Parameterized LXC configuration

The captured working LXC directives are represented by config/lxc/apkrunner-android.conf.in. Preview the generated config with paths for the current WSL distribution:

~~~bash
python3 scripts/wsl2/render-lxc-config.py \
  --container-name apkrunner-android \
  --runtime-root "$HOME/apkrunner-runtime" \
  --wslg-runtime-dir /mnt/wslg/runtime-dir \
  --output /tmp/apkrunner-android.config
~~~

The renderer defaults to preview mode. It refuses to overwrite an existing destination, and --write must be supplied explicitly to create a new file. To compare its output with the current config while ignoring comments and blank lines (but preserving directive order and duplicates), use:

~~~bash
RENDERED="/tmp/apkrunner-lxc-config-preview-$$"
python3 scripts/wsl2/render-lxc-config.py \
  --container-name apkrunner-android \
  --runtime-root "$HOME/apkrunner-runtime" \
  --wslg-runtime-dir /mnt/wslg/runtime-dir \
  --output "$RENDERED" --write
python3 scripts/wsl2/compare-lxc-config.py \
  "$RENDERED" /var/lib/lxc/apkrunner-android/config
~~~

For a new LXC container, after reviewing the generated content, an administrator can create the target config with:

~~~bash
sudo python3 scripts/wsl2/render-lxc-config.py \
  --container-name apkrunner-android \
  --runtime-root "$HOME/apkrunner-runtime" \
  --wslg-runtime-dir /mnt/wslg/runtime-dir \
  --write
~~~

Do not run the write command over the existing development config. If a config already exists and differs from the template output, the renderer stops and asks for manual review. The template preserves the known-good development container's capabilities, cgroup device allowlist, Binder mounts, input tmpfs, and WSLg bind. Because it retains broad capabilities including sys_admin and net_admin, treat it as a compatibility baseline for the recorded WSL2 environment, not as a least-privilege profile or a general-purpose Linux configuration. The referenced /etc/lxc/default.conf is supplied by the LXC package and must exist on the target host.

## App-only APK window mode (experimental)

Waydroid exposes `persist.waydroid.multi_windows` to enable integration of Android app surfaces as separate desktop windows. The property is persistent and its display effect takes effect after restarting the Android session/container. APK Runner has an opt-in path that preserves full-UI mode as the default:

~~~bash
# Run while Android is boot-complete and RUNNING.
bash scripts/wsl2/configure-window-mode.sh app-only

# Restart the container; this retains the mounted filesystems and persistent /data.
bash scripts/wsl2/stop-runtime.sh
APK_RUNNER_DESKTOP_MODE=app-only bash scripts/wsl2/start-runtime.sh

# Launch the development test package.
bash scripts/wsl2/launch-apk.sh org.fdroid.fdroid
~~~

The launcher verifies that the package is installed, resolves its MAIN/LAUNCHER activity, sets `waydroid.active_apps`, launches the activity, applies `immersive.full=*` in Android's global policy setting, and waits for the Wayland window count. This is an experimental integration path and has not yet been validated end-to-end on this custom LXC/WSLg image. If the app window does not appear, collect the LXC log, Android logcat, `waydroid.open_windows`, and composer properties before changing any rendering options.

To return to the full Android UI, run `bash scripts/wsl2/configure-window-mode.sh full-ui` while Android is running, then stop and start with the default mode. The configuration script never restarts the container automatically.

The Android framework/container still runs in the background. App-only mode is intended to hide the full Android launcher interface, not to run APKs without Android services.

## Development-machine requirements

Windows 11 x64, WSL2, WSLg, Ubuntu with systemd, custom WSL2 kernel with Binder IPC/BinderFS, cgroup v2, AppArmor, LXC 6.0.6, .NET 10 SDK, and the Waydroid-derived LineageOS 20 / Android 13 x86-64 system/vendor images.

This is one known-good development configuration, not a general support specification.

## Image inputs

Defaults:

~~~bash
/mnt/c/APKRunnerImages/system.img
/mnt/c/APKRunnerImages/vendor.img
~~~

Override with APK_RUNNER_SYSTEM_IMAGE and APK_RUNNER_VENDOR_IMAGE. Image checksums and observed build metadata are in config/runtime-manifest.example.json. The manifest does not establish image provenance or redistribution rights. The original download URL and complete license review remain pending. Images are intentionally excluded from Git.

## Run

From the repository root inside an interactive WSLg Ubuntu session:

~~~bash
bash scripts/wsl2/start-runtime.sh
~~~

The script verifies the WSLg socket and LXC bind entry, prepares the host, assembles filesystems, starts Android, sets waydroid.active_apps=Waydroid, and waits for waydroid.open_windows.

Stop while retaining mounts:

~~~bash
bash scripts/wsl2/stop-runtime.sh
~~~

Release mounts after Android is stopped:

~~~bash
bash scripts/wsl2/unmount-runtime.sh
~~~

Unmounting releases mountpoints only. It does not delete images, OverlayFS upper/work directories, or Android data.

Useful diagnostics:

~~~bash
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- doctor
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- status
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- logs --lines 150
bash scripts/wsl2/collect-runtime-baseline.sh
~~~

## Runtime directory

~~~text
~/apkrunner-runtime/
├── mounts/system-lower/       # read-only loop mount of system.img
├── rootfs/                    # merged OverlayFS and LXC rootfs
├── overlay/system/
│   ├── upper/                 # persistent system changes and keychord patch
│   └── work-runtime/
│       └── session.*         # fresh workdir per assembly; retained, never reused
└── data/                      # persistent Android /data
~~~

Each assembly allocates a new empty `work-runtime/session.*` directory for OverlayFS. OverlayFS creates internal bookkeeping entries beneath the supplied work directory, so a previously used directory is never reused. Existing historical work-* and recovery directories are not deleted or modified.

All four expected mounts already active: validate and reuse. Partial mount state: stop and request manual inspection instead of guessing. Assembly failure: attempt to unmount only mounts created by that script invocation.

After WSL shutdown, active mounts are gone but image files, overlay data and Android /data remain. Run start-runtime.sh in a new WSLg session.

## Remaining work and limits

- Offline regression tests have been added for preview-only rendering, explicit writes, no-overwrite behavior, idempotence, validation, and semantic comparison; run them with `python3 -m unittest discover -s tests/wsl2 -v`.

- Not tested on a clean WSL distribution or another computer.
- Kernel build/install and LXC installation are not automated.
- LXC configuration is based on a captured WSL2 template; it still needs comparison with the target host's included default config and is never automatically overwritten.
- Image download URL, exact source commit and license/redistribution terms are pending.
- No independent per-APK desktop windows.
- Current input baseline has keyboard/pointer FIFOs; touch and tablet FIFOs were absent.
- ANGLE + SwiftShader software rendering; hardware GPU acceleration is not claimed.
- The prior Unsupported config key lxc.seccomp warning needs its exact source located; the baseline grep currently finds only lxc.seccomp.profile in the packaged common.conf. Those are not the same key. The AppArmor service and SecurityFS are not necessarily active immediately after a fresh WSL start; start-runtime.sh calls prepare-host to restore them before starting Android.
- APK install, package metadata, activity resolution and launch workflow are not implemented here.

Do not advertise a general portable release until provisioning, configuration templating, image provenance, cold-start automation and second-machine validation are complete.
