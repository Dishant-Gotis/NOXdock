using System.IO.Pipes;
using System.Text;

namespace NOXdock.Infrastructure.Lifecycle;

/// <summary>
/// Enforces single-instance execution per Windows user via a named <see cref="Mutex"/>
/// and forwards second-instance activation commands over a current-user Named Pipe.
/// </summary>
public sealed class SingleInstanceCoordinator : IDisposable
{
    private readonly string _mutexName;
    private readonly string _pipeName;
    private Mutex? _mutex;
    private CancellationTokenSource? _listenerCts;
    private bool _ownsMutex;

    public SingleInstanceCoordinator(string appId = "NOXdock")
    {
        string userSuffix = Environment.UserName.Replace(' ', '_');
        _mutexName = $@"Local\{appId}_SingleInstance_{userSuffix}";
        _pipeName = $"{appId}_Activation_{userSuffix}";
    }

    public event Action<string>? ActivationRequested;

    public bool TryAcquireOrNotifyExisting(string[] args)
    {
        var mutex = new Mutex(initiallyOwned: true, _mutexName, out bool createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            string payload = args.Contains("--settings", StringComparer.OrdinalIgnoreCase)
                ? "settings"
                : "toggle";
            NotifyPrimaryInstance(payload);
            return false;
        }

        _mutex = mutex;
        _ownsMutex = true;
        StartPipeListener();
        return true;
    }

    private void StartPipeListener()
    {
        _listenerCts = new CancellationTokenSource();
        var ct = _listenerCts.Token;

        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                    string? command = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (!string.IsNullOrWhiteSpace(command))
                    {
                        ActivationRequested?.Invoke(command.Trim());
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception)
                {
                    await Task.Delay(250, ct).ConfigureAwait(false);
                }
            }
        }, ct);
    }

    private void NotifyPrimaryInstance(string command)
    {
        try
        {
            using var client = new NamedPipeClientStream(
                ".",
                _pipeName,
                PipeDirection.Out,
                PipeOptions.CurrentUserOnly);
            client.Connect(1500);
            using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
            writer.WriteLine(command);
        }
        catch (Exception)
        {
        }
    }

    public void Dispose()
    {
        _listenerCts?.Cancel();
        _listenerCts?.Dispose();
        _listenerCts = null;

        if (_mutex is not null)
        {
            if (_ownsMutex)
            {
                try
                {
                    _mutex.ReleaseMutex();
                }
                catch (ApplicationException)
                {
                }
            }

            _mutex.Dispose();
            _mutex = null;
            _ownsMutex = false;
        }
    }
}
