using APKRunner.HostProbe.Infrastructure;

namespace APKRunner.HostProbe.Tests.Fakes;

internal sealed class FakeHostSystem : IHostSystem
{
    public bool IsLinux { get; set; } = true;

    public string Architecture { get; set; } = "X64";

    public Dictionary<string, string> EnvironmentVariables { get; } = new(StringComparer.Ordinal);

    public HashSet<string> ExistingPaths { get; } = new(StringComparer.Ordinal);

    public HashSet<string> ExistingDirectories { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string> TextFiles { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, IReadOnlyList<string>> EnumeratedFiles { get; } = new(StringComparer.Ordinal);

    public string? GetEnvironmentVariable(string name) =>
        EnvironmentVariables.TryGetValue(name, out var value) ? value : null;

    public bool PathExists(string path) =>
        ExistingPaths.Contains(path) || ExistingDirectories.Contains(path);

    public bool DirectoryExists(string path) => ExistingDirectories.Contains(path);

    public string? ReadAllText(string path) =>
        TextFiles.TryGetValue(path, out var content) ? content : null;

    public IReadOnlyList<string> GetFiles(string directory, string searchPattern) =>
        EnumeratedFiles.TryGetValue($"{directory}|{searchPattern}", out var files)
            ? files
            : Array.Empty<string>();
}
