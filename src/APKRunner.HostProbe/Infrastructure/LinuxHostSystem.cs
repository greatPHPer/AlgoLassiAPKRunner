using System.Runtime.InteropServices;

namespace APKRunner.HostProbe.Infrastructure;

/// <summary>
/// Read-only host adapter. It never mounts filesystems, creates devices, changes
/// permissions, loads modules, or executes external commands.
/// </summary>
public sealed class LinuxHostSystem : IHostSystem
{
    private readonly string _rootPath;

    public LinuxHostSystem(string rootPath = "/")
    {
        _rootPath = Path.GetFullPath(rootPath);
    }

    public bool IsLinux => OperatingSystem.IsLinux();

    public string Architecture => RuntimeInformation.ProcessArchitecture.ToString();

    public string? GetEnvironmentVariable(string name) =>
        Environment.GetEnvironmentVariable(name);

    public bool PathExists(string path)
    {
        try
        {
            var physicalPath = MapPath(path);
            return File.Exists(physicalPath) || Directory.Exists(physicalPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public bool DirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(MapPath(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public string? ReadAllText(string path)
    {
        try
        {
            var physicalPath = MapPath(path);
            return File.Exists(physicalPath) ? File.ReadAllText(physicalPath) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    public IReadOnlyList<string> GetFiles(string directory, string searchPattern)
    {
        try
        {
            var physicalDirectory = MapPath(directory);
            return Directory.Exists(physicalDirectory)
                ? Directory.GetFiles(physicalDirectory, searchPattern)
                    .Select(file => Path.GetFileName(file))
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Select(name => $"{directory.TrimEnd('/')}/{name}")
                    .ToArray()
                : Array.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Array.Empty<string>();
        }
    }

    private string MapPath(string linuxPath)
    {
        if (string.IsNullOrWhiteSpace(linuxPath))
        {
            throw new ArgumentException("A non-empty absolute Linux path is required.", nameof(linuxPath));
        }

        var relativePath = linuxPath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        return Path.Combine(_rootPath, relativePath);
    }
}
