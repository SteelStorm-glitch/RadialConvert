using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace RadialConvert.Core.Ipc;

/// <summary>
/// Asynchronous Named Pipe server receiving context-menu triggers from the Windows 11 Shell Extension.
/// </summary>
public sealed class NamedPipeIpcServer : IDisposable
{
    private readonly string _pipeName;
    private readonly CancellationTokenSource _cts = new();
    private Task? _listenTask;

    public event EventHandler<ShowMenuRequest>? MenuRequested;

    public NamedPipeIpcServer(string pipeName = IpcProtocol.DefaultPipeName)
    {
        _pipeName = pipeName;
    }

    public void Start()
    {
        if (_listenTask is not null)
        {
            return;
        }

        _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    private async Task ListenLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            NamedPipeServerStream? server = null;
            try
            {
                server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.In,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);

                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: false);
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(line))
                {
                    var req = JsonSerializer.Deserialize<ShowMenuRequest>(line, IpcProtocol.JsonOptions);
                    if (req is not null)
                    {
                        MenuRequested?.Invoke(this, req);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                server?.Dispose();
                break;
            }
            catch
            {
                server?.Dispose();
                try
                {
                    await Task.Delay(50, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        try
        {
            _listenTask?.Wait(TimeSpan.FromMilliseconds(300));
        }
        catch
        {
            // Ignore shutdown race.
        }
        _cts.Dispose();
    }
}
