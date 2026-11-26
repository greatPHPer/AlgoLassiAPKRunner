# AlgoLassi APK Runner

A portable Linux desktop application for installing and launching Android APKs without a traditional virtual machine.

> **Status: Milestones 1–2 in progress.** The repository contains a read-only Linux host preflight and an initial .NET runtime lifecycle controller (doctor, status, start, stop, logs). The lifecycle controller is newly added and still requires local build, tests, and validation against the WSL2 Android lab before it is considered operational. The desktop launcher, APK install/launch workflow, and portable packaging are not implemented yet.

## Latest runtime proof of concept

The reproducibility work is being developed on [`feature/wsl2-reproducible-bootstrap`](https://github.com/greatPHPer/AlgoLassiAPKRunner/tree/feature/wsl2-reproducible-bootstrap). It adds a read-only WSL2 runtime baseline collector and records the verified cold-boot and F-Droid milestone. See [WSL2 reproducibility baseline](docs/development/wsl2-reproducibility-baseline.md). This branch is intentionally separate from `main` until its scripts are tested on the development machine.


On 2026-11-26, a Waydroid-derived Android 13 x86-64 userspace was manually booted in LXC inside WSL2 and displayed through WSLg. Interactive Wayland window rendering, Android navigation, and keyboard/pointer/touch input were demonstrated. This is a development-lab milestone, not yet an APK Runner-managed portable installation. The cold-boot input setup and automated runtime lifecycle still need implementation and validation.

See [WSLg Android runtime proof of concept](docs/development/wslg-android-runtime-poc.md) for the observed configuration, findings, limitations, and next steps.

## Product goal

The intended user experience is deliberately simple:

1. Launch the portable APK Runner application.
2. Choose an `.apk` file.
3. Let APK Runner prepare or start its Android userspace runtime.
4. Install the APK and launch its Android activity in a desktop window.

The project takes inspiration from the portable, self-contained workflow of **CloudRunner Linux on Windows v0.1.0 Preview 1**. It is a separate project with a different runtime and compatibility model.

## Core architectural decision

**No guest virtual machine and no separate Android kernel.**

APK Runner is intended to use the Linux host kernel and run an Android userspace environment in a container. The userspace must provide the Android components APKs depend on, including:

- Android Runtime (ART)
- Android framework and system services
- Android package manager
- Android native libraries and graphics components

A container is not an Android runtime by itself. The project must package or provision a compatible Android userspace image and integrate it with the host's graphics, input, audio, networking, and IPC facilities.

Waydroid is an architectural reference and a useful feasibility baseline. The long-term goal is to provide an APK Runner-owned launcher, bootstrapper, runtime lifecycle manager, and portable packaging experience rather than merely exposing a container command.

## First executable component: Host Preflight

The repository now contains a read-only .NET 10 command-line tool that checks the initial Linux host requirements. It does not need root and does not modify the host.

### Run

Requirements: .NET 10 SDK and a Linux host for meaningful Linux compatibility results.

```bash
dotnet build AlgoLassiAPKRunner.sln -c Release
dotnet run --project src/APKRunner.HostProbe/APKRunner.HostProbe.csproj -c Release
```

Machine-readable JSON:

```bash
dotnet run --project src/APKRunner.HostProbe/APKRunner.HostProbe.csproj -c Release -- --json
```

Current checks include Linux/x86-64 target detection, distribution and kernel identification, Binder visibility, namespace handles and user-namespace limit, cgroup v2 visibility, Wayland/X11 session environment, DRM nodes, and LXC command discovery.

**Interpretation:** Linux and x86-64 are the only hard blockers in this first pass. Binder, namespace, cgroup, display, graphics, and LXC checks are provisional warnings because the exact Android userspace and container strategy have not yet been finalized. Device presence is not proof of device permissions or runtime operation.

### Build and test

```bash
dotnet restore AlgoLassiAPKRunner.sln
dotnet build AlgoLassiAPKRunner.sln -c Release --no-restore
dotnet test AlgoLassiAPKRunner.sln -c Release --no-build
```

A GitHub Actions workflow is configured for pushes and pull requests. The latest workflow jobs terminated before runner assignment with no steps executed, so no GitHub-hosted build or test result is available yet. Run the commands above locally until Actions runner execution is available.

## Runtime controller (initial implementation)

A separate .NET 10 CLI provides an explicit lifecycle surface for the Android LXC container. Read-only inspection remains separate from the privileged, user-invoked host preparation command.

```bash
dotnet build AlgoLassiAPKRunner.sln -c Release
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- doctor
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- prepare-host
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- status
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- start
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- stop
dotnet run --project src/APKRunner.Runtime/APKRunner.Runtime.csproj -c Release -- logs --lines 100
```

doctor checks the configured LXC tools/configuration, image and persistent-data paths, BinderFS devices, SecurityFS, AppArmor kernel/service interfaces, and the optional Wayland socket. prepare-host is an explicit privileged operation: it mounts BinderFS and SecurityFS when missing, sets Binder device permissions for this LXC configuration, checks the AppArmor kernel feature interface, and starts the AppArmor service. It never disables AppArmor or starts Android. start refuses to run when a required check fails, then invokes LXC through sudo and waits for Android sys.boot_completed=1. stop requests a graceful LXC stop through sudo. status and logs are observational.

Host mounts are runtime state and may need preparation again after WSL restarts. The prepare-host command does not create a persistent systemd unit, download images, or modify Android data.

Configuration can be overridden with APK_RUNNER_LXC_NAME, APK_RUNNER_LXC_CONFIG, APK_RUNNER_RUNTIME_ROOT, APK_RUNNER_SYSTEM_IMAGE, APK_RUNNER_VENDOR_IMAGE, APK_RUNNER_WAYLAND_SOCKET, APK_RUNNER_LXC_LOG, APK_RUNNER_BOOT_TIMEOUT_SECONDS, and APK_RUNNER_STOP_TIMEOUT_SECONDS. Defaults are development-lab defaults and must be reviewed on another machine; do not assume the absolute paths are portable.

Validation status: the initial controller revision built on Windows and WSL; its eight existing host-preflight tests passed, and the WSL status command successfully queried the stopped LXC container through sudo. The explicit host-preparation operation and three new privilege regression tests are pending local validation. Do not treat the controller as release-ready until those checks and an Android cold-start test pass.

## Portability model

The application should support two runtime delivery modes:

- **Bundled runtime:** the portable distribution includes a compatible Android userspace image.
- **First-run provisioning:** the smaller application downloads and verifies the runtime on first launch.

The application and its data should be relocatable where practical. Portability does not mean that every Linux host is automatically compatible: the host kernel, Binder support, container namespaces, permissions, graphics stack, and device access still matter.

APK Runner must perform a compatibility preflight and explain missing host capabilities clearly. It must not silently assume that it can install kernel modules or modify privileged system configuration.

## Initial target

The first engineering target is:

- Linux desktop on x86-64
- Existing host Linux kernel (no guest kernel)
- Container-based Android userspace
- APK installation and launch for compatible native ABI packages
- A desktop launcher with a clear runtime status and diagnostic logs

ARM-only APK translation, Google Play services, multi-instance support, gaming-oriented input mapping, and a custom Android kernel are not MVP requirements.

## Proposed components

| Component | Responsibility |
| --- | --- |
| Desktop application | APK selection, runtime status, settings, logs |
| Bootstrapper | Detect host capabilities and prepare the runtime |
| Runtime manager | Start, stop, and monitor the Android container |
| Android userspace image | ART, framework, package manager, system services |
| APK installer/launcher | Install APKs and launch resolved activities |
| Host integration | Display, input, audio, clipboard, networking, file access |

The desktop UI technology and the exact Android userspace distribution will be confirmed during the first technical spike. Waydroid/LXC should be evaluated before implementing a new container supervisor.

## Roadmap

### Milestone 0 — Repository and feasibility

- [x] Record product goals and the no-VM architecture
- [x] Document host capabilities and constraints
- [x] Define the portable runtime directory layout
- [ ] Evaluate reuse of Waydroid components and licensing

### Milestone 1 — Host preflight

- [x] Detect Linux platform and x86-64 architecture
- [x] Identify Linux distribution and kernel release
- [x] Inspect Binder support and common device paths (read-only)
- [x] Inspect namespace handles and user namespace limit
- [x] Inspect cgroup v2 visibility
- [x] Detect Wayland/X11 environment variables
- [x] Detect DRM render/card nodes
- [x] Discover LXC commands without executing them
- [x] Add JSON report and human-readable output
- [x] Add unit tests and CI workflow
- [ ] Validate on physical Linux hosts with different graphics stacks

### Milestone 2 — Android runtime proof of concept

- [ ] Select and prepare a compatible Android userspace
- [ ] Start and stop it through a controlled runtime manager
- [ ] Verify Android system services and package manager
- [ ] Capture diagnostic logs

### Milestone 3 — APK workflow

- [ ] Select an APK from the desktop UI
- [ ] Install it through Android Package Manager
- [ ] Resolve and launch its main activity
- [ ] Report install and launch failures clearly

### Milestone 4 — Desktop integration and packaging

- [ ] Integrate app display, input, audio, and clipboard
- [ ] Implement bundled and first-run runtime provisioning
- [ ] Create a relocatable portable distribution
- [ ] Add repeatable smoke tests and release documentation

## Engineering principles

- Do not require a virtual machine.
- Do not build or ship a guest Linux/Android kernel for the initial design.
- Do not claim universal APK compatibility.
- Detect host prerequisites before attempting runtime startup.
- Keep privileged operations small, explicit, and auditable.
- Respect upstream licenses and retain notices for all redistributed components.
- Make runtime failures diagnosable from logs.

## Repository layout

See [portable runtime architecture](docs/architecture/portable-runtime.md), [host preflight details](docs/development/host-preflight.md), [source layout](src/README.md), and [test layout](tests/README.md).

## License

No project license has been selected yet. Do not assume that this repository or its future binaries may be redistributed under an open-source license until one is explicitly chosen.
