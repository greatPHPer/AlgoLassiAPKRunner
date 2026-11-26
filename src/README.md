# Source layout

The source tree is intentionally not tied to a UI framework yet. The first technical spike should establish the Linux host-probe and runtime feasibility before the desktop UI is selected.

Proposed projects:

```text
src/
├── APKRunner.App/        # Portable desktop launcher and APK selection UI
├── APKRunner.Core/       # Product contracts, models, orchestration abstractions
├── APKRunner.HostProbe/  # Read-only Linux host compatibility diagnostics
├── APKRunner.Linux/      # Linux-specific process, device, display, and filesystem integration
└── APKRunner.Runtime/    # Android userspace provisioning and lifecycle management
```

Keep UI code separate from host probing and runtime control so the core diagnostics can be tested independently and reused by a future CLI.
