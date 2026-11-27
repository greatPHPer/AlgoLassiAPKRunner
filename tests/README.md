# Test layout

~~~text
tests/
├── APKRunner.HostProbe.Tests/   # Host preflight and runtime controller tests
├── APKRunner.Desktop.Tests/     # APK manifest/package-name reader tests
└── wsl2/                        # LXC template and helper regression tests
~~~

## .NET tests

Run from the repository root:

~~~bash
dotnet test AlgoLassiAPKRunner.sln -c Release
~~~

HostProbe tests use fake host facts and fixtures. Desktop tests use temporary ZIP/APK fixtures and do not require Android, LXC, root privileges, or a running graphical session. They cover text XML and Android binary XML manifest package-name detection.

## WSL2 helper tests

Run from the repository root with Python 3:

~~~bash
python3 -m unittest discover -s tests/wsl2 -v
~~~

These tests exercise the LXC template renderer and semantic comparator in temporary directories. They do not write to /var/lib/lxc, mount filesystems, call sudo, or touch Android runtime data.

## Integration validation

Hardware- and distribution-specific validation belongs in a separately documented integration-test matrix. The real WSL2 cold-start test and the desktop file chooser are currently verified only on the documented development machine; they are not a substitute for a second-machine test.
