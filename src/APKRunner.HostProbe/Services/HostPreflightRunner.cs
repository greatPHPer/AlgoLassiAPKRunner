using APKRunner.HostProbe.Infrastructure;
using APKRunner.HostProbe.Models;

namespace APKRunner.HostProbe.Services;

public sealed class HostPreflightRunner
{
    private static readonly string[] RequiredNamespaces =
    [
        "user",
        "mnt",
        "pid",
        "net",
        "ipc",
        "uts"
    ];

    private readonly IHostSystem _system;

    public HostPreflightRunner(IHostSystem system)
    {
        _system = system ?? throw new ArgumentNullException(nameof(system));
    }

    public HostPreflightReport Run()
    {
        var checks = new List<HostCheck>();

        var platform = _system.IsLinux ? "Linux" : "Non-Linux";
        var architecture = string.IsNullOrWhiteSpace(_system.Architecture)
            ? "Unknown"
            : _system.Architecture;

        checks.Add(CheckLinuxPlatform());
        checks.Add(CheckArchitecture(architecture));

        var osRelease = ParseOsRelease(_system.ReadAllText("/etc/os-release"));
        var distribution = osRelease.TryGetValue("PRETTY_NAME", out var prettyName)
            ? prettyName
            : osRelease.TryGetValue("ID", out var distroId) ? distroId : "Unknown";

        checks.Add(new HostCheck(
            "os.distribution",
            "Linux distribution",
            distribution == "Unknown" ? CheckStatus.Unknown : CheckStatus.Pass,
            distribution == "Unknown" ? "Distribution metadata could not be read." : $"Detected {distribution}.",
            distribution == "Unknown"
                ? "/etc/os-release was missing or did not contain PRETTY_NAME/ID."
                : $"/etc/os-release: ID={GetValue(osRelease, "ID")}; VERSION_ID={GetValue(osRelease, "VERSION_ID")}",
            false,
            "This is informational during the first MVP; distribution support will be narrowed after the Android runtime baseline is selected."));

        var kernelRelease = _system.ReadAllText("/proc/sys/kernel/osrelease")?.Trim();
        if (string.IsNullOrWhiteSpace(kernelRelease))
        {
            kernelRelease = "Unknown";
        }

        checks.Add(new HostCheck(
            "kernel.release",
            "Linux kernel release",
            kernelRelease == "Unknown" ? CheckStatus.Unknown : CheckStatus.Pass,
            kernelRelease == "Unknown" ? "Kernel release could not be read." : $"Detected kernel {kernelRelease}.",
            kernelRelease == "Unknown" ? "/proc/sys/kernel/osrelease was unavailable." : $"/proc/sys/kernel/osrelease: {kernelRelease}",
            false,
            "Compare the kernel against the selected Android userspace runtime's documented requirements."));

        checks.Add(CheckBinderSupport());
        checks.Add(CheckNamespaces());
        checks.Add(CheckCgroups());
        checks.Add(CheckDisplaySession());
        checks.Add(CheckGraphicsDevices());
        checks.Add(CheckContainerTooling());

        var readiness = checks.Any(check => check.RequiredForMvp && check.Status == CheckStatus.Fail)
            ? ReadinessStatus.Blocked
            : checks.Any(check => check.Status is CheckStatus.Warning or CheckStatus.Unknown or CheckStatus.Fail)
                ? ReadinessStatus.NeedsAttention
                : ReadinessStatus.Ready;

        return new HostPreflightReport(
            SchemaVersion: 1,
            GeneratedAtUtc: DateTimeOffset.UtcNow,
            Platform: platform,
            Architecture: architecture,
            Distribution: distribution,
            KernelRelease: kernelRelease,
            Readiness: readiness,
            Checks: checks);
    }

