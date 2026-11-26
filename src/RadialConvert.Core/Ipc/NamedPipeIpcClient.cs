using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace RadialConvert.Core.Ipc;

public static class NamedPipeIpcClient
{
    public static async Task<bool> SendAsync(
        ShowMenuRequest request,
        string pipeName = IpcProtocol.DefaultPipeName,
        int timeoutMs = 1500,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            await client.ConnectAsync(timeoutMs, ct).ConfigureAwait(false);

            var payload = JsonSerializer.Serialize(request, IpcProtocol.JsonOptions) + "\n";
            var bytes = Encoding.UTF8.GetBytes(payload);
            await client.WriteAsync(bytes, ct).ConfigureAwait(false);
            await client.FlushAsync(ct).ConfigureAwait(false);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
