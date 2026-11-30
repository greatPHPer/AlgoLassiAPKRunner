using System.Net.Sockets;
using System.Text;

namespace APKRunner.Desktop.Services;

/// <summary>
/// Short-lived, per-operation sudo askpass broker. The password stays in memory
/// and is returned only to local askpass helper processes over a private Unix socket.
/// </summary>
internal sealed class SudoAskPassServer : IAsyncDisposable
{
    private readonly char[] _password;
    private readonly Socket _listener;
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _acceptLoop;
    private bool _disposed;

    public string SocketPath { get; }

    public SudoAskPassServer(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("The sudo askpass socket broker is supported only on Linux.");
        }

        var runtimeDirectory = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (string.IsNullOrWhiteSpace(runtimeDirectory) || !Directory.Exists(runtimeDirectory))
        {
            throw new InvalidOperationException(
                "XDG_RUNTIME_DIR is unavailable. APK Runner cannot create its temporary sudo authorization socket.");
        }

        _password = password.ToCharArray();
        SocketPath = Path.Combine(runtimeDirectory, $"apkrunner-sudo-{Guid.NewGuid():N}.sock");
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
    }

    public Task StartAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        _listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
        if (OperatingSystem.IsLinux())
        {
            File.SetUnixFileMode(SocketPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        _listener.Listen(backlog: 8);
        _acceptLoop = AcceptLoopAsync(_shutdown.Token);
        return Task.CompletedTask;
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            Socket? client = null;
            try
            {
                client = await _listener.AcceptAsync(cancellationToken);
                await HandleClientAsync(client, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (SocketException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch
            {
                // A failed askpass request must not terminate the broker for later sudo calls.
            }
            finally
            {
                client?.Dispose();
            }
        }
    }

    private async Task HandleClientAsync(Socket client, CancellationToken cancellationToken)
    {
        // The helper sends the sudo prompt and shuts down its send direction.
        // Consume it before returning the password on the reverse direction.
        var requestBuffer = new byte[1024];
        while (await client.ReceiveAsync(requestBuffer, SocketFlags.None, cancellationToken) > 0)
        {
            // The prompt is intentionally ignored and never logged.
        }

        var passwordBytes = Encoding.UTF8.GetBytes(_password);
        var response = new byte[passwordBytes.Length + 1];
        Buffer.BlockCopy(passwordBytes, 0, response, 0, passwordBytes.Length);
        response[^1] = (byte)'\n';

        try
        {
            var sent = 0;
            while (sent < response.Length)
            {
                sent += await client.SendAsync(response.AsMemory(sent), SocketFlags.None, cancellationToken);
            }
        }
        finally
        {
            Array.Clear(passwordBytes);
            Array.Clear(response);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shutdown.Cancel();
        _listener.Dispose();

        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop;
            }
            catch
            {
                // Cleanup below is best-effort.
            }
        }

        try
        {
            if (File.Exists(SocketPath))
            {
                File.Delete(SocketPath);
            }
        }
        catch
        {
            // XDG_RUNTIME_DIR is private to this user; a stale socket can be cleaned on next start.
        }

        Array.Clear(_password);
        _shutdown.Dispose();
    }
}
