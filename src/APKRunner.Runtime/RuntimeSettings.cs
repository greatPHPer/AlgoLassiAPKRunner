namespace APKRunner.Runtime;

public sealed record RuntimeSettings
{
    public string ContainerName { get; init; } = "apkrunner-android";
    public string LxcConfigPath { get; init; } = "/var/lib/lxc/apkrunner-android/config";
    public string RuntimeRoot { get; init; } = "/home/apkrunner/apkrunner-runtime";
    public string SystemImagePath { get; init; } = "/mnt/c/APKRunnerImages/system.img";
    public string VendorImagePath { get; init; } = "/mnt/c/APKRunnerImages/vendor.img";
    public string WaylandSocketPath { get; init; } = "/mnt/wslg/runtime-dir/wayland-0";
    public string LogPath { get; init; } = "/tmp/apkrunner-lxc.log";
    public int BootTimeoutSeconds { get; init; } = 120;
    public int StopTimeoutSeconds { get; init; } = 120;

    public string RootfsPath => Path.Combine(RuntimeRoot, "rootfs");
    public string AndroidDataPath => Path.Combine(RuntimeRoot, "data");
    public string OverlayUpperPath => Path.Combine(RuntimeRoot, "overlay", "system", "upper");

    public static RuntimeSettings FromEnvironment()
    {
        var containerName = Get("APK_RUNNER_LXC_NAME", "apkrunner-android");
        var home = Get("HOME", "/home/apkrunner");
        var runtimeRoot = Get("APK_RUNNER_RUNTIME_ROOT", Path.Combine(home, "apkrunner-runtime"));
        var xdgRuntime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var waylandDisplay = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");

        var defaultWaylandSocket = !string.IsNullOrWhiteSpace(xdgRuntime)
            && !string.IsNullOrWhiteSpace(waylandDisplay)
                ? Path.Combine(xdgRuntime, waylandDisplay)
                : "/mnt/wslg/runtime-dir/wayland-0";

        return new RuntimeSettings
        {
            ContainerName = containerName,
            LxcConfigPath = Get("APK_RUNNER_LXC_CONFIG", $"/var/lib/lxc/{containerName}/config"),
            RuntimeRoot = runtimeRoot,
            SystemImagePath = Get("APK_RUNNER_SYSTEM_IMAGE", "/mnt/c/APKRunnerImages/system.img"),
            VendorImagePath = Get("APK_RUNNER_VENDOR_IMAGE", "/mnt/c/APKRunnerImages/vendor.img"),
            WaylandSocketPath = Get("APK_RUNNER_WAYLAND_SOCKET", defaultWaylandSocket),
            LogPath = Get("APK_RUNNER_LXC_LOG", "/tmp/apkrunner-lxc.log"),
            BootTimeoutSeconds = GetPositiveInt("APK_RUNNER_BOOT_TIMEOUT_SECONDS", 120),
            StopTimeoutSeconds = GetPositiveInt("APK_RUNNER_STOP_TIMEOUT_SECONDS", 120)
        };
    }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(ContainerName)
            || ContainerName.Any(character => !(char.IsAsciiLetterOrDigit(character)
                || character is '-' or '_' or '.')))
        {
            errors.Add("The LXC container name may contain only letters, numbers, dot, underscore, and hyphen.");
        }

        if (BootTimeoutSeconds is < 10 or > 600)
        {
            errors.Add("Boot timeout must be between 10 and 600 seconds.");
        }

        if (StopTimeoutSeconds is < 10 or > 600)
        {
            errors.Add("Stop timeout must be between 10 and 600 seconds.");
        }

        foreach (var (name, value) in new[]
        {
            (nameof(LxcConfigPath), LxcConfigPath),
            (nameof(RuntimeRoot), RuntimeRoot),
            (nameof(SystemImagePath), SystemImagePath),
            (nameof(VendorImagePath), VendorImagePath),
            (nameof(WaylandSocketPath), WaylandSocketPath),
            (nameof(LogPath), LogPath)
        })
        {
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value))
            {
                errors.Add($"{name} must be a fully qualified path.");
            }
        }

        return errors;
    }

    private static string Get(string name, string fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static int GetPositiveInt(string name, int fallback)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return int.TryParse(value, out var parsed) && parsed > 0 ? parsed : fallback;
    }
}
