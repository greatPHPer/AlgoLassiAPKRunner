# WSL2 Android runtime proof of concept

Status: **Android cold boot and framework startup verified; desktop presentation and input are not yet accepted.**

This document records the current development-machine proof of concept. It is not a supported installation guide and does not imply that the runtime can yet be recreated from a clean checkout.

## Development host

- Windows 11 x64 with WSL2.
- WSL distribution: `Ubuntu-D`.
- Custom WSL2 kernel: `6.18.58.1-microsoft-standard-WSL2+`.
- Kernel Binder IPC and BinderFS support are built in.
- cgroup v2 and AppArmor are enabled.
- WSLg supplies the host Wayland socket.
- LXC 6.0.6 is used to run the Android userspace.

The custom kernel is currently a machine-local prerequisite. The project does not yet build, install, or distribute it.

## Android image baseline

- Waydroid-derived LineageOS Android 13 x86_64 userspace.
- Android SDK/API level 33.
- Separate system and vendor ext4 images.
- The original images are mounted read-only.
- The system root is presented through OverlayFS with a separate writable upper directory.
- Vendor is mounted read-only; Android data is kept separately and writable.
- Image checksums were verified on the development host. The image files are not stored in Git.

The current image fingerprint observed on the development machine:

```text
waydroid/lineage_waydroid_x86_64/waydroid_x86_64:13/TQ3A.230901.001/eng.aleast.20260927.215901:userdebug/test-keys
```

## Verified boot milestones

A cold start of the LXC container reached:

- Binder context managers: `servicemanager`, `hwservicemanager`, and `vndservicemanager` running.
- Waydroid sensor stub HAL running and registered.
- `zygote` and `zygote_secondary` running.
- `surfaceflinger` running.
- `sys.boot_completed=1`.
- Android `sensorservice`, `activity`, and `window` services found.
- Settings activity resolved and brought to the foreground.
- SurfaceFlinger reported ANGLE with SwiftShader Vulkan as its GLES renderer.

The sensor stub is explicitly enabled with `waydroid.stub_sensors_hal=1`. The development image also contains the currently tested software graphics properties:

```properties
ro.hardware.egl=angle
ro.hardware.gralloc=default
ro.hardware.vulkan=pastel
ro.opengles.version=196610
sys.use_memfd=true
waydroid.stub_sensors_hal=1
```

These are development-image settings, not yet generalized host configuration.

## Desktop presentation status

The LXC configuration bind-mounts the WSLg runtime directory at:

```text
/mnt/wslg/runtime-dir  ->  /run/user/1000
```

The Wayland socket is visible in the container at `/run/user/1000/wayland-0`.

The hardware composer service `vendor.hwcomposer-2-1` is running. Setting:

```sh
setprop waydroid.active_apps Waydroid
```

requests the full Android UI window mode, and the Settings activity remains foreground. However, the latest test has **not** confirmed a usable, rendered, interactive Android window on the Windows desktop. The developer reports that Windows shows only a disabled/non-interactive window.

Recent hardware-composer output includes repeated:

```text
Failed to open pipe to InputFlinger: No such file or directory
```

This is recorded as an input-path diagnostic lead. It is not, by itself, proof that the Wayland surface failed to render. The next diagnostic must inspect the Wayland client connection, composer/window creation, Android `/dev/input` FIFO devices, and EventHub readers separately.

Do not mark desktop integration complete until all of the following pass:

1. A visible Android frame is rendered in a Windows desktop window.
2. Keyboard and pointer events reach Android.
3. The display remains stable after opening Settings and a regular APK.
4. The runtime can return to a stopped state and start again without manual repair.

## Current limitations

- Runtime creation still uses manual, machine-specific LXC configuration and mount preparation.
- BinderFS, securityfs, and other ephemeral mounts must be restored after a WSL restart.
- The custom WSL kernel is outside the repository.
- The Android images are outside the repository and are not yet provisioned by APK Runner.
- No project-owned runtime manager starts/stops the container yet.
- APK installation and launch have only been invoked manually through Android tools; the product workflow is not implemented.
- Windows/WSLg is a development environment, not a declared supported production host.

## Next implementation sequence

1. Finish the display and input proof of concept without destabilizing the working Android boot.
2. Capture the complete working LXC configuration and mount topology.
3. Add repeatable WSL2 developer scripts for preflight, mount preparation, start, status, logs, and stop.
4. Extract host-independent runtime concepts into the Linux runtime manager.
5. Add a pinned runtime manifest with source provenance and SHA-256 verification; keep image binaries out of Git.
6. Implement package install, activity resolution, and launch.
7. Validate on a native Linux Wayland host before claiming Linux desktop support.

A successful WSL2 development boot must not be described as universal portability. The portable application package and its host-kernel / device prerequisites are separate concerns.

### Input FIFO investigation

The pinned Waydroid hardware-composer source at commit `a575cfcc12ab79a122844218f2c6df5bd208cca0` defines these Android input FIFO paths:

- `/dev/input/wl_touch_events`
- `/dev/input/wl_keyboard_events`
- `/dev/input/wl_pointer_events`
- `/dev/input/wl_tablet_events`

The Wayland HWC creates these FIFOs when it receives the corresponding Wayland seat capabilities, then opens them for writing when forwarding events. Repeated `Failed to open pipe to InputFlinger` errors mean the expected FIFO could not be opened at event time. Check whether the FIFO exists and whether Android's input stack has a reader before treating this as a rendering failure.

Source: [Waydroid wayland-hwc.h](https://github.com/waydroid/android_hardware_waydroid/blob/a575cfcc12ab79a122844218f2c6df5bd208cca0/hwcomposer/wayland-hwc.h).
