# Test layout

Proposed test projects:

```text
tests/
├── APKRunner.Core.Tests/      # Domain and orchestration logic
├── APKRunner.HostProbe.Tests/ # Host evidence parsing and status classification
└── APKRunner.Runtime.Tests/   # Runtime lifecycle and provisioning logic
```

Unit tests should use fixtures and injected interfaces. They must not require root privileges, mount BinderFS, launch an Android container, or depend on a physical GPU.

Hardware- and distribution-specific validation belongs in a separately documented integration-test matrix.
