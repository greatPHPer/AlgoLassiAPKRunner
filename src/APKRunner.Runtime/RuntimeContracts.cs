namespace APKRunner.Runtime;

public sealed record CommandResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut = false)
{
    public bool Success => ExitCode == 0 && !TimedOut;
}

public interface ICommandRunner
{
    CommandResult Run(string executable, IReadOnlyList<string> arguments, TimeSpan timeout);
}

public interface IRuntimeFileSystem
{
    bool FileExists(string path);
    bool DirectoryExists(string path);
    string? ReadAllText(string path);
}

public sealed record DoctorCheck(
    string Id,
    string Name,
    bool Passed,
    bool Required,
    string Details);

public sealed record RuntimeOperationResult(
    bool Success,
    string Summary,
    IReadOnlyList<string> Details)
{
    public static RuntimeOperationResult Ok(string summary, params string[] details) =>
        new(true, summary, details);

    public static RuntimeOperationResult Fail(string summary, params string[] details) =>
        new(false, summary, details);
}
