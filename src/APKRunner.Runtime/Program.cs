using APKRunner.Runtime;

const int UsageError = 64;
const int OperationFailed = 2;

var command = args.FirstOrDefault()?.ToLowerInvariant();
var remaining = args.Skip(1).ToArray();

if (command is null or "--help" or "-h" or "help")
{
    PrintHelp();
    return 0;
}

if (remaining.Any(argument => argument is "--help" or "-h"))
{
    PrintHelp();
    return 0;
}

var settings = RuntimeSettings.FromEnvironment();
var validationErrors = settings.Validate();
if (validationErrors.Count > 0)
{
    Console.Error.WriteLine("Invalid APK Runner runtime settings:");
    foreach (var error in validationErrors)
    {
        Console.Error.WriteLine($"  - {error}");
    }
    return UsageError;
}

var controller = new RuntimeController(
    settings,
    new ProcessCommandRunner(),
    new SystemRuntimeFileSystem());

switch (command)
{
    case "prepare-host":
        return PrintResult(controller.PrepareHost());

    case "doctor":
        var checks = controller.Doctor();
        foreach (var check in checks)
        {
            var status = check.Passed ? "PASS" : check.Required ? "FAIL" : "WARN";
            Console.WriteLine($"[{status}] {check.Name}");
            Console.WriteLine($"       {check.Details}");
        }

        var failed = checks.Any(check => check.Required && !check.Passed);
        Console.WriteLine();
        Console.WriteLine(failed
            ? "Runtime readiness: BLOCKED. No system changes were made."
            : "Runtime readiness: prerequisites detected. This is not a guarantee that Android will boot.");
        return failed ? OperationFailed : 0;

    case "status":
        return PrintResult(controller.Status());

    case "start":
        return PrintResult(controller.Start());

    case "stop":
        return PrintResult(controller.Stop());

    case "logs":
        var lineCount = 100;
        if (remaining.Length == 2
            && remaining[0] == "--lines"
            && int.TryParse(remaining[1], out var parsedLines))
        {
            lineCount = parsedLines;
        }
        else if (remaining.Length > 0)
        {
            Console.Error.WriteLine("Usage: APKRunner.Runtime logs [--lines 100]");
            return UsageError;
        }

        return PrintResult(controller.Logs(lineCount));

    default:
        Console.Error.WriteLine($"Unknown command: {command}");
        PrintHelp();
        return UsageError;
}

static int PrintResult(RuntimeOperationResult result)
{
    Console.WriteLine(result.Summary);
    foreach (var detail in result.Details)
    {
        Console.WriteLine($"  {detail}");
    }

    return result.Success ? 0 : OperationFailed;
}

static void PrintHelp()
{
    Console.WriteLine("""
        AlgoLassi APK Runner - Android Runtime Controller

        Usage:
          APKRunner.Runtime doctor
          APKRunner.Runtime prepare-host
          APKRunner.Runtime status
          APKRunner.Runtime start
          APKRunner.Runtime stop
          APKRunner.Runtime logs [--lines 100]
          APKRunner.Runtime --help

        Commands:
          doctor   Read-only checks for the configured Android runtime.
          prepare-host  Explicitly mount BinderFS/SecurityFS and start AppArmor.
          status   Show LXC state and Android boot readiness.
          start    Start LXC and wait for sys.boot_completed=1.
          stop     Gracefully stop the Android container.
          logs     Show the tail of the configured LXC log.

        prepare-host performs explicit host setup: it mounts BinderFS and
        SecurityFS, sets Binder device permissions, and starts AppArmor.
        It never disables AppArmor, starts Android, or downloads images.

        Environment overrides:
          APK_RUNNER_LXC_NAME
          APK_RUNNER_LXC_CONFIG
          APK_RUNNER_RUNTIME_ROOT
          APK_RUNNER_SYSTEM_IMAGE
          APK_RUNNER_VENDOR_IMAGE
          APK_RUNNER_WAYLAND_SOCKET
          APK_RUNNER_LXC_LOG
          APK_RUNNER_BOOT_TIMEOUT_SECONDS
          APK_RUNNER_STOP_TIMEOUT_SECONDS
        """);
}
