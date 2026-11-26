namespace APKRunner.HostProbe.Models;

public enum CheckStatus
{
    Pass,
    Warning,
    Fail,
    Unknown
}

public enum ReadinessStatus
{
    Ready,
    NeedsAttention,
    Blocked
}

public sealed record HostCheck(
    string Id,
    string Name,
    CheckStatus Status,
    string Summary,
    string Evidence,
    bool RequiredForMvp,
    string Recommendation);

public sealed record HostPreflightReport(
    int SchemaVersion,
    DateTimeOffset GeneratedAtUtc,
    string Platform,
    string Architecture,
    string Distribution,
    string KernelRelease,
    ReadinessStatus Readiness,
    IReadOnlyList<HostCheck> Checks);
