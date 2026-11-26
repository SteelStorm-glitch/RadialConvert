using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadialConvert.Core.Ipc;

public static class IpcProtocol
{
    public const string DefaultPipeName = "RadialConvert_IPC_v1";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };
}

public sealed class ShowMenuRequest
{
    [JsonPropertyName("cursorX")]
    public int CursorX { get; set; }

    [JsonPropertyName("cursorY")]
    public int CursorY { get; set; }

    [JsonPropertyName("files")]
    public List<string> Files { get; set; } = [];
}
