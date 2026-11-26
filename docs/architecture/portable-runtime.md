# Portable runtime architecture

## Goal

APK Runner should behave like a portable desktop application: start the launcher, choose an APK, and launch the Android application without asking the user to create or manage a virtual machine.

The application package can be relocatable. The Android runtime still depends on host-kernel features, drivers, display integration, and permissions. The product must distinguish **portable packaging** from **zero host prerequisites**.

## Runtime model

The initial design uses an Android userspace environment on the existing Linux host kernel.

- The host supplies the Linux kernel and hardware drivers.
- A container boundary provides process, mount, user, and network isolation as supported by the host.
- The Android userspace supplies ART, Android framework APIs, system services, native libraries, and package management.
- The Android graphics stack presents application surfaces through the host display stack.
- APK Runner orchestrates provisioning, runtime lifecycle, installation, launch, logs, and user-facing diagnostics.

There is no guest kernel and no virtual machine in this design.

A container by itself is not sufficient to run APKs. A complete and compatible Android userspace image is required.

## Runtime lifecycle

The controller should expose a small, explicit lifecycle:

1. **Preflight** — inspect the host without changing it.
2. **Provision** — obtain a compatible runtime image and verify its integrity.
3. **Initialize** — create or validate writable runtime state.
4. **Start** — launch the Android container and wait for required system services.
5. **Install** — install the selected APK using Android package-management facilities.
6. **Resolve** — identify the package and launchable activity.
7. **Launch** — request that Android start the application.
8. **Stop** — shut down the runtime cleanly when requested.
9. **Diagnose** — collect relevant logs and status when a stage fails.

Operations should be idempotent where practical. Failed provisioning or initialization should leave enough state for a safe retry or a clear cleanup path.

## Portable directory model

This is a proposed layout, not a promise that every host path can be made relocatable.

```text
APKRunner/
├── APKRunner                 # launcher entry point
├── app/                      # application binaries and managed dependencies
├── runtime/
│   ├── manifest.json          # runtime version, source, checksums, ABI
│   ├── image/                 # verified Android userspace image
│   └── tools/                 # redistributable helper tools
├── state/
│   ├── container/             # writable container state
│   ├── android-data/          # Android persistent data
│   └── logs/
└── config/
    └── settings.json
```

The implementation must determine which components can safely live beside the executable and which require host-managed locations. It must support paths containing spaces and should not assume the application is installed under a fixed prefix.

The runtime image should be treated as versioned, mostly immutable input. Writable Android data, logs, and user settings must be kept separate from the image so that runtime updates do not silently erase user data.

## Host integration boundaries

The containerized Android userspace must integrate with host facilities for:

- Binder IPC and any required Binder devices.
- Graphics, DRM/render nodes, and the active Wayland or X11 session.
- Audio playback and input.
- Keyboard, pointer, touch, and controller input where available.
- Networking, DNS, and time.
- Optional user-approved file sharing and clipboard integration.

The exact integration path depends on the selected Android userspace and Linux display stack. Independent desktop windows are a product requirement to investigate, not an assumed property of every container implementation.

## Reference implementation strategy

Evaluate Waydroid as the first feasibility baseline because it demonstrates Android userspace running on a Linux host without a traditional guest VM. Before reusing or redistributing components, record:

- Component and image provenance.
- Upstream license and redistribution obligations.
- Supported distributions, kernels, and display stacks.
- Required host configuration and privilege boundaries.
- Update and security-maintenance model.
- Which parts can be invoked as maintained upstream interfaces and which would require forking.

Prefer maintained upstream interfaces over copying internal scripts or vendoring large components. The project should not claim that it has its own Android runtime until it can provision, start, install, and launch independently through its documented interfaces.

## Compatibility policy for the first target

The first target is x86-64 Linux desktop. The MVP should focus on APKs containing compatible x86-64 or architecture-independent code.

ARM-only native libraries are out of scope until a supported translation strategy is selected and tested. Google Play services, Play Store certification, DRM-dependent apps, Play Integrity-sensitive apps, and universal game compatibility are not MVP promises.

## Security and trust

APK files are untrusted input. Containerization is useful isolation, but it must not be described as a security boundary equivalent to a VM.

- Do not run APKs as host root.
- Keep privileged host setup minimal and separately auditable.
- Verify downloaded runtime manifests and checksums before extraction.
- Pin runtime versions and retain provenance information.
- Do not silently disable host security controls.
- Make shared host folders opt-in and narrowly scoped.
- Keep credentials, user APKs, and writable runtime state out of source control.
- Explain what data is shared between Android and the host.

## Key open decisions

- Android userspace source and update channel.
- LXC versus a narrower custom namespace supervisor.
- Binder device provisioning strategy across distributions.
- Wayland-first graphics path and X11 fallback strategy.
- Desktop-window integration mechanism.
- Location and lifecycle of writable Android data.
- Whether first-run provisioning or a bundled runtime is the default package.
- Supported Linux distributions and minimum kernel capabilities.
