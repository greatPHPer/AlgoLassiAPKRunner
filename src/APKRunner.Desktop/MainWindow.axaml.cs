using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using APKRunner.Desktop.Services;

namespace APKRunner.Desktop;

public sealed partial class MainWindow : Window
{
    private readonly string _repositoryRoot;
    private readonly bool _nativeLinuxHost;
    private string? _selectedApkPath;
    private string? _selectedPackageName;
    private bool _busy;
    private SudoAskPassServer? _sudoAskPassServer;

    public MainWindow()
    {
        InitializeComponent();
        _repositoryRoot = FindRepositoryRoot();
        _nativeLinuxHost = IsNativeLinuxHost();
        Opened += async (_, _) => await RefreshStatusAsync();
        AppendLog("APK Runner desktop control panel started.");
        AppendLog($"Host backend: {(_nativeLinuxHost ? "native Linux / Waydroid" : "WSL2 / LXC")}");
        AppendLog($"Repository: {_repositoryRoot}");
    }

    private async void ChooseApk_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            var selected = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Choose an Android APK",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("Android application package")
                    {
                        Patterns = ["*.apk"]
                    }
                ]
            });

            if (selected.Count == 0)
            {
                return;
            }

            var path = selected[0].Path.LocalPath;
            if (!File.Exists(path) || !string.Equals(Path.GetExtension(path), ".apk", StringComparison.OrdinalIgnoreCase))
            {
                AppendLog("The selected file is not a readable .apk file.");
                return;
            }

            var packageName = ApkPackageReader.ReadPackageName(path);
            _selectedApkPath = path;
            _selectedPackageName = packageName;
            SelectedApkText.Text = Path.GetFileName(path);
            PackageText.Text = $"Package: {packageName}";
            InstallLaunchButton.IsEnabled = true;
            AppendLog($"Selected: {path}");
            AppendLog($"Detected Android package: {packageName}");
        }
        catch (Exception ex)
        {
            AppendLog($"Could not read the selected APK: {ex.Message}");
        }
    }

    private async void StartRuntime_Click(object? sender, RoutedEventArgs e)
    {
        await RunBusyOperationAsync("Starting Android in app-window mode…", async () =>
        {
            if (!await EnsureSudoAuthorizationAsync())
            {
                return;
            }

            var result = await RunScriptAsync("start-apk-runner-session.sh");
            if (!result.Success)
            {
                AppendLog("Android startup did not complete. Review the output above.");
                return;
            }

            AppendLog("Android is ready for individual app windows.");
            await RefreshStatusAsync();
        });
    }

    private async void StopRuntime_Click(object? sender, RoutedEventArgs e)
    {
        await RunBusyOperationAsync("Stopping Android…", async () =>
        {
            if (!await EnsureSudoAuthorizationAsync())
            {
                return;
            }

            var result = await RunScriptAsync("stop-runtime.sh");
            if (result.Success)
            {
                AppendLog("Android stopped. Persistent data and filesystem mounts were retained.");
            }
            await RefreshStatusAsync();
        });
    }

    private async void InstallLaunch_Click(object? sender, RoutedEventArgs e)
    {
        if (_selectedApkPath is null || _selectedPackageName is null)
        {
            return;
        }

        var apkPath = _selectedApkPath;
        var packageName = _selectedPackageName;

        await RunBusyOperationAsync($"Installing {Path.GetFileName(apkPath)}…", async () =>
        {
            if (!await EnsureSudoAuthorizationAsync())
            {
                return;
            }

            var status = await GetRuntimeStatusAsync();
            if (!status.Running || !status.BootCompleted || !status.AppOnlyEnabled)
            {
                AppendLog("Android is not ready in app-window mode. Start Android first.");
                RuntimeStatusText.Text = "Not ready — start Android";
                return;
            }

            AppendLog($"Installing {packageName}…");
            var install = await RunScriptAsync("install-apk.sh", apkPath);
            if (!install.Success)
            {
                AppendLog("APK installation failed. The Android package manager output is shown above.");
                return;
            }

            AppendLog($"Installation succeeded: {packageName}");
            AppendLog($"Launching {packageName}…");
            var launch = await RunScriptAsync("launch-apk.sh", packageName);
            if (launch.Success)
            {
                AppendLog($"Application window opened: {packageName}");
            }
            else
            {
                AppendLog("The APK installed successfully, but its application window was not confirmed.");
            }

            await RefreshStatusAsync();
        });
    }

    private async void RefreshStatus_Click(object? sender, RoutedEventArgs e) =>
        await RefreshStatusAsync();

    private async Task RunBusyOperationAsync(string caption, Func<Task> operation)
    {
        if (_busy)
        {
            return;
        }

        SetBusy(true);
        RuntimeStatusText.Text = caption;
        try
        {
            await operation();
        }
        catch (Exception ex)
        {
            AppendLog($"Operation failed: {ex.Message}");
            RuntimeStatusText.Text = "Operation failed — inspect activity log";
        }
        finally
        {
            await EndSudoAuthorizationAsync();
            SetBusy(false);
        }
    }

    private async Task RefreshStatusAsync()
    {
        try
        {
            var status = await GetRuntimeStatusAsync();
            RuntimeStatusText.Text = status.Running
                ? status.BootCompleted ? "Running · Android ready" : "Running · Android booting"
                : status.Available ? "Stopped" : "Unavailable";
            RuntimeDetailsText.Text = status.Running
                ? $"Container: {status.ContainerState} · App-only windows: {(status.AppOnlyEnabled ? "enabled" : "disabled")} · Open windows: {status.OpenWindows ?? "unknown"}"
                : status.Available
                    ? "Android is stopped. Start it to install and launch APKs."
                    : status.Details ?? "Could not query LXC. Check the activity log and sudo session.";
        }
        catch (Exception ex)
        {
            RuntimeStatusText.Text = "Status unavailable";
            RuntimeDetailsText.Text = ex.Message;
        }
    }

    private async Task<bool> EnsureSudoAuthorizationAsync()
    {
        if (_sudoAskPassServer is not null)
        {
            return true;
        }

        var helperPath = GetSudoAskPassHelperPath();
        if (!File.Exists(helperPath))
        {
            AppendLog($"Sudo askpass helper is missing: {helperPath}");
            return false;
        }

        if (!OperatingSystem.IsLinux())
        {
            AppendLog("In-app sudo authorization is available only on Linux/WSL2.");
            return false;
        }

        try
        {
            File.SetUnixFileMode(
                helperPath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            AppendLog($"Could not make the temporary sudo askpass helper executable: {ex.Message}");
            return false;
        }

        var password = await RequestSudoPasswordAsync();
        if (password is null)
        {
            AppendLog("Sudo authorization was cancelled.");
            return false;
        }

        SudoAskPassServer? server = null;
        try
        {
            server = new SudoAskPassServer(password);
            password = string.Empty;
            await server.StartAsync();
            _sudoAskPassServer = server;

            var validation = await RunCommandAsync("sudo", ["-A", "-v"]);
            if (!validation.Success)
            {
                AppendCommandOutput(validation);
                AppendLog("Sudo authorization failed. Check the Ubuntu password and confirm that this Linux user has sudo permissions.");
                await EndSudoAuthorizationAsync();
                return false;
            }

            AppendLog("Sudo authorization succeeded for this operation. The password remains in memory only.");
            return true;
        }
        catch (Exception ex)
        {
            if (server is not null)
            {
                await server.DisposeAsync();
            }
            _sudoAskPassServer = null;
            AppendLog($"Could not initialize the temporary sudo authorization channel: {ex.Message}");
            return false;
        }
    }

    private string GetSudoAskPassHelperPath() =>
        Path.Combine(_repositoryRoot, "scripts", "sudo-askpass.py");

    private async Task EndSudoAuthorizationAsync()
    {
        var server = _sudoAskPassServer;
        _sudoAskPassServer = null;
        if (server is not null)
        {
            await server.DisposeAsync();
        }
    }

    private async Task<string?> RequestSudoPasswordAsync()
    {
        string? password = null;
        var passwordInput = new TextBox
        {
            MinWidth = 340,
            Height = 38,
            PasswordChar = '●',
            PlaceholderText = "Ubuntu password"
        };

        var message = new TextBlock
        {
            Text = "APK Runner needs temporary administrator authorization to manage the Android container. Enter your Ubuntu password. The password is held in memory for this operation and supplied to the local sudo askpass helper only when a privileged command requests it. It is not saved or written to the activity log.",
            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            MaxWidth = 390
        };

        var authorizeButton = new Button
        {
            Content = "Authorize",
            MinWidth = 110,
            Height = 38,
            IsDefault = true
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            MinWidth = 90,
            Height = 38,
            IsCancel = true
        };

        var buttons = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
            Spacing = 10
        };
        buttons.Children.Add(cancelButton);
        buttons.Children.Add(authorizeButton);

        var content = new StackPanel
        {
            Spacing = 14
        };
        content.Children.Add(message);
        content.Children.Add(passwordInput);
        content.Children.Add(buttons);

        var dialog = new Window
        {
            Title = "Authorize APK Runner",
            Width = 460,
            Height = 235,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new Border
            {
                Padding = new Avalonia.Thickness(22),
                Child = content
            }
        };

        authorizeButton.Click += (_, _) =>
        {
            password = passwordInput.Text;
            passwordInput.Text = string.Empty;
            dialog.Close();
        };

        cancelButton.Click += (_, _) =>
        {
            passwordInput.Text = string.Empty;
            dialog.Close();
        };

        dialog.Opened += (_, _) => passwordInput.Focus();
        await dialog.ShowDialog(this);
        return string.IsNullOrEmpty(password) ? null : password;
    }

    private async Task<RuntimeSnapshot> GetRuntimeStatusAsync()
    {
        if (_nativeLinuxHost)
        {
            var status = await RunCommandAsync("waydroid", ["status"]);
            if (!status.Success)
            {
                return new RuntimeSnapshot(false, false, false, false, null, null, status.StandardError.Trim());
            }

            var containerState = WaydroidStatusParser.GetValue(status.StandardOutput, "Container");
            var sessionState = WaydroidStatusParser.GetValue(status.StandardOutput, "Session");
            var containerRunning = string.Equals(containerState, "RUNNING", StringComparison.OrdinalIgnoreCase);
            var sessionRunning = string.Equals(sessionState, "RUNNING", StringComparison.OrdinalIgnoreCase);
            var multiWindows = false;
            if (containerRunning && sessionRunning)
            {
                var property = await RunCommandAsync("waydroid", ["prop", "get", "persist.waydroid.multi_windows"]);
                multiWindows = property.Success && string.Equals(property.StandardOutput.Trim(), "true", StringComparison.OrdinalIgnoreCase);
            }

            return new RuntimeSnapshot(true, containerRunning, sessionRunning, multiWindows,
                containerState ?? "UNKNOWN", null, status.StandardOutput.Trim());
        }

        var container = Environment.GetEnvironmentVariable("APK_RUNNER_LXC_NAME") ?? "apkrunner-android";
        var state = await RunCommandAsync("sudo", ["-n", "lxc-info", "-n", container, "-sH"]);
        if (!state.Success)
        {
            return new RuntimeSnapshot(false, false, false, false, null, null, state.StandardError.Trim());
        }

        var lxcContainerState = state.StandardOutput.Trim();
        if (!string.Equals(lxcContainerState, "RUNNING", StringComparison.OrdinalIgnoreCase))
        {
            return new RuntimeSnapshot(true, false, false, false, lxcContainerState, null, null);
        }

        var boot = await GetAndroidPropertyAsync(container, "sys.boot_completed");
        var multi = await GetAndroidPropertyAsync(container, "persist.waydroid.multi_windows");
        var windows = await GetAndroidPropertyAsync(container, "waydroid.open_windows");

        return new RuntimeSnapshot(
            true,
            true,
            boot.StandardOutput.Trim() == "1",
            multi.StandardOutput.Trim() == "true",
            lxcContainerState,
            windows.StandardOutput.Trim(),
            null);
    }

    private Task<CommandResult> GetAndroidPropertyAsync(string container, string property) =>
        RunCommandAsync("sudo", ["-n", "lxc-attach", "-n", container, "--", "/system/bin/getprop", property]);

    private async Task<CommandResult> RunScriptAsync(string scriptName, params string[] arguments)
    {
        var scriptDirectory = _nativeLinuxHost ? "linux" : "wsl2";
        var scriptPath = Path.Combine(_repositoryRoot, "scripts", scriptDirectory, scriptName);
        if (!File.Exists(scriptPath))
        {
            throw new FileNotFoundException($"Required runtime script was not found: {scriptPath}");
        }

        if (_sudoAskPassServer is null)
        {
            throw new InvalidOperationException("Sudo authorization has not been initialized for this runtime operation.");
        }

        const string sudoWrapper = """
            sudo() {
                local -a sudo_arguments=()
                while (($#)); do
                    case "$1" in
                        -n|-A) shift ;;
                        *) sudo_arguments+=("$1"); shift ;;
                    esac
                done
                command sudo -A "${sudo_arguments[@]}"
            }
            export -f sudo
            exec bash "$@"
            """;

        var startInfo = new ProcessStartInfo
        {
            FileName = "bash",
            WorkingDirectory = _repositoryRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        startInfo.Environment["SUDO_ASKPASS"] = GetSudoAskPassHelperPath();
        startInfo.Environment["APK_RUNNER_SUDO_SOCKET"] = _sudoAskPassServer.SocketPath;
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(sudoWrapper);
        startInfo.ArgumentList.Add("apk-runner-script");
        startInfo.ArgumentList.Add(scriptPath);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            return new CommandResult(-1, "", "Could not start the APK Runner helper script.");
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var result = new CommandResult(process.ExitCode, await stdoutTask, await stderrTask);
        AppendCommandOutput(result);
        return result;
    }

    private async Task<CommandResult> RunCommandAsync(string executable, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = _repositoryRoot,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        if (_sudoAskPassServer is not null)
        {
            startInfo.Environment["SUDO_ASKPASS"] = GetSudoAskPassHelperPath();
            startInfo.Environment["APK_RUNNER_SUDO_SOCKET"] = _sudoAskPassServer.SocketPath;
        }

        if (string.Equals(Path.GetFileName(executable), "sudo", StringComparison.Ordinal)
            && _sudoAskPassServer is not null)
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

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            return new CommandResult(-1, "", $"Could not start {executable}.");
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        return new CommandResult(process.ExitCode, await stdoutTask, await stderrTask);
    }

    private void AppendCommandOutput(CommandResult result)
    {
        if (!string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            AppendLog(result.StandardOutput.TrimEnd());
        }

        if (!string.IsNullOrWhiteSpace(result.StandardError))
        {
            AppendLog(result.StandardError.TrimEnd());
        }

        if (!result.Success)
        {
            AppendLog($"Command exited with code {result.ExitCode}.");
        }
    }

    private void AppendLog(string message)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss");
        LogBox.Text = string.IsNullOrEmpty(LogBox.Text)
            ? $"[{timestamp}] {message}"
            : $"{LogBox.Text}{Environment.NewLine}[{timestamp}] {message}";
        LogBox.CaretIndex = LogBox.Text.Length;
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        BusyBar.IsVisible = busy;
        InstallLaunchButton.IsEnabled = !busy && _selectedApkPath is not null;
    }

    private static bool IsNativeLinuxHost()
    {
        if (!OperatingSystem.IsLinux())
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WSL_DISTRO_NAME"))
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WSL_INTEROP")))
        {
            return false;
        }

        try
        {
            var kernelRelease = File.ReadAllText("/proc/sys/kernel/osrelease");
            return !kernelRelease.Contains("microsoft", StringComparison.OrdinalIgnoreCase)
                && !kernelRelease.Contains("wsl", StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string FindRepositoryRoot()
    {
        var configured = Environment.GetEnvironmentVariable("APK_RUNNER_REPO_ROOT");
        var candidates = new[]
        {
            string.IsNullOrWhiteSpace(configured) ? null : Path.GetFullPath(configured),
            Environment.CurrentDirectory,
            AppContext.BaseDirectory
        };

        foreach (var candidate in candidates)
        {
            if (candidate is null)
            {
                continue;
            }

            var current = new DirectoryInfo(candidate);
            while (current is not null)
            {
                var hasWslBackend = File.Exists(Path.Combine(current.FullName, "scripts", "wsl2", "start-runtime.sh"));
                var hasNativeLinuxBackend = File.Exists(Path.Combine(current.FullName, "scripts", "linux", "check-host.sh"));
                if (hasWslBackend || hasNativeLinuxBackend)
                {
                    return current.FullName;
                }
                current = current.Parent;
            }
        }

        throw new DirectoryNotFoundException(
            "Could not locate the APK Runner repository. Launch with scripts/linux/run-apk-runner.sh on native Linux or scripts/wsl2/run-apk-runner.sh inside WSL2.");
    }

    private sealed record CommandResult(int ExitCode, string StandardOutput, string StandardError)
    {
        public bool Success => ExitCode == 0;
    }

    private sealed record RuntimeSnapshot(
        bool Available,
        bool Running,
        bool BootCompleted,
        bool AppOnlyEnabled,
        string? ContainerState,
        string? OpenWindows,
        string? Details);
}
