# AlgoLassi APK Runner

A Linux desktop APK launcher with a native Waydroid backend and an experimental Windows + WSL2 backend.

> **Status: interactive Android 13 proof of concept validated on one Windows 11 + WSL2 + WSLg development machine. Experimental WSL2 bootstrap scripts are checked in, but this is not yet a portable release and has not been validated on a clean machine.**

## Latest runtime proof of concept

The reproducibility work is on [feature/wsl2-reproducible-bootstrap](https://github.com/greatPHPer/AlgoLassiAPKRunner/tree/feature/wsl2-reproducible-bootstrap). On 2026-11-26, a Waydroid-derived LineageOS Android 13 x86-64 userspace booted in LXC inside WSL2, reached sys.boot_completed=1, and displayed an interactive Wayland desktop through WSLg. On 2026-11-27, the repository's start-runtime.sh completed a fresh host preparation, filesystem assembly, Android cold start, and WSLg window readiness check with exit code 0. The collected baseline records waydroid.open_windows=1, keyboard/pointer input, F-Droid installed in persistent Android data, and ANGLE with SwiftShader software rendering.

See [WSLg Android runtime proof of concept](docs/development/wslg-android-runtime-poc.md), [WSL2 reproducibility baseline](docs/development/wsl2-reproducibility-baseline.md), and [experimental WSL2 runtime bootstrap](docs/development/wsl2-runtime-bootstrap.md).

## Experimental WSL2 bootstrap

From the repository root inside an interactive WSLg Ubuntu session, after Android images, the custom WSL2 kernel, LXC and .NET 10 SDK have been provisioned:

~~~bash
bash scripts/wsl2/start-runtime.sh
~~~

This prepares BinderFS/SecurityFS/AppArmor, assembles system OverlayFS, mounts vendor read-only, binds persistent Android data, starts Android and requests the Waydroid desktop window.

Stop Android while retaining mounts:

~~~bash
bash scripts/wsl2/stop-runtime.sh
~~~

Release mounts after Android has stopped:

~~~bash
bash scripts/wsl2/unmount-runtime.sh
~~~

The scripts do not download/redistribute Android images, build/install the custom WSL kernel, or install LXC. A parameterized LXC template and preview renderer are included, but they do not replace an existing machine config automatically. Images and writable Android data stay outside Git. Image provenance and license review are pending. The scripts are experimental and validated only against the development machine.

### First-time host checks

From Windows PowerShell 5.1, run the read-only host report:

~~~powershell
.\scripts\windows\Test-WslHost.ps1
~~~

Then, inside the target Ubuntu WSL2 distribution, run the read-only prerequisite report:

~~~bash
bash scripts/wsl2/provision-ubuntu.sh
~~~

Capture the currently working custom kernel and its source/build inputs before attempting a new-machine kernel build:

~~~bash
bash scripts/wsl2/collect-kernel-baseline.sh
~~~

This read-only report fingerprints the active kernel config, kernel source Git revision, and the kernel/modules files referenced by Windows `.wslconfig`. It deliberately omits local absolute paths and does not change WSL or Android state.

After reviewing the report, optionally install the supported Ubuntu packages:

~~~bash
bash scripts/wsl2/provision-ubuntu.sh --install
~~~

The install mode uses apt and sudo for base tools and installs the configured Ubuntu LXC candidate only when its upstream version matches the pinned 6.0.6 development baseline. It refuses to replace a different LXC version automatically. It does not edit Windows/WSL settings, replace the kernel, generate an LXC config, download Android images, or start/stop the Android container. .NET 10 is installed only when an apt source already configured on the distribution provides `dotnet-sdk-10.0`; otherwise follow the official Microsoft installation instructions. These first-pass checks are not yet a clean-machine compatibility certification.

### Parameterized LXC configuration preview

The WSL2 configuration template is based on the captured working container directives. Preview it without changing the current LXC config:

~~~bash
python3 scripts/wsl2/render-lxc-config.py \
  --container-name apkrunner-android \
  --runtime-root "$HOME/apkrunner-runtime" \
  --wslg-runtime-dir /mnt/wslg/runtime-dir \
  --output /tmp/apkrunner-android.config
~~~

The renderer is preview-only by default and never overwrites an existing file. Compare its output with the current LXC config while ignoring comments and blank lines:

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

Review the generated content before creating any config for a new container. The template includes the capabilities and device access from the known-good development setup; it is a WSL2-specific compatibility baseline, not a generic least-privilege LXC profile.


### Per-machine runtime settings

Copy the tracked template and edit the image paths for your WSL distribution:

~~~bash
cp .env.example .env
nano .env
~~~

`start-runtime.sh` loads the repository-root `.env` file automatically. The real `.env` is ignored by Git, so machine-specific paths and choices are not committed. You can point `APK_RUNNER_VENDOR_IMAGE` at a PR #92-enabled vendor image and optionally set `APK_RUNNER_RESIZE_INTERVAL_MS=500`. The resize option is validated against the selected `hwcomposer.waydroid.so`; it fails early if that binary does not include the PR #92 property. On first boot with a fresh Android `/data`, startup persists the setting and restarts Android once so HWC reads it. Subsequent starts reuse the persisted value without an extra restart. Leave the variable unset for vendor images that do not implement the property.

Environment variables remain available for one-off overrides when no repository `.env` file is present. The `.env` file is a trusted, shell-compatible local configuration file.

### App-only desktop mode (experimental)

The generic `start-runtime.sh` command still defaults to the full Android UI for manual runtime diagnostics. The APK Runner desktop button uses `start-apk-runner-session.sh`, which now performs a quiet bootstrap, enables Waydroid's persistent multi-window property, clears any stale full-desktop launcher request, and restarts directly into app-only mode without intentionally opening the Android launcher window.

To configure app-only mode manually, first enable Waydroid's persistent multi-window property while Android is running:

~~~bash
bash scripts/wsl2/configure-window-mode.sh app-only
~~~

Then restart Android without requesting the Android launcher:

~~~bash
bash scripts/wsl2/stop-runtime.sh
APK_RUNNER_DESKTOP_MODE=app-only bash scripts/wsl2/start-runtime.sh
~~~

Launch an already-installed app by its Android package name:

~~~bash
bash scripts/wsl2/launch-apk.sh org.fdroid.fdroid
~~~

The F-Droid package above is the existing development-machine test app. The launch helper resolves the package's MAIN/LAUNCHER activity, sets Waydroid's active-package property, applies the same global immersive policy as Waydroid's own app manager, launches the activity, and waits for the app window to register. App-only mode is experimental until this exact workflow is validated on the current WSLg/LXC image. The Android runtime remains running in the background; only the full Android launcher window is suppressed.

Return to the full Android UI:

~~~bash
bash scripts/wsl2/configure-window-mode.sh full-ui
bash scripts/wsl2/stop-runtime.sh
bash scripts/wsl2/start-runtime.sh
~~~

Changing the persistent property does not restart the live container. The stop/start is required to let the compositor adopt the selected window mode. The scripts do not uninstall apps or erase Android data.

## Native Linux desktop backend (experimental)

On a native Linux desktop, APK Runner integrates with an existing **Waydroid** installation. Waydroid owns the LXC container, Android images, Binder devices, host graphics integration and Wayland session. APK Runner provides the desktop APK picker, package detection, install and launch workflow.

The first target is x86-64 Linux running a Wayland desktop. Ubuntu is the initial test target; this source branch has not yet been validated on a separate native Linux machine. Do not treat every distribution or desktop compositor as supported until it has passed the native-host test matrix.

1. Install and initialize Waydroid by following the [official installation instructions](https://docs.waydro.id/usage/install-on-desktops). APK Runner does not install Waydroid, download Android images, or reset an existing Waydroid installation.
2. Log in to a Wayland desktop session.
3. Run the read-only host check:

~~~bash
bash scripts/linux/check-host.sh
~~~

4. Launch APK Runner from a terminal so it can obtain sudo authorization for the Waydroid container service:

~~~bash
bash scripts/linux/run-apk-runner.sh
~~~

The launcher asks for sudo authentication before opening the GUI. The app uses `waydroid container start`, the current user's Waydroid session, and the upstream `waydroid app install` / `waydroid app launch` commands. App-only desktop windows are enabled with Waydroid's `persist.waydroid.multi_windows` property. The session is restarted only when that property needs to be enabled.

The native backend does not alter Waydroid's system/vendor images, remove Android data, change kernel modules, or bypass AppArmor. It expects Waydroid to be installed and initialized first. Review the [native Linux backend notes](docs/development/native-linux-waydroid-backend.md) before testing.

## Ubuntu desktop APK picker (experimental)

The repository now contains an early Avalonia desktop control panel for the intended Windows + WSL2 workflow. Windows starts the application inside Ubuntu; WSLg displays the Ubuntu file chooser and APK Runner window. The selected APK is installed into the Android LXC userspace and its launcher activity is opened in an individual desktop window.

Run from the repository checkout in Ubuntu WSL:

~~~bash
bash scripts/wsl2/run-apk-runner.sh
~~~

From Windows PowerShell, the development-machine convenience wrapper is:

~~~powershell
.\scripts\windows\Start-APKRunner.ps1
~~~

The wrapper uses the current development defaults (Ubuntu-D and /mnt/d/AlgoLassiAPKRunner/AlgoLassiAPKRunner). It requests sudo authorization in the terminal before opening the GUI. Keep the terminal open while using the application.

The first UI pass supports one ordinary APK at a time, package-name detection from text/binary Android manifests, streaming installation through Android Package Manager, and launching the package's MAIN/LAUNCHER activity. Split APK bundles and app bundles are not supported. The UI and file picker still require an actual WSLg test on the development machine.

See the [Ubuntu desktop launcher notes](docs/development/ubuntu-desktop-launcher.md). This is an experimental source feature, not yet a portable release.

## Product goal

1. Launch APK Runner.
2. Choose an APK.
3. Prepare or start the Android userspace runtime.
4. Install the APK and launch its Android activity in a desktop window.

## Architecture

**No guest virtual machine and no separate Android kernel.** APK Runner uses the Linux host kernel and a containerized Android userspace. Waydroid is a feasibility reference; the long-term goal is an APK Runner-owned bootstrapper, lifecycle manager, APK workflow and portable package.

## Host preflight and runtime CLI

Build and inspect:

~~~bash
dotnet build AlgoLassiAPKRunner.sln -c Release
dotnet run --project src/APKRunner.HostProbe/APKRunner.HostProbe.csproj -c Release
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- doctor
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- prepare-host
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- status
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- start
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- stop
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- logs --lines 100
~~~

prepare-host is explicit and privileged. It mounts BinderFS and SecurityFS when missing, sets Binder device permissions, checks AppArmor support and starts the AppArmor service. It never disables AppArmor or starts Android.

## Build and test

Run the offline LXC configuration helper tests:

~~~bash
python3 -m unittest discover -s tests/wsl2 -v
~~~

Then run the .NET build and test suite:

~~~bash
dotnet restore AlgoLassiAPKRunner.sln
dotnet build AlgoLassiAPKRunner.sln -c Release --no-restore
dotnet test AlgoLassiAPKRunner.sln -c Release --no-build
~~~

## Portability limitations

Current scripts automate the proven development-machine assembly path only. A clean WSL distribution still requires kernel, LXC, image and LXC configuration provisioning. A second-machine validation remains outstanding. ARM-only APKs, Play Services, DRM-dependent applications and universal compatibility are not promised. ANGLE + SwiftShader is software rendering, not hardware GPU acceleration.

## License

No project license has been selected yet. Do not assume that this repository or future binaries may be redistributed under an open-source license until one is explicitly chosen.
