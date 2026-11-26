namespace APKRunner.Runtime;

public sealed class RuntimeHostPreparer
{
    private readonly ICommandRunner _commands;
    private readonly IRuntimeFileSystem _files;

    public RuntimeHostPreparer(ICommandRunner commands, IRuntimeFileSystem files)
    {
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _files = files ?? throw new ArgumentNullException(nameof(files));
    }

    public RuntimeOperationResult Prepare()
    {
        if (!OperatingSystem.IsLinux())
        {
            return RuntimeOperationResult.Fail(
                "Host preparation is supported only inside Linux/WSL.",
                "Run this command from the Ubuntu WSL distribution, not Windows PowerShell.");
        }

        var details = new List<string>();

        var binderMounts = ReadMounts();
        if (!IsMounted(binderMounts, "/dev/binderfs", "binder"))
        {
            var result = RunSudo("mkdir", ["-p", "/dev/binderfs"], TimeSpan.FromSeconds(10));
            if (!result.Success)
            {
                return CommandFailure("Could not create the BinderFS mount point.", result);
            }

            result = RunSudo("mount", ["-t", "binder", "binder", "/dev/binderfs"], TimeSpan.FromSeconds(15));
            if (!result.Success)
            {
                return CommandFailure("Could not mount BinderFS.", result,
                    "Check that the running WSL kernel has CONFIG_ANDROID_BINDERFS enabled.");
            }

            details.Add("Mounted BinderFS at /dev/binderfs.");
        }
        else
        {
            details.Add("BinderFS is already mounted.");
        }

        var binderDevices = new[] { "binder", "hwbinder", "vndbinder" };
        foreach (var device in binderDevices)
        {
            var path = $"/dev/binderfs/{device}";
            if (!_files.FileExists(path))
            {
                return RuntimeOperationResult.Fail(
                    $"BinderFS device node is missing: {path}",
                    "BinderFS mounted, but the expected device node was not created.");
            }
        }

        var chmod = RunSudo(
            "chmod",
            ["0666", "/dev/binderfs/binder", "/dev/binderfs/hwbinder", "/dev/binderfs/vndbinder"],
            TimeSpan.FromSeconds(10));
        if (!chmod.Success)
        {
            return CommandFailure("Could not set Binder device permissions.", chmod);
        }

        details.Add("Verified binder, hwbinder and vndbinder; set their permissions to 0666.");

        var securityMounts = ReadMounts();
        if (!IsMounted(securityMounts, "/sys/kernel/security", "securityfs"))
        {
            var result = RunSudo("mkdir", ["-p", "/sys/kernel/security"], TimeSpan.FromSeconds(10));
            if (!result.Success)
            {
                return CommandFailure("Could not create the SecurityFS mount point.", result);
            }

            result = RunSudo("mount", ["-t", "securityfs", "securityfs", "/sys/kernel/security"], TimeSpan.FromSeconds(15));
            if (!result.Success)
            {
                return CommandFailure("Could not mount SecurityFS.", result);
            }

            details.Add("Mounted SecurityFS at /sys/kernel/security.");
        }
        else
        {
            details.Add("SecurityFS is already mounted.");
        }

        var appArmorEnabled = _files.ReadAllText("/sys/module/apparmor/parameters/enabled")?
            .Trim()
            .StartsWith("Y", StringComparison.OrdinalIgnoreCase) == true;
        if (!appArmorEnabled)
        {
            return RuntimeOperationResult.Fail(
                "The running kernel does not report AppArmor as enabled.",
                "The controller will not disable AppArmor or bypass the container security profile.");
        }

        if (!_files.DirectoryExists("/sys/kernel/security/apparmor/features"))
        {
            return RuntimeOperationResult.Fail(
                "The AppArmor kernel feature interface is unavailable after mounting SecurityFS.",
                "Expected /sys/kernel/security/apparmor/features. Check the custom WSL kernel's AppArmor configuration and compatibility before starting LXC.",
                "No AppArmor profile was disabled or bypassed.");
        }

        details.Add("AppArmor kernel feature interface is present.");

        var startService = RunSudo(
            "systemctl",
            ["start", "apparmor"],
            TimeSpan.FromSeconds(60));
        if (!startService.Success)
        {
            return CommandFailure(
                "Could not start the AppArmor service.",
                startService,
                "Inspect: sudo journalctl -u apparmor -n 100 --no-pager");
        }

        var active = _commands.Run(
            "systemctl",
            ["is-active", "--quiet", "apparmor"],
            TimeSpan.FromSeconds(5));
        if (!active.Success)
        {
            return RuntimeOperationResult.Fail(
                "The AppArmor service did not become active.",
                active.StandardError,
                active.StandardOutput);
        }

        details.Add("AppArmor service is active.");
        details.Add("Host preparation completed. Android was not started.");

        return RuntimeOperationResult.Ok(
            "WSL host prerequisites prepared successfully.",
            [.. details]);
    }

    private string ReadMounts() => _files.ReadAllText("/proc/self/mounts") ?? string.Empty;

    private CommandResult RunSudo(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout)
    {
        var elevatedArguments = new List<string>(arguments.Count + 2)
        {
            "--",
            executable
        };
        elevatedArguments.AddRange(arguments);
        return _commands.Run("sudo", elevatedArguments, timeout);
    }

    private static RuntimeOperationResult CommandFailure(
        string summary,
        CommandResult result,
        params string[] additionalDetails)
    {
        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.StandardError))
        {
            details.Add(result.StandardError.Trim());
        }
        if (!string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            details.Add(result.StandardOutput.Trim());
        }
        details.AddRange(additionalDetails);
        return RuntimeOperationResult.Fail(summary, [.. details]);
    }

    private static bool IsMounted(string mounts, string mountPoint, string fileSystemType)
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
