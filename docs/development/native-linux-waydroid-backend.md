# Native Linux backend: Waydroid integration

## Scope

The native Linux backend reuses an existing Waydroid installation rather than reproducing Waydroid's host setup. Waydroid owns the LXC container, Android system/vendor images, Binder integration, graphics devices, and user-session bridge. APK Runner owns the desktop picker, package-name inspection, and install/launch workflow.

This is deliberately separate from the WSL2 backend. The WSL2 scripts retain the project's custom Android image assembly and WSLg-specific LXC configuration. A native Linux machine must not run those scripts.

## Initial compatibility target

- Linux x86-64 desktop.
- A logged-in Wayland session with a working user D-Bus.
- An installed and initialized Waydroid package.
- A functional Waydroid container and Android userspace.
- .NET 10 runtime for the published framework-dependent desktop assembly.

Ubuntu 24.04 LTS is the first planned test target. This branch has not yet passed an end-to-end test on a separate native Linux host. Other distributions and compositors are candidates, not supported targets.

## Setup and use

1. Install and initialize Waydroid using the official instructions: https://docs.waydro.id/usage/install-on-desktops
2. Log in to the normal desktop account using Wayland. Do not run the desktop UI as root.
3. From the extracted APK Runner directory, run the read-only preflight:

   `bash scripts/linux/check-host.sh`

4. Start APK Runner from a terminal:

   `bash scripts/linux/run-apk-runner.sh`

5. In the UI, choose an ordinary APK and select Install & Launch.

The launcher requests sudo authentication before the UI starts. The UI invokes the native scripts as the normal user. Only Waydroid container start/stop requires sudo; the graphical session and APK install/launch remain in the user's session.

## Runtime behavior

- Start: starts the Waydroid container if it is stopped, starts the user's Waydroid session, enables `persist.waydroid.multi_windows=true` when needed, and waits for the session to report RUNNING.
- Status: reads `waydroid status` and the multi-window property.
- Install: invokes `waydroid app install <apk-path>`.
- Launch: invokes `waydroid app launch <package-name>`.
- Stop: stops the user session and container. It does not delete Android images or persistent data.

When a `waydroid-session.service` user unit is available, the helper uses it. Otherwise it starts `waydroid session start` in the user's graphical session and records output under `$XDG_STATE_HOME/algolassi-apk-runner` (or `~/.local/state/algolassi-apk-runner`).

## Safety boundaries

- The preflight is read-only.
- APK Runner does not run `waydroid init`, reinitialize an installation, download system/vendor images, or remove Waydroid data.
- APK Runner does not load kernel modules, create Binder nodes, change device permissions, or disable AppArmor.
- Do not run APK Runner as root; Waydroid's graphical session must run as the logged-in desktop user.
- Only ordinary `.apk` files are supported. Split APK bundles and `.aab` files are not supported.
- Container isolation is not equivalent to a virtual machine. Do not install untrusted APKs unless you understand the host integration and permissions.

## Validation still required

Before calling native Linux supported or publishing a native Linux download, validate on a clean Ubuntu 24.04 x86-64 Wayland machine:

1. Run the preflight from GNOME Wayland and capture the output.
2. Start the container and Waydroid session from APK Runner.
3. Confirm that multi-window mode persists across session restart.
4. Install a known x86-64 APK, launch it, and verify keyboard/mouse input and window close/restore behavior.
5. Stop the runtime and confirm Android data remains intact.
6. Reboot and repeat start/status/install/launch/stop.
7. Test at least one non-GNOME Wayland compositor before broadening the support statement.

The CI shell tests verify command routing and script syntax only. They do not boot Android or certify the GPU/compositor combination.