    private HostCheck CheckLinuxPlatform()
    {
        return _system.IsLinux
            ? new HostCheck(
                "platform.linux",
                "Linux host",
                CheckStatus.Pass,
                "A Linux host was detected.",
                "OperatingSystem.IsLinux() returned true.",
                true,
                "Run the preflight on the Linux desktop that will host APK Runner.")
            : new HostCheck(
                "platform.linux",
                "Linux host",
                CheckStatus.Fail,
                "APK Runner's Android container runtime requires a Linux host.",
                "The current operating system is not Linux.",
                true,
                "Run APK Runner on a supported Linux desktop. Windows and macOS are not MVP hosts.");
    }

    private HostCheck CheckArchitecture(string architecture)
    {
        if (!_system.IsLinux)
        {
            return new HostCheck(
                "cpu.architecture",
                "CPU architecture",
                CheckStatus.Unknown,
                $"Detected process architecture: {architecture}.",
                "Architecture is recorded for diagnostics, but host compatibility cannot be assessed on a non-Linux platform.",
                false,
                "Run this check on Linux.");
        }

        var isX64 = architecture.Equals("X64", StringComparison.OrdinalIgnoreCase)
            || architecture.Equals("x86_64", StringComparison.OrdinalIgnoreCase);

        return isX64
            ? new HostCheck(
                "cpu.architecture",
                "CPU architecture",
                CheckStatus.Pass,
                "The host matches the initial x86-64 MVP target.",
                $"Process architecture: {architecture}.",
                true,
                "The first runtime image will target x86-64.")
            : new HostCheck(
                "cpu.architecture",
                "CPU architecture",
                CheckStatus.Fail,
                $"Architecture {architecture} is outside the initial x86-64 MVP target.",
                $"Process architecture: {architecture}.",
                true,
                "Use an x86-64 Linux host for the first MVP. ARM64 support can be evaluated separately.");
    }

    private HostCheck CheckBinderSupport()
    {
        var fileSystems = _system.ReadAllText("/proc/filesystems") ?? string.Empty;
        var binderFilesystemAdvertised = fileSystems
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(line => line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).LastOrDefault() == "binder");

        var binderModulePresent = _system.PathExists("/sys/module/binder_linux");

        var deviceGroups = new[]
        {
            new[] { "/dev/binder", "/dev/binderfs/binder" },
            new[] { "/dev/hwbinder", "/dev/binderfs/hwbinder" },
            new[] { "/dev/vndbinder", "/dev/binderfs/vndbinder" }
        };

        var visibleDeviceGroups = deviceGroups.Count(group => group.Any(_system.PathExists));
        var binderControlPresent = _system.PathExists("/dev/binderfs/binder-control");

        if (visibleDeviceGroups == deviceGroups.Length)
        {
            return new HostCheck(
                "android.binder",
                "Android Binder IPC",
                CheckStatus.Pass,
                "Binder paths for the common Android contexts are visible.",
                "binder, hwbinder, and vndbinder paths were found. Device type and access permissions were not tested.",
                false,
                "The runtime spike must still verify that the selected Android userspace can open and use these devices.");
        }

        var evidence = $"binder filesystem advertised={binderFilesystemAdvertised}; binder module present={binderModulePresent}; visible device groups={visibleDeviceGroups}/3; binder-control present={binderControlPresent}.";

