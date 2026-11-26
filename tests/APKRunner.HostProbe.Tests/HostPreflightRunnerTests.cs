using Xunit;
using APKRunner.HostProbe.Models;
using APKRunner.HostProbe.Services;
using APKRunner.HostProbe.Tests.Fakes;

namespace APKRunner.HostProbe.Tests;

public sealed class HostPreflightRunnerTests
{
    [Fact]
    public void FullyProvisionedX64LinuxHost_ReportsReady()
    {
        var system = CreateReadySystem();

        var report = new HostPreflightRunner(system).Run();

        Assert.Equal(ReadinessStatus.Ready, report.Readiness);
        Assert.All(report.Checks, check => Assert.Equal(CheckStatus.Pass, check.Status));
        Assert.Equal("Ubuntu 26.04", report.Distribution);
        Assert.Equal("6.16.0-test", report.KernelRelease);
    }

    [Fact]
    public void BinderFilesystemWithoutDeviceNodes_ReportsWarningNotPass()
    {
        var system = CreateReadySystem();
        system.ExistingPaths.Remove("/dev/binder");
        system.ExistingPaths.Remove("/dev/hwbinder");
        system.ExistingPaths.Remove("/dev/vndbinder");
        system.TextFiles["/proc/filesystems"] = "nodev\tsysfs\nnodev\tbinder\n";

        var report = new HostPreflightRunner(system).Run();
        var binderCheck = Assert.Single(report.Checks, check => check.Id == "android.binder");

        Assert.Equal(CheckStatus.Warning, binderCheck.Status);
        Assert.Equal(ReadinessStatus.NeedsAttention, report.Readiness);
        Assert.Contains("no module was loaded", binderCheck.Recommendation, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnsupportedArchitecture_BlocksInitialMvp()
    {
        var system = CreateReadySystem();
        system.Architecture = "Arm64";

        var report = new HostPreflightRunner(system).Run();
        var architectureCheck = Assert.Single(report.Checks, check => check.Id == "cpu.architecture");

        Assert.Equal(CheckStatus.Fail, architectureCheck.Status);
        Assert.True(architectureCheck.RequiredForMvp);
        Assert.Equal(ReadinessStatus.Blocked, report.Readiness);
    }

    [Fact]
    public void NonLinuxHost_IsBlockedWithoutPretendingItIsLinux()
    {
        var system = CreateReadySystem();
        system.IsLinux = false;

        var report = new HostPreflightRunner(system).Run();
        var platformCheck = Assert.Single(report.Checks, check => check.Id == "platform.linux");

        Assert.Equal("Non-Linux", report.Platform);
        Assert.Equal(CheckStatus.Fail, platformCheck.Status);
        Assert.Equal(ReadinessStatus.Blocked, report.Readiness);
    }

    [Fact]
    public void DisabledUserNamespaces_ProducesActionableWarning()
    {
        var system = CreateReadySystem();
        system.TextFiles["/proc/sys/user/max_user_namespaces"] = "0";

        var report = new HostPreflightRunner(system).Run();
        var namespaceCheck = Assert.Single(report.Checks, check => check.Id == "container.namespaces");

        Assert.Equal(CheckStatus.Warning, namespaceCheck.Status);
        Assert.Contains("namespace", namespaceCheck.Recommendation, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ReadinessStatus.NeedsAttention, report.Readiness);
    }

    [Fact]
    public void ExplicitlyDisabledUnprivilegedUserNamespaces_ProducesWarning()
    {
        var system = CreateReadySystem();
        system.TextFiles["/proc/sys/kernel/unprivileged_userns_clone"] = "0";

        var report = new HostPreflightRunner(system).Run();
        var namespaceCheck = Assert.Single(report.Checks, check => check.Id == "container.namespaces");

        Assert.Equal(CheckStatus.Warning, namespaceCheck.Status);
        Assert.Contains("disabled", namespaceCheck.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ReadinessStatus.NeedsAttention, report.Readiness);
    }

    [Fact]
    public void MissingDisplayAndGpu_DoNotBlockHostPreflight()
    {
        var system = CreateReadySystem();
        system.EnvironmentVariables.Remove("WAYLAND_DISPLAY");
        system.EnvironmentVariables.Remove("DISPLAY");
        system.EnumeratedFiles.Remove("/dev/dri|renderD*");
        system.EnumeratedFiles.Remove("/dev/dri|card*");

        var report = new HostPreflightRunner(system).Run();

        Assert.Equal(ReadinessStatus.NeedsAttention, report.Readiness);
        Assert.Equal(CheckStatus.Warning, Assert.Single(report.Checks, c => c.Id == "display.session").Status);
        Assert.Equal(CheckStatus.Warning, Assert.Single(report.Checks, c => c.Id == "graphics.dri").Status);
        Assert.DoesNotContain(report.Checks, c => c.RequiredForMvp && c.Status == CheckStatus.Fail);
    }

    [Fact]
    public void MissingOsReleaseAndKernelFiles_AreReportedAsUnknown()
    {
        var system = CreateReadySystem();
        system.TextFiles.Remove("/etc/os-release");
        system.TextFiles.Remove("/proc/sys/kernel/osrelease");

        var report = new HostPreflightRunner(system).Run();

        Assert.Equal("Unknown", report.Distribution);
        Assert.Equal("Unknown", report.KernelRelease);
        Assert.Equal(CheckStatus.Unknown, Assert.Single(report.Checks, c => c.Id == "os.distribution").Status);
        Assert.Equal(CheckStatus.Unknown, Assert.Single(report.Checks, c => c.Id == "kernel.release").Status);
        Assert.Equal(ReadinessStatus.NeedsAttention, report.Readiness);
    }

    private static FakeHostSystem CreateReadySystem()
    {
        var system = new FakeHostSystem();

        system.TextFiles["/etc/os-release"] = """
            NAME="Ubuntu"
            PRETTY_NAME="Ubuntu 26.04"
            ID=ubuntu
            VERSION_ID="26.04"
            """;
        system.TextFiles["/proc/sys/kernel/osrelease"] = "6.16.0-test";
        system.TextFiles["/proc/filesystems"] = "nodev\tsysfs\nnodev\tbinder\n";
        system.TextFiles["/proc/sys/user/max_user_namespaces"] = "15000";
        system.TextFiles["/proc/sys/kernel/unprivileged_userns_clone"] = "1";
        system.TextFiles["/sys/fs/cgroup/cgroup.controllers"] = "cpuset cpu io memory pids";
        
        foreach (var name in new[] { "user", "mnt", "pid", "net", "ipc", "uts" })
        {
            system.ExistingPaths.Add($"/proc/self/ns/{name}");
        }

        foreach (var path in new[]
        {
            "/dev/binder",
            "/dev/hwbinder",
            "/dev/vndbinder",
            "/sys/fs/cgroup/cgroup.controllers",
            "/usr/bin/lxc-start",
            "/usr/bin/lxc-info"
        })
        {
            system.ExistingPaths.Add(path);
        }

        system.ExistingDirectories.Add("/sys/fs/cgroup");
        system.EnvironmentVariables["PATH"] = "/usr/bin:/bin";
        system.EnvironmentVariables["WAYLAND_DISPLAY"] = "wayland-0";
        system.EnvironmentVariables["XDG_SESSION_TYPE"] = "wayland";
        system.EnumeratedFiles["/dev/dri|renderD*"] = ["/dev/dri/renderD128"];
        system.EnumeratedFiles["/dev/dri|card*"] = ["/dev/dri/card0"];

        return system;
    }
}
