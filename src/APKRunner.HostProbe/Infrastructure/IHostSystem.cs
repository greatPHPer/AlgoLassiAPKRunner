namespace APKRunner.HostProbe.Infrastructure;

/// <summary>
/// Read-only access to host facts required by the preflight. Paths passed to this
/// interface are Linux-style absolute paths, which also makes the implementation
/// straightforward to test against a fixture root.
/// </summary>
public interface IHostSystem
{
    bool IsLinux { get; }

    string Architecture { get; }

    string? GetEnvironmentVariable(string name);

    bool PathExists(string path);

    bool DirectoryExists(string path);

    string? ReadAllText(string path);

    IReadOnlyList<string> GetFiles(string directory, string searchPattern);
}
