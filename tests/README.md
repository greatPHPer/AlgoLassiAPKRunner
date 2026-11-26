# Test layout

The initial test project covers host-preflight logic:

\`\`\`text
tests/
└── APKRunner.HostProbe.Tests/
    ├── Fakes/
    │   └── FakeHostSystem.cs
    └── HostPreflightRunnerTests.cs
\`\`\`

Tests use fake host facts and fixtures. They must not require root privileges, mount BinderFS, launch an Android container, or depend on a physical GPU.

Hardware- and distribution-specific validation belongs in a separately documented integration-test matrix.
