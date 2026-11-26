# Host compatibility preflight

## Purpose

The first executable milestone is a read-only host diagnostic. It must answer whether this Linux session appears capable of running the proposed containerized Android userspace and explain any blockers in actionable language.

Preflight must not install packages, load kernel modules, create devices, change permissions, edit boot configuration, or modify host security settings.

## Initial target

- Operating system: Linux desktop.
- CPU architecture: x86-64 for the first MVP.
- Display: detect Wayland and X11 sessions; do not assume either is present.
- Runtime: containerized Android userspace sharing the host kernel.

Other architectures and distributions may be detected and reported as unsupported or unverified rather than being misidentified as supported.

## Checks to implement

| Area | Evidence to inspect | Expected report |
| --- | --- | --- |
| Operating system | `/etc/os-release`, `uname` | Distribution, version, kernel release |
| CPU | `uname -m`, CPU flags where available | Supported, unsupported, or unknown architecture |
| Binder | Binder-related kernel filesystem/device evidence | Available, unavailable, or inconclusive |
| BinderFS | `/proc/filesystems`, mount information, known device paths | Filesystem support and current device availability |
| Namespaces | Current process namespace entries under `/proc/self/ns` | User, mount, PID, network namespace visibility |
| Cgroups | `/sys/fs/cgroup` and controller information | Cgroup mode and visible controllers |
| Container tooling | Presence and version of candidate tools such as LXC | Installed, missing, or not yet selected |
| Display session | `WAYLAND_DISPLAY`, `DISPLAY`, `XDG_SESSION_TYPE` | Active display protocol/session |
| Graphics devices | `/dev/dri` and accessible render nodes | Device presence and current-user access |
| Permissions | Read/write access to relevant device paths | Accessible, permission denied, or not applicable |
| Resources | Available memory and free space at candidate data location | Informational capacity warnings |

A missing path is not always proof that a kernel feature is unavailable. The probe should distinguish **pass**, **warning**, **fail**, and **unknown**, and include the evidence used for each result.

## Binder-specific caution

Do not hard-code one device path as the only valid configuration. Binder devices may be exposed through BinderFS or distribution-specific setup. Inspect the host evidence and report what was actually observed.

The final requirements must be based on the selected Android userspace and its current supported setup. Do not install a Binder module or mount BinderFS automatically during preflight.

## Result format

The diagnostic should eventually support both human-readable output and machine-readable JSON. Each check should contain:

- Stable check identifier.
- Display name.
- Status: `pass`, `warning`, `fail`, or `unknown`.
- Short explanation.
- Observed evidence.
- Suggested next action, where applicable.

The overall result should not simply say “compatible” when any essential requirement is unknown. Use a summary such as:

- **Ready:** all currently required checks passed.
- **Needs attention:** warnings or unknown checks remain.
- **Blocked:** at least one required capability failed.

Until the runtime baseline is chosen, checks that are not yet proven necessary must be reported as provisional rather than hard blockers.

## Acceptance criteria

- Runs without root privileges.
- Makes no host configuration changes.
- Does not execute untrusted APK content.
- Handles missing procfs/sysfs/device paths without crashing.
- Does not assume a particular Linux distribution.
- Clearly separates required, optional, and not-yet-validated checks.
- Includes evidence and a human-readable remediation hint.
- Produces deterministic JSON suitable for later UI consumption.
- Has unit tests for parsing and classification logic, using fixtures rather than requiring privileged host features.

## Research before finalizing hard requirements

1. Select a specific Android userspace baseline.
2. Inspect its current upstream installation and host requirements.
3. Map each required kernel interface and device to a probe.
4. Record distribution-specific differences.
5. Test on at least one Wayland host and one X11 host, if both are in the intended support matrix.
6. Convert only verified requirements into hard blockers.
