# Test layout

The repository has two offline test groups:

```text
tests/
├── APKRunner.HostProbe.Tests/
│   ├── Fakes/
│   │   └── FakeHostSystem.cs
│   ├── HostPreflightRunnerTests.cs
│   └── RuntimeControllerTests.cs
└── wsl2/
    └── test_lxc_config_tools.py
```

## .NET tests

Run from the repository root:

```bash
dotnet test AlgoLassiAPKRunner.sln -c Release
```

The HostProbe tests use fake host facts and fixtures. They do not require root privileges, mount BinderFS, launch Android, or depend on a physical GPU.

## WSL2 helper tests

Run from the repository root with Python 3:

```bash
python3 -m unittest discover -s tests/wsl2 -v
```

These tests exercise the LXC template renderer and semantic comparator in temporary directories. They do not write to /var/lib/lxc, mount filesystems, call sudo, or touch Android runtime data.

## Integration validation

Hardware- and distribution-specific validation belongs in a separately documented integration-test matrix. The real WSL2 cold-start test is currently verified only on the documented development machine; it is not a substitute for a second-machine test.
