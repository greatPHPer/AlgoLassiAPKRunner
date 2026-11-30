using System.ComponentModel;
using System.Diagnostics;

namespace APKRunner.Runtime;

public sealed class ProcessCommandRunner : ICommandRunner
{
    public CommandResult Run(string executable, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        var useAskPass = string.Equals(Path.GetFileName(executable), "sudo", StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SUDO_ASKPASS"));

        if (useAskPass)
        {
            startInfo.ArgumentList.Add("-A");
            foreach (var argument in arguments)
            {
                if (argument is not "-n" and not "-A")
                {
                    startInfo.ArgumentList.Add(argument);
                }
            }
        }
        else
        {
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }
        }

        try
        {
            using var process = new Process { StartInfo = startInfo };

            if (!process.Start())
            {
                return new CommandResult(127, string.Empty, $"Could not start {executable}.");
            }

            var standardOutput = process.StandardOutput.ReadToEndAsync();
            var standardError = process.StandardError.ReadToEndAsync();
            var timeoutMilliseconds = (int)Math.Clamp(timeout.TotalMilliseconds, 1, int.MaxValue);

            if (!process.WaitForExit(timeoutMilliseconds))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // The process exited between the timeout check and Kill.
                }

                process.WaitForExit();
                Task.WaitAll(standardOutput, standardError);

                return new CommandResult(
                    -1,
                    standardOutput.Result,
                    standardError.Result,
                    TimedOut: true);
            }

            Task.WaitAll(standardOutput, standardError);

            return new CommandResult(
                process.ExitCode,
                standardOutput.Result,
                standardError.Result);
        }
        catch (Win32Exception exception)
        {
            return new CommandResult(127, string.Empty, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return new CommandResult(126, string.Empty, exception.Message);
        }
        catch (IOException exception)
        {
            return new CommandResult(126, string.Empty, exception.Message);
        }
    }
}

public sealed class SystemRuntimeFileSystem : IRuntimeFileSystem
{
    public bool FileExists(string path)
    {
        try
        {
            return File.Exists(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public bool DirectoryExists(string path)
    {
        try
        {
            return Directory.Exists(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    public string? ReadAllText(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