        return new HostCheck(
            "android.binder",
            "Android Binder IPC",
            CheckStatus.Warning,
            visibleDeviceGroups > 0 || binderControlPresent || binderFilesystemAdvertised || binderModulePresent
                ? "Some Binder support is visible, but the expected device set is incomplete."
                : "Binder support could not be confirmed from read-only host information.",
            evidence,
            false,
            "A Waydroid-style Android userspace normally needs Binder IPC. Verify CONFIG_ANDROID_BINDER_IPC and the required Binder devices for the chosen runtime. No module was loaded and no device was created.");
    }

    private HostCheck CheckNamespaces()
    {
        var visibleNamespaces = RequiredNamespaces
            .Where(name => _system.PathExists($"/proc/self/ns/{name}"))
            .ToArray();

        var maxUserNamespacesText = _system.ReadAllText("/proc/sys/user/max_user_namespaces")?.Trim();
        var hasPositiveUserNamespaceLimit = int.TryParse(maxUserNamespacesText, out var maxUserNamespaces)
            && maxUserNamespaces > 0;
        var unprivilegedUserNamespacesText = _system.ReadAllText("/proc/sys/kernel/unprivileged_userns_clone")?.Trim();
        var unprivilegedUserNamespacesDisabled = unprivilegedUserNamespacesText == "0";

        if (visibleNamespaces.Length == RequiredNamespaces.Length
            && hasPositiveUserNamespaceLimit
            && !unprivilegedUserNamespacesDisabled)
        {
            return new HostCheck(
                "container.namespaces",
                "Linux namespaces",
                CheckStatus.Pass,
                "The current process exposes the expected namespace handles, a positive user-namespace limit, and no explicit unprivileged-user-namespace disable flag.",
                $"Visible namespace handles: {string.Join(", ", visibleNamespaces)}. max_user_namespaces={maxUserNamespaces}; unprivileged_userns_clone={unprivilegedUserNamespacesText ?? "not exposed"}.",
                false,
                "Actual namespace creation and container startup will be validated in the runtime proof of concept.");
        }

        var missing = RequiredNamespaces.Except(visibleNamespaces).ToArray();
        var evidence = $"Visible namespace handles: {(visibleNamespaces.Length == 0 ? "none" : string.Join(", ", visibleNamespaces))}; missing: {(missing.Length == 0 ? "none" : string.Join(", ", missing))}; max_user_namespaces={maxUserNamespacesText ?? "not exposed"}; unprivileged_userns_clone={unprivilegedUserNamespacesText ?? "not exposed"}.";

        return new HostCheck(
            "container.namespaces",
            "Linux namespaces",
            CheckStatus.Warning,
            unprivilegedUserNamespacesDisabled
                ? "Unprivileged user namespace creation is explicitly disabled by the host setting."
                : "Namespace availability is incomplete or could not be confirmed.",
            evidence,
            false,
            "Check whether the selected container strategy can create the required user, mount, PID, network, IPC, and UTS namespaces. This preflight does not attempt namespace creation.");
    }

    private HostCheck CheckCgroups()
    {
        if (_system.PathExists("/sys/fs/cgroup/cgroup.controllers"))
        {
            var controllers = _system.ReadAllText("/sys/fs/cgroup/cgroup.controllers")?.Trim();
            return new HostCheck(
                "container.cgroups",
                "Control groups",
                CheckStatus.Pass,
                "The cgroup v2 controller interface is visible.",
                string.IsNullOrWhiteSpace(controllers)
                    ? "/sys/fs/cgroup/cgroup.controllers exists."
                    : $"/sys/fs/cgroup/cgroup.controllers: {controllers}",
                false,
                "The runtime integration must confirm which controllers it needs and whether they are delegated to the user session.");
        }

        if (_system.DirectoryExists("/sys/fs/cgroup"))
        {
            return new HostCheck(
                "container.cgroups",
                "Control groups",
                CheckStatus.Warning,
                "The cgroup v2 controller file was not found; a legacy or restricted cgroup layout may be present.",
                "/sys/fs/cgroup exists, but /sys/fs/cgroup/cgroup.controllers is unavailable.",
                false,
                "Inspect the host's cgroup mount layout after selecting the container runtime. No cgroup hierarchy was modified.");
        }

        return new HostCheck(
            "container.cgroups",
            "Control groups",
            CheckStatus.Warning,
            "Cgroup availability could not be confirmed.",
            "/sys/fs/cgroup was not visible.",
            false,
            "Confirm cgroup support and delegation for the selected container runtime.");
    }

    private HostCheck CheckDisplaySession()
    {
        var waylandDisplay = _system.GetEnvironmentVariable("WAYLAND_DISPLAY");
        var xDisplay = _system.GetEnvironmentVariable("DISPLAY");
        var sessionType = _system.GetEnvironmentVariable("XDG_SESSION_TYPE");

        if (!string.IsNullOrWhiteSpace(waylandDisplay) || !string.IsNullOrWhiteSpace(xDisplay))
        {
            var displayEvidence = $"WAYLAND_DISPLAY={ValueOrMissing(waylandDisplay)}; DISPLAY={ValueOrMissing(xDisplay)}; XDG_SESSION_TYPE={ValueOrMissing(sessionType)}.";
            return new HostCheck(
                "display.session",
                "Desktop display session",
                CheckStatus.Pass,
                "A Wayland or X11 display environment variable is present.",
                displayEvidence,
                false,
                "Display connectivity and Android surface integration must be verified by the graphics proof of concept.");
        }

        return new HostCheck(
            "display.session",
            "Desktop display session",
            CheckStatus.Warning,
            "No Wayland or X11 display environment variable was detected.",
            $"WAYLAND_DISPLAY={ValueOrMissing(waylandDisplay)}; DISPLAY={ValueOrMissing(xDisplay)}; XDG_SESSION_TYPE={ValueOrMissing(sessionType)}.",
            false,
            "Run the launcher from a graphical desktop session. Headless preflight runs are expected to report this warning.");
    }

    private HostCheck CheckGraphicsDevices()
    {
        var renderNodes = _system.GetFiles("/dev/dri", "renderD*");
        var cardNodes = _system.GetFiles("/dev/dri", "card*");

        if (renderNodes.Count > 0)
        {
            return new HostCheck(
                "graphics.dri",
                "DRM graphics devices",
                CheckStatus.Pass,
                "At least one DRM render node is visible.",
                $"Render nodes: {string.Join(", ", renderNodes)}. Device access permissions were not tested.",
                false,
                "GPU acceleration must still be validated with the selected Android image and host graphics driver.");
        }

        if (cardNodes.Count > 0)
        {
            return new HostCheck(
                "graphics.dri",
                "DRM graphics devices",
                CheckStatus.Warning,
                "DRM card nodes are visible, but no render node was found.",
                $"Card nodes: {string.Join(", ", cardNodes)}.",
                false,
                "Confirm the graphics path and device permissions required by the Android userspace.");
        }

        return new HostCheck(
            "graphics.dri",
            "DRM graphics devices",
            CheckStatus.Warning,
            "No DRM render node was detected.",
            "/dev/dri/renderD* was not found or could not be enumerated.",
            false,
            "GPU acceleration may be unavailable or exposed through a different graphics path. Verify the host driver before selecting the runtime graphics integration.");
    }

    private HostCheck CheckContainerTooling()
    {
        var path = _system.GetEnvironmentVariable("PATH") ?? string.Empty;
        var lxcStart = FindExecutable("lxc-start", path);
        var lxcInfo = FindExecutable("lxc-info", path);

        if (lxcStart is not null && lxcInfo is not null)
        {
            return new HostCheck(
                "container.lxc",
                "LXC tooling",
                CheckStatus.Pass,
                "The common LXC start and inspection commands were found on PATH.",
                $"lxc-start={lxcStart}; lxc-info={lxcInfo}.",
                false,
                "LXC remains an evaluated implementation option, not a finalized project dependency.");
        }

        return new HostCheck(
            "container.lxc",
            "LXC tooling",
            CheckStatus.Warning,
            "The LXC command-line tools were not both found on PATH.",
            $"lxc-start={(lxcStart ?? "not found")}; lxc-info={(lxcInfo ?? "not found")}.",
            false,
            "LXC has not yet been selected as a required dependency. This check is informational until the runtime baseline is chosen.");
    }

    private string? FindExecutable(string executable, string searchPath)
    {
        foreach (var directory in searchPath.Split(':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = $"{directory.TrimEnd('/')}/{executable}";
            if (_system.PathExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private static Dictionary<string, string> ParseOsRelease(string? content)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(content))
        {
            return values;
        }

        foreach (var rawLine in content.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();

            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            {
                value = value[1..^1];
            }

            value = value.Replace("\\\"", "\"", StringComparison.Ordinal)
                .Replace("\\\\", "\\", StringComparison.Ordinal);

            values[key] = value;
        }

        return values;
    }

    private static string GetValue(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) ? value : "unknown";

    private static string ValueOrMissing(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "not set" : value;
}
