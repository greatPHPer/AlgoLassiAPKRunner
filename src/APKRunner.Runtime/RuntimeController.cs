using System.Diagnostics;

namespace APKRunner.Runtime;

public sealed class RuntimeController
{
    private readonly RuntimeSettings _settings;
    private readonly ICommandRunner _commands;
    private readonly IRuntimeFileSystem _files;
    private readonly RuntimeDoctor _doctor;
    private readonly RuntimeHostPreparer _hostPreparer;

    public RuntimeController(
        RuntimeSettings settings,
        ICommandRunner commands,
        IRuntimeFileSystem files)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _files = files ?? throw new ArgumentNullException(nameof(files));
        _doctor = new RuntimeDoctor(settings, commands, files);
        _hostPreparer = new RuntimeHostPreparer(commands, files);
    }

    public IReadOnlyList<DoctorCheck> Doctor() => _doctor.Run();

    public RuntimeOperationResult PrepareHost() => _hostPreparer.Prepare();

    public RuntimeOperationResult Status()
    {
        var state = GetContainerState();
        if (state is null)
        {
            return RuntimeOperationResult.Fail(
                "Could not query the Android container state.",
                "The LXC query is executed through sudo. Check sudo authorization and the LXC configuration.");
        }

        var details = new List<string> { $"Container: {_settings.ContainerName}", $"State: {state}" };

        if (state.Equals("RUNNING", StringComparison.OrdinalIgnoreCase))
        {
            var boot = GetBootProperty();
            details.Add($"Android sys.boot_completed: {boot ?? "unavailable"}");
        }

        return RuntimeOperationResult.Ok("Android runtime status retrieved.", [.. details]);
    }

    public RuntimeOperationResult Start()
    {
        var configurationErrors = _settings.Validate();
        if (configurationErrors.Count > 0)
        {
            return RuntimeOperationResult.Fail("Runtime configuration is invalid.", [.. configurationErrors]);
        }

        var currentState = GetContainerState();
        if (currentState?.Equals("RUNNING", StringComparison.OrdinalIgnoreCase) == true)
        {
            var boot = GetBootProperty();
            return boot == "1"
                ? RuntimeOperationResult.Ok("Android runtime is already running and ready.", $"Container: {_settings.ContainerName}")
                : RuntimeOperationResult.Fail("The container is running but Android is not ready yet.", $"sys.boot_completed={boot ?? "unavailable"}");
        }

        var blockedChecks = Doctor()
            .Where(check => check.Required && !check.Passed)
            .ToArray();

        if (blockedChecks.Length > 0)
        {
            return RuntimeOperationResult.Fail(
                "Android runtime start was blocked by missing host prerequisites.",
                [.. blockedChecks.Select(check => $"{check.Name}: {check.Details}"),
                 "Run 'APKRunner.Runtime doctor' and restore the listed prerequisites. No host settings were changed."]);
        }

        var start = RunLxc(
            "lxc-start",
            ["-n", _settings.ContainerName, "-d", "-l", "INFO", "-o", _settings.LogPath],
            TimeSpan.FromSeconds(30));

        if (!start.Success)
        {
            return RuntimeOperationResult.Fail(
                "LXC failed to start the Android container.",
                start.StandardError,
                start.StandardOutput,
                $"LXC log: {_settings.LogPath}");
        }

        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < TimeSpan.FromSeconds(_settings.BootTimeoutSeconds))
        {
            var state = GetContainerState();
            if (state?.Equals("RUNNING", StringComparison.OrdinalIgnoreCase) == true)
            {
                if (GetBootProperty() == "1")
                {
                    return RuntimeOperationResult.Ok(
                        "Android runtime started and reported sys.boot_completed=1.",
                        $"Container: {_settings.ContainerName}",
                        $"LXC log: {_settings.LogPath}");
                }
            }

            Thread.Sleep(TimeSpan.FromSeconds(2));
        }

        return RuntimeOperationResult.Fail(
            $"Android did not become ready within {_settings.BootTimeoutSeconds} seconds.",
            $"Last container state: {GetContainerState() ?? "unknown"}",
            $"LXC log: {_settings.LogPath}");
    }

    public RuntimeOperationResult Stop()
    {
        var state = GetContainerState();
        if (state is null)
        {
            return RuntimeOperationResult.Fail(
                "Could not query the Android container state.",
                "The LXC query is executed through sudo. Check sudo authorization and the LXC configuration.");
        }

        if (state.Equals("STOPPED", StringComparison.OrdinalIgnoreCase))
        {
            return RuntimeOperationResult.Ok("Android container is already stopped.");
        }

        var stop = RunLxc(
            "lxc-stop",
            ["-n", _settings.ContainerName, "--timeout", _settings.StopTimeoutSeconds.ToString()],
            TimeSpan.FromSeconds(_settings.StopTimeoutSeconds + 15));

        if (!stop.Success)
        {
            return RuntimeOperationResult.Fail(
                "LXC could not stop the Android container cleanly.",
                stop.StandardError,
                stop.StandardOutput);
        }

        var finalState = GetContainerState();
        return finalState?.Equals("STOPPED", StringComparison.OrdinalIgnoreCase) == true
            ? RuntimeOperationResult.Ok("Android container stopped cleanly.")
            : RuntimeOperationResult.Fail(
                "LXC stop command returned, but the container is not confirmed stopped.",
                $"Current state: {finalState ?? "unknown"}");
    }

    public RuntimeOperationResult Logs(int lineCount = 100)
    {
        if (lineCount is < 1 or > 1000)
        {
            return RuntimeOperationResult.Fail("Log line count must be between 1 and 1000.");
        }

        // LXC is started through sudo and its diagnostic log may be root-owned.
        // Read it through sudo as well so an ordinary user's File.ReadAllText
        // does not misreport an inaccessible file as missing.
        var result = _commands.Run(
            "sudo",
            ["--", "tail", "-n", lineCount.ToString(), _settings.LogPath],
            TimeSpan.FromSeconds(10));

        if (!result.Success)
        {
            return RuntimeOperationResult.Fail(
                "Could not read the LXC log file.",
                $"Expected path: {_settings.LogPath}",
                result.StandardError.Trim(),
                result.StandardOutput.Trim());
        }

        var tail = result.StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .ToArray();

        return RuntimeOperationResult.Ok(
            $"Showing the last {tail.Length} lines from {_settings.LogPath}.",
            tail);
    }

    private CommandResult RunLxc(
        string executable,
        IReadOnlyList<string> arguments,
        TimeSpan timeout)
    {
        // LXC keeps its container metadata under /var/lib/lxc. Invoke its
        // management commands through sudo while keeping the CLI itself
        // running as the normal WSL user.
        var elevatedArguments = new List<string>(arguments.Count + 2)
        {
            "--",
            executable
        };
        elevatedArguments.AddRange(arguments);

        return _commands.Run("sudo", elevatedArguments, timeout);
    }

    private string? GetContainerState()
    {
        var result = RunLxc(
            "lxc-info",
            ["-n", _settings.ContainerName, "-sH"],
            TimeSpan.FromSeconds(8));

        if (!result.Success)
        {
            return null;
        }

        var state = result.StandardOutput.Trim();
        return string.IsNullOrWhiteSpace(state) ? null : state;
    }

    private string? GetBootProperty()
    {
        var result = RunLxc(
            "lxc-attach",
            ["-n", _settings.ContainerName, "--", "/system/bin/getprop", "sys.boot_completed"],
            TimeSpan.FromSeconds(10));

        return result.Success ? result.StandardOutput.Trim() : null;
    }
}
