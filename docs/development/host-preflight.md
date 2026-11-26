# Host compatibility preflight

## Purpose

The first executable milestone is a read-only host diagnostic. It answers whether a Linux desktop appears to match the initial APK Runner target and reports Android/container prerequisites that still need validation.

Preflight must not install packages, load kernel modules, create devices, change permissions, edit boot configuration, mount filesystems, or modify host security settings.

## Implemented first-pass checks

The command-line implementation lives in:

- `src/APKRunner.HostProbe/`
- Tests: `tests/APKRunner.HostProbe.Tests/`

| Check ID | What it inspects | Initial treatment |
| --- | --- | --- |
| `platform.linux` | Current operating system | Required: non-Linux is blocked |
| `cpu.architecture` | Process architecture | Required: first MVP targets x86-64 |
| `os.distribution` | `/etc/os-release` | Informational |
| `kernel.release` | `/proc/sys/kernel/osrelease` | Informational until runtime baseline is fixed |
| `android.binder` | Binder filesystem support and common Binder device paths | Warning until all expected devices are visible |
| `container.namespaces` | Current namespace handles and user namespace limit | Warning when incomplete or unconfirmed |
| `container.cgroups` | cgroup v2 controller file / cgroup directory | Informational warning for legacy or unconfirmed layouts |
| `display.session` | Wayland/X11 environment variables | Warning when no graphical session is detected |
| `graphics.dri` | DRM render and card nodes under `/dev/dri` | Warning when no render node is visible |
| `container.lxc` | LXC start and inspection commands on PATH | Informational until LXC is selected |

Only Linux and x86-64 are hard blockers in this first pass. All Android runtime and graphics checks are provisional: the selected Android userspace may change their exact requirements.

### Important interpretation limits

- Seeing a Binder filesystem entry or device node does not prove that the current user can use it.
- Seeing the current process's namespace handles does not prove that a new namespace can be created.
- Seeing a cgroup controller file does not prove the required controllers are delegated to the application.
- Seeing DRM nodes does not prove device access or GPU acceleration works.
- Seeing a Wayland/X11 environment variable does not prove that Android surfaces can be displayed.
- Finding LXC commands does not prove a valid container configuration exists.

The runtime proof of concept must perform controlled integration tests for these capabilities. The preflight does not perform privileged or state-changing probes.

## Validation status

A local Windows x64 development run has verified:

- `dotnet restore` succeeded.
- `dotnet build -c Release` succeeded.
- `dotnet test -c Release` succeeded: 8 passed, 0 failed, 0 skipped.

The CLI returning `Non-Linux` / `blocked` on Windows is expected. It only confirms that the tool correctly rejects a non-Linux host. It is not evidence that a Linux system is compatible.


The source, CLI, and unit tests are committed. The GitHub Actions workflow is configured, but the latest jobs terminate before a runner is assigned: GitHub reports an empty step list and runner ID 0. Consequently, those runs have not performed checkout, restore, build, or test. Do not interpret the red workflow status as a compiler/test failure or as a successful validation.

Run the commands below on a machine with the .NET 10 SDK. A Linux x86-64 host is needed for meaningful Linux compatibility output.

## Run it

Build and run with the .NET 10 SDK:

```bash
dotnet build AlgoLassiAPKRunner.sln -c Release
dotnet run --project src/APKRunner.HostProbe/APKRunner.HostProbe.csproj -c Release
```

Machine-readable output:

```bash
dotnet run --project src/APKRunner.HostProbe/APKRunner.HostProbe.csproj -c Release -- --json
```

The JSON document uses schema version 1. Each check contains a stable ID, name, status, summary, evidence, required-for-MVP flag, and recommendation.

Exit codes:

- `0`: the host is not blocked; warnings may still be present.
- `2`: at least one required host check failed.
- `64`: command-line usage error.

## Acceptance criteria

- Runs without root privileges.
- Makes no host configuration changes.
- Does not execute untrusted APK content.
- Handles missing procfs/sysfs/device paths without crashing.
- Does not assume a particular Linux distribution.
- Clearly separates required checks from provisional checks.
- Includes evidence and a human-readable remediation hint.
- Produces deterministic JSON shape suitable for later UI consumption (timestamps and host evidence naturally vary).
- Has unit tests for parsing and classification logic, using fixtures rather than requiring privileged host features.

## Research before finalizing hard requirements

1. Select a specific Android userspace baseline.
2. Inspect its current upstream installation and host requirements.
3. Map each required kernel interface and device to a probe.
4. Record distribution-specific differences.
5. Test on at least one Wayland host and one X11 host, if both are in the intended support matrix.
6. Convert only verified requirements into hard blockers.
