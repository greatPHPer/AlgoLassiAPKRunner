# Source layout

The first executable component is a read-only Linux host preflight CLI. It is intentionally separate from the future desktop UI and Android runtime controller.

\`\`\`text
src/
└── APKRunner.HostProbe/
    ├── Infrastructure/       # Read-only host facts and filesystem adapter
    ├── Models/               # Versioned report/check models
    ├── Services/             # Host compatibility probes and text formatter
    └── Program.cs            # CLI entry point (--json / --help)
\`\`\`

Planned application projects will be added after the runtime baseline is proven:

- APKRunner.App — portable desktop launcher and APK selection UI.
- APKRunner.Core — product contracts and orchestration abstractions.
- APKRunner.Linux — Linux display, audio, input, and filesystem integration.
- APKRunner.Runtime — Android userspace provisioning and lifecycle management.

Keep UI code separate from host probing and runtime control so diagnostics can be tested independently and reused by the future launcher.
