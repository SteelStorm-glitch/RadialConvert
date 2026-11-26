using RadialConvert.Core.Ipc;
using Xunit;

namespace RadialConvert.Core.Tests;

public class IpcTests
{
    [Fact]
    public async Task NamedPipeIpc_RoundTripsCyrillicPathsAndCursorCoordinates()
    {
        var pipeName = $"RadialConvert_TestPipe_{Guid.NewGuid():N}";
        using var server = new NamedPipeIpcServer(pipeName);

        var tcs = new TaskCompletionSource<ShowMenuRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        server.MenuRequested += (_, req) => tcs.TrySetResult(req);
        server.Start();

        var sent = await NamedPipeIpcClient.SendAsync(new ShowMenuRequest
        {
            CursorX = 842,
            CursorY = 519,
            Files = [@"C:\Документы\Договор №1.pdf", @"C:\Фото\снимок.png"]
        }, pipeName);

        Assert.True(sent);
        var completed = await Task.WhenAny(tcs.Task, Task.Delay(3000));
        Assert.Same(tcs.Task, completed);

        var received = await tcs.Task;
        Assert.Equal(842, received.CursorX);
        Assert.Equal(519, received.CursorY);
        Assert.Equal(2, received.Files.Count);
        Assert.Equal(@"C:\Документы\Договор №1.pdf", received.Files[0]);
    }
}
