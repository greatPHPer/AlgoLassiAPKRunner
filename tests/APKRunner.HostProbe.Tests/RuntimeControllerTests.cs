using APKRunner.Runtime;
using Xunit;

namespace APKRunner.HostProbe.Tests;

public sealed class RuntimeControllerTests
{
    [Fact]
    public void Status_QueriesLxcThroughSudo()
    {
        var commands = new FakeCommandRunner(
            new CommandResult(0, "STOPPED\n", string.Empty));
        var controller = CreateController(commands);

        var result = controller.Status();

        Assert.True(result.Success);
        Assert.Contains(result.Details, detail => detail == "State: STOPPED");
        var call = Assert.Single(commands.Calls);
        Assert.Equal("sudo", call.Executable);
        Assert.Equal(
            new[] { "--", "lxc-info", "-n", "apkrunner-android", "-sH" },
            call.Arguments);
    }

    [Fact]
    public void Status_WhenRunning_QueriesBootPropertyThroughSudo()
    {
        var commands = new FakeCommandRunner(
            new CommandResult(0, "RUNNING\n", string.Empty),
            new CommandResult(0, "1\n", string.Empty));
        var controller = CreateController(commands);

        var result = controller.Status();

        Assert.True(result.Success);
        Assert.Contains(result.Details, detail => detail == "Android sys.boot_completed: 1");
        Assert.Equal(2, commands.Calls.Count);
        Assert.All(commands.Calls, call => Assert.Equal("sudo", call.Executable));
        Assert.Equal(
            new[] { "--", "lxc-attach", "-n", "apkrunner-android", "--", "/system/bin/getprop", "sys.boot_completed" },
            commands.Calls[1].Arguments);
    }

    [Fact]
    public void Stop_UsesSudoForStateStopAndFinalStateQueries()
    {
        var commands = new FakeCommandRunner(
            new CommandResult(0, "RUNNING\n", string.Empty),
            new CommandResult(0, string.Empty, string.Empty),
            new CommandResult(0, "STOPPED\n", string.Empty));
        var controller = CreateController(commands);

        var result = controller.Stop();

        Assert.True(result.Success);
        Assert.Equal("Android container stopped cleanly.", result.Summary);
        Assert.Equal(3, commands.Calls.Count);
        Assert.All(commands.Calls, call => Assert.Equal("sudo", call.Executable));
        Assert.Equal(
            new[] { "--", "lxc-stop", "-n", "apkrunner-android", "--timeout", "120" },
            commands.Calls[1].Arguments);
    }

    [Fact]
    public void Logs_ReadsRootOwnedLxcLogThroughSudo()
    {
        var commands = new FakeCommandRunner(
            new CommandResult(0, "line one\nline two\n", string.Empty));
        var controller = CreateController(commands);

        var result = controller.Logs(2);

        Assert.True(result.Success);
        Assert.Contains(result.Details, detail => detail == "line one");
        Assert.Contains(result.Details, detail => detail == "line two");
        var call = Assert.Single(commands.Calls);
        Assert.Equal("sudo", call.Executable);
        Assert.Equal(
            new[] { "--", "tail", "-n", "2", "/tmp/apkrunner-lxc.log" },
            call.Arguments);
    }

    private static RuntimeController CreateController(FakeCommandRunner commands) =>
        new(new RuntimeSettings(), commands, new FakeRuntimeFileSystem());

    private sealed class FakeCommandRunner : ICommandRunner
    {
        private readonly Queue<CommandResult> _results;

        public FakeCommandRunner(params CommandResult[] results)
        {
            _results = new Queue<CommandResult>(results);
        }

        public List<CommandCall> Calls { get; } = [];

        public CommandResult Run(
            string executable,
            IReadOnlyList<string> arguments,
            TimeSpan timeout)
        {
            Calls.Add(new CommandCall(executable, arguments.ToArray(), timeout));
            return _results.Count > 0
                ? _results.Dequeue()
                : new CommandResult(127, string.Empty, "No fake result was configured.");
        }
    }

    private sealed record CommandCall(
        string Executable,
        IReadOnlyList<string> Arguments,
        TimeSpan Timeout);

    private sealed class FakeRuntimeFileSystem : IRuntimeFileSystem
    {
        public bool FileExists(string path) => false;
        public bool DirectoryExists(string path) => false;
        public string? ReadAllText(string path) => null;
    }
}
