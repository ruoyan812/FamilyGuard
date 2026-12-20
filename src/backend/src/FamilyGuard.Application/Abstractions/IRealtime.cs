using System.Text.Json;
using System.Text.Json.Serialization;

namespace FamilyGuard.Application.Abstractions;

/// <summary>WebSocket 消息信封（见 contracts/ws-protocol.md）。</summary>
public sealed class Envelope
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString();

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("ts")]
    public string Ts { get; set; } = DateTimeOffset.UtcNow.ToString("O");

    [JsonPropertyName("nonce")]
    public string Nonce { get; set; } = string.Empty;

    [JsonPropertyName("correlationId")]
    public string? CorrelationId { get; set; }

    [JsonPropertyName("signature")]
    public string? Signature { get; set; }

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; set; } = JsonSerializer.SerializeToElement(new { });
}

/// <summary>幂等注册表：丢弃重复的 (id, nonce)。</summary>
public interface IIdempotencyRegistry
{
    bool TryRegister(string id, string nonce);
}

/// <summary>设备连接注册表：跟踪在线设备与家长连接，支持指令下发。</summary>
public interface IConnectionRegistry
{
    void RegisterAgent(Guid deviceId, string connectionId);
    void RegisterAgent(Guid deviceId, string connectionId, Func<string, Task> sender);
    void UnregisterAgent(Guid deviceId, string connectionId);
    void RegisterParent(Guid ownerId, string connectionId);
    void RegisterParent(Guid ownerId, string connectionId, Func<string, Task> sender);
    void UnregisterParent(Guid ownerId, string connectionId);
    bool IsOnline(Guid deviceId);
    Task SendToAgentAsync(Guid deviceId, Envelope envelope);
    Task BroadcastToParentsAsync(Guid ownerId, Envelope envelope);
}
