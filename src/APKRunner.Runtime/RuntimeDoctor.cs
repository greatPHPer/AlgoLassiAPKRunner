namespace APKRunner.Runtime;

public sealed class RuntimeDoctor
{
    private readonly RuntimeSettings _settings;
    private readonly ICommandRunner _commands;
    private readonly IRuntimeFileSystem _files;

    public RuntimeDoctor(
        RuntimeSettings settings,
        ICommandRunner commands,
        IRuntimeFileSystem files)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    public IReadOnlyList<DoctorCheck> Run()
    {
        var checks = new List<DoctorCheck>();
        var isLinux = OperatingSystem.IsLinux();

        checks.Add(new DoctorCheck(
            "host.linux",
            "Linux host",
            isLinux,
            Required: true,
            isLinux ? "Linux is required for the LXC Android runtime." : "This runtime controller must run inside Linux/WSL, not directly in Windows PowerShell."));

        if (!isLinux)
        {
            return checks;
        }

        foreach (var executable in new[] { "lxc-info", "lxc-start", "lxc-stop", "lxc-attach" })
        {
            var path = FindExecutable(executable);
            checks.Add(new DoctorCheck(
                $"tool.{executable}",
                executable,
                path is not null,
                Required: true,
                path ?? $"'{executable}' was not found on PATH."));
        }

        checks.Add(new DoctorCheck(
            "lxc.config",
            "LXC container configuration",
            _files.FileExists(_settings.LxcConfigPath),
            Required: true,
            _files.FileExists(_settings.LxcConfigPath)
                ? _settings.LxcConfigPath
                : $"Configuration file is missing: {_settings.LxcConfigPath}"));

        AddFileCheck(checks, "image.system", "Android system image", _settings.SystemImagePath, required: true);
        AddFileCheck(checks, "image.vendor", "Android vendor image", _settings.VendorImagePath, required: true);
        AddDirectoryCheck(checks, "runtime.rootfs", "Android rootfs directory", _settings.RootfsPath, required: true);
        AddDirectoryCheck(checks, "runtime.data", "Persistent Android data directory", _settings.AndroidDataPath, required: true);
        AddDirectoryCheck(checks, "runtime.overlay", "Persistent system overlay upper directory", _settings.OverlayUpperPath, required: true);

        var mounts = _files.ReadAllText("/proc/self/mounts") ?? string.Empty;
        var binderMounted = IsMountTypeAt(mounts, "/dev/binderfs", "binder");
        checks.Add(new DoctorCheck(
            "host.binderfs",
            "BinderFS mount",
            binderMounted,
            Required: true,
            binderMounted ? "/dev/binderfs is mounted as binder." : "BinderFS is not mounted. Required before starting this Android container."));

        foreach (var device in new[] { "binder", "hwbinder", "vndbinder" })
        {
            var path = $"/dev/binderfs/{device}";
            checks.Add(new DoctorCheck(
                $"host.{device}",
                $"Binder device: {device}",
                binderMounted && _files.FileExists(path),
                Required: true,
                _files.FileExists(path) ? path : $"Missing Binder device node: {path}"));
        }

        var securityFsMounted = IsMountTypeAt(mounts, "/sys/kernel/security", "securityfs");
        checks.Add(new DoctorCheck(
            "host.securityfs",
            "SecurityFS mount",
            securityFsMounted,
            Required: true,
            securityFsMounted ? "/sys/kernel/security is mounted as securityfs." : "SecurityFS is not mounted; AppArmor's kernel interface will not be available."));

        var appArmorEnabled = _files.ReadAllText("/sys/module/apparmor/parameters/enabled")?
            .Trim()
            .StartsWith('Y', StringComparison.OrdinalIgnoreCase) == true;
        checks.Add(new DoctorCheck(
            "host.apparmor.kernel",
            "AppArmor kernel support",
            appArmorEnabled,
            Required: true,
            appArmorEnabled ? "The kernel reports AppArmor enabled." : "The kernel does not report AppArmor as enabled."));

        var appArmorFeatures = _files.DirectoryExists("/sys/kernel/security/apparmor/features");
        checks.Add(new DoctorCheck(
            "host.apparmor.features",
            "AppArmor kernel feature interface",
            securityFsMounted && appArmorFeatures,
            Required: true,
            appArmorFeatures ? "AppArmor feature interface is visible." : "Missing /sys/kernel/security/apparmor/features. Mount SecurityFS and check AppArmor support."));

        var appArmorService = _commands.Run(
            "systemctl",
            ["is-active", "--quiet", "apparmor"],
            TimeSpan.FromSeconds(5));
        checks.Add(new DoctorCheck(
            "host.apparmor.service",
            "AppArmor service",
            appArmorService.Success,
            Required: true,
            appArmorService.Success ? "AppArmor service is active." : "AppArmor service is not active. Start it before launching the LXC container."));

        var waylandCheck = _commands.Run(
            "test",
            ["-S", _settings.WaylandSocketPath],
            TimeSpan.FromSeconds(3));
        checks.Add(new DoctorCheck(
            "display.wayland",
            "Wayland socket",
            waylandCheck.Success,
            Required: false,
            waylandCheck.Success
                ? _settings.WaylandSocketPath
                : $"Wayland socket not detected at {_settings.WaylandSocketPath}. Android may start without desktop display integration."));

        return checks;
    }

    private string? FindExecutable(string executable)
    {
        var searchPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;

        foreach (var directory in searchPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var candidate = Path.Combine(directory, executable);
            if (_files.FileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private void AddFileCheck(
        ICollection<DoctorCheck> checks,
        string id,
        string name,
        string path,
        bool required)
    {
        var exists = _files.FileExists(path);
        checks.Add(new DoctorCheck(
            id,
            name,
            exists,
            required,
            exists ? path : $"File is missing: {path}"));
    }

    private void AddDirectoryCheck(
        ICollection<DoctorCheck> checks,
        string id,
        string name,
        string path,
        bool required)
    {
        var exists = _files.DirectoryExists(path);
        checks.Add(new DoctorCheck(
            id,
            name,
            exists,
            required,
            exists ? path : $"Directory is missing: {path}"));
    }

    private static bool IsMountTypeAt(string mounts, string mountPoint, string fileSystemType)
    {
        foreach (var line in mounts.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length >= 3
                && fields[1].Replace("\\040", " ", StringComparison.Ordinal) == mountPoint
                && fields[2] == fileSystemType)
            {
                return true;
            }
        }

        return false;
    }
}
