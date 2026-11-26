using System.Text;
using APKRunner.HostProbe.Models;

namespace APKRunner.HostProbe.Services;

public static class HostPreflightFormatter
{
    public static string Format(HostPreflightReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var output = new StringBuilder();
        output.AppendLine("AlgoLassi APK Runner - Linux Host Preflight");
        output.AppendLine($"Readiness: {FormatReadiness(report.Readiness)}");
        output.AppendLine($"Host: {report.Platform} | Architecture: {report.Architecture}");
        output.AppendLine($"Distribution: {report.Distribution}");
        output.AppendLine($"Kernel: {report.KernelRelease}");
        output.AppendLine();

        foreach (var check in report.Checks)
        {
            output.Append('[')
                .Append(check.Status.ToString().ToUpperInvariant())
                .Append("] ")
                .AppendLine(check.Name);
            output.Append("  ")
                .AppendLine(check.Summary);
            output.Append("  Evidence: ")
                .AppendLine(check.Evidence);

            if (!string.IsNullOrWhiteSpace(check.Recommendation))
            {
                output.Append("  Next: ")
                    .AppendLine(check.Recommendation);
            }

            output.AppendLine();
        }

        output.AppendLine("Note: this is a read-only preflight, not proof that an Android runtime can start.");
        output.AppendLine("Device presence is not the same as permission to use the device.");
        return output.ToString().TrimEnd();
    }

    private static string FormatReadiness(ReadinessStatus readiness) =>
        readiness switch
        {
            ReadinessStatus.Ready => "READY",
            ReadinessStatus.NeedsAttention => "NEEDS ATTENTION",
            ReadinessStatus.Blocked => "BLOCKED",
            _ => readiness.ToString().ToUpperInvariant()
        };
}
