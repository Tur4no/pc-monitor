using System.Text.Json;

namespace PcMonitor.Protocol;

/// <summary>Mensajes del protocolo v1 (Docs/Protocolo.md). JSON en camelCase, números con punto decimal.</summary>
public static class Wire
{
    public const int Version = 1;
    public const int Port = 8787;
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static string ToJson(object message) => JsonSerializer.Serialize(message, message.GetType(), Options);

    public static ClientMessage? ParseClient(string json)
    {
        try { return JsonSerializer.Deserialize<ClientMessage>(json, Options); }
        catch (JsonException) { return null; }
    }
}

public static class ErrorCodes
{
    public const string VersionUnsupported = "version_unsupported";
    public const string CodeInvalid = "code_invalid";
    public const string CodeExpired = "code_expired";
    public const string CodeUsed = "code_used";
    public const string TokenInvalid = "token_invalid";
    public const string SubnetRejected = "subnet_rejected";
    public const string RateLimited = "rate_limited";
    public const string ServerClosed = "server_closed";
}

/// <summary>`hello` y `resume` del celular; los campos que no aplican quedan en null.</summary>
public sealed record ClientMessage(int V, string? Type, string? Code, string? DeviceName, string? Ssid, string? Token, string[]? Have = null);

public sealed record SensorDto(string Id, string Name, string Kind, double? Value, string Unit);

public sealed record HardwareDto(string Id, string Name, string Kind, IReadOnlyList<SensorDto> Sensors);

public sealed record Welcome(string? Token, string PcName, int IntervalMs)
{
    public int V => Wire.Version;
    public string Type => "welcome";
}

public sealed record SensorsMessage(long Seq, long Ts, IReadOnlyList<HardwareDto> Hardware)
{
    public int V => Wire.Version;
    public string Type => "sensors";
}

public sealed record ErrorMessage(string Code, string Message)
{
    public int V => Wire.Version;
    public string Type => "error";
}
