# WSLg Android runtime proof of concept

**Status: interactive lab proof of concept demonstrated on 2026-11-26.** This is development evidence, not yet a reproducible APK Runner installation or a supported end-user configuration.

## What was demonstrated

A Waydroid-derived Android 13 x86-64 userspace was booted in an LXC container inside WSL2 and displayed through the WSLg Wayland session. The user confirmed that the Android desktop window was interactive and that pressing Back navigated from Settings to the Android home screen.

Observed runtime checks included:

- Android reported `sys.boot_completed=1`.
- Binder service managers, Zygote, SurfaceFlinger, sensor service, Activity Manager, and Window Manager were running or discoverable.
- The Waydroid hardware composer connected to the Wayland socket.
- The composer registered a Waydroid window (`waydroid.active_apps=Waydroid`, `waydroid.open_windows=1`).
- Android input recognized the Wayland keyboard, pointer, touch, and tablet FIFO devices.
- The graphics stack reported ANGLE with SwiftShader Vulkan rendering.

The interactive session was validated manually. It does not yet prove native Linux support, GPU acceleration, separate per-APK windows, or reliable cold-boot provisioning.

## Development environment used

The tested lab included:

- Windows 11 with WSL2 and an Ubuntu development distribution.
- WSLg and its Wayland socket.
- A custom WSL2 kernel with Binder IPC and BinderFS support enabled.
- Linux cgroup v2 and AppArmor on the WSL host.
- LXC 6.x.
- A Waydroid-derived LineageOS Android 13 x86-64 system/vendor image pair.
- ANGLE and SwiftShader for software GLES/Vulkan rendering.

These are observations about one development machine, not a minimum supported platform specification.

## Important input-device initialization finding

The Waydroid hardware-composer service was running as Android UID/GID 1000. The container's `/dev` was a root-owned tmpfs with mode `0755`, and `/dev/input` did not exist initially.

The Waydroid composer creates `/dev/input` and its FIFO endpoints during Wayland initialization. A non-root composer process cannot create that subdirectory beneath a root-owned, non-writable `/dev`. This initially produced repeated `Failed to open pipe to InputFlinger` errors.

Creating the directory and FIFO endpoints as UID/GID 1000 allowed Android EventHub to discover all four devices. EventHub subsequently held open descriptors for:

- `/dev/input/wl_touch_events`
- `/dev/input/wl_keyboard_events`
- `/dev/input/wl_pointer_events`
- `/dev/input/wl_tablet_events`

This resolved keyboard/pointer/touch input for the interactive session.

### Planned cold-boot fix

The development container should provide a dedicated small tmpfs mounted at `/dev/input`, owned by UID/GID 1000, before Android services start. The Waydroid composer can then create its FIFO entries at startup without making the rest of `/dev` writable.

That LXC mount change still needs a cold-stop/cold-start validation. Do not mark unattended input initialization as complete until that test passes.

## What this does not establish

- A turnkey install from a GitHub clone.
- An APK Runner-owned runtime manager or desktop UI.
- Reproducible Android image download/provisioning.
- Native Linux desktop support outside WSLg.
- Hardware GPU acceleration; this test used SwiftShader.
- Independent Wayland windows for individual Android applications.
- Compatibility with arbitrary APK ABIs, Play Services, DRM, or Play Integrity.
- A stable public support matrix.

## Next engineering steps

1. Make `/dev/input` initialization automatic and validate a cold Android boot.
2. Capture the successful container and host setup as versioned, parameterized development scripts.
3. Add runtime manifest and image checksum verification.
4. Implement an APK Runner-owned LXC lifecycle controller with readiness checks and diagnostic logs.
5. Validate APK installation, activity resolution, and launch.
6. Test the native Linux Wayland path on a physical Linux host before advertising Linux desktop support.

Keep Android images, writable user data, APKs, host credentials, and machine-specific configuration out of source control. Record image provenance and upstream license obligations before redistribution.
