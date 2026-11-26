using System.Text.Json;
using System.Text.Json.Serialization;
using APKRunner.HostProbe.Infrastructure;
using APKRunner.HostProbe.Models;
using APKRunner.HostProbe.Services;

var showHelp = args.Contains("--help", StringComparer.Ordinal);
var jsonOutput = args.Contains("--json", StringComparer.Ordinal);
var unknownArguments = args
    .Where(argument => argument is not "--help" and not "--json")
    .ToArray();

if (showHelp)
{
    Console.WriteLine("""
        AlgoLassi APK Runner - Linux Host Preflight

        Usage:
          APKRunner.HostProbe [--json]
          APKRunner.HostProbe --help

        Options:
          --json    Write the report as JSON (schemaVersion 1).
          --help    Show this help.

        The preflight is read-only. It does not mount BinderFS, load kernel
        modules, change permissions, install packages, or start containers.
        """);
    return 0;
}

if (unknownArguments.Length > 0)
{
    Console.Error.WriteLine($"Unknown argument(s): {string.Join(", ", unknownArguments)}");
    Console.Error.WriteLine("Use --help for usage.");
    return 64;
}

var report = new HostPreflightRunner(new LinuxHostSystem()).Run();

if (jsonOutput)
{
    var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };
    jsonOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
    Console.WriteLine(JsonSerializer.Serialize(report, jsonOptions));
}
else
{
    Console.WriteLine(HostPreflightFormatter.Format(report));
}

return report.Readiness == ReadinessStatus.Blocked ? 2 : 0;
