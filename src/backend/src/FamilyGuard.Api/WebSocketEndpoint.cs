using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Domain.Entities;

namespace FamilyGuard.Api;

/// <summary>
/// 原始 WebSocket 端点：hello 握手、心跳、指令回执与状态上报路由。
/// 设备以 deviceId query 标识（V1 双向 TLS 由反向代理验证设备证书）。
/// </summary>
public static class WebSocketEndpoint
{
    public static async Task HandleAsync(HttpContext ctx)
    {
        if (!ctx.WebSockets.IsWebSocketRequest)
        {
            ctx.Response.StatusCode = 400;
            return;
        }

        var role = ctx.Request.Query["role"].ToString();
        var deviceRaw = ctx.Request.Query["deviceId"].ToString();
        var deviceId = Guid.TryParse(deviceRaw, out var parsedDevice) ? parsedDevice : Guid.Empty;
        var isAgent = role == "agent" && deviceId != Guid.Empty;
        var isParent = role == "parent";

        if (!isAgent && !isParent)
        {
            ctx.Response.StatusCode = 401;
            return;
        }

        using var ws = await ctx.WebSockets.AcceptWebSocketAsync("familyguard.v1");
        var connections = ctx.RequestServices.GetRequiredService<IConnectionRegistry>();
        var idempotency = ctx.RequestServices.GetRequiredService<IIdempotencyRegistry>();
        var connectionId = Guid.NewGuid().ToString("N");
        var ownerId = Guid.Empty;

        Func<string, Task> sender = async msg =>
        {
            var bytes = Encoding.UTF8.GetBytes(msg);
            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, ctx.RequestAborted);
        };

        if (isAgent) connections.RegisterAgent(deviceId, connectionId, sender);
        else
        {
            ownerId = Guid.TryParse(ctx.Request.Query["ownerId"].ToString(), out var o) ? o : Guid.Empty;
            if (ownerId != Guid.Empty) connections.RegisterParent(ownerId, connectionId, sender);
        }

        try
        {
            var buffer = new byte[64 * 1024];
            while (ws.State == WebSocketState.Open)
            {
                var result = await ws.ReceiveAsync(buffer, ctx.RequestAborted);
                if (result.MessageType == WebSocketMessageType.Close) break;
                var text = Encoding.UTF8.GetString(buffer, 0, result.Count);
                Envelope? env;
                try { env = JsonSerializer.Deserialize<Envelope>(text); }
                catch (JsonException) { continue; }
                if (env is null || string.IsNullOrWhiteSpace(env.Type)) continue;

                if (!idempotency.TryRegister(env.Id, env.Nonce))
                {
                    await sender(JsonSerializer.Serialize(new Envelope { Type = "ack", CorrelationId = env.Id, Payload = JsonSerializer.SerializeToElement(new { status = "accepted", code = "DUPLICATE" }) }));
                    continue;
                }

                // 收到设备消息即视为存活，续期在线 presence（多实例下由 Redis 共享）
                if (isAgent) await TouchPresenceAsync(ctx, deviceId, ctx.RequestAborted);

                switch (env.Type)
                {
                    case "ping":
                        await sender(JsonSerializer.Serialize(new Envelope { Type = "pong", CorrelationId = env.Id, Payload = JsonSerializer.SerializeToElement(new { }) }));
                        break;
                    case "state.locked":
                    case "state.unlocked":
                    case "audit.event":
                        await PersistStateAsync(ctx, ownerId, isAgent ? deviceId : null, env);
                        break;
                    default:
                        await sender(JsonSerializer.Serialize(new Envelope { Type = "ack", CorrelationId = env.Id, Payload = JsonSerializer.SerializeToElement(new { status = "accepted", code = "OK" }) }));
                        break;
                }
            }
        }
        catch (Exception ex) when (IsDisconnect(ex))
        {
            // 设备断开是正常生命周期的一部分（网络抖动、代理超时、客户端退出）。
            // 这里的异常不是服务端故障，不应被 ExceptionMiddleware 记成 500 错误。
        }
        finally
        {
            if (isAgent) connections.UnregisterAgent(deviceId, connectionId);
            else if (ownerId != Guid.Empty) connections.UnregisterParent(ownerId, connectionId);
        }
    }

    /// <summary>
    /// 判断异常是否属于「连接已断开」而非真正的服务端错误。
    /// </summary>
    private static bool IsDisconnect(Exception ex) =>
        ex is OperationCanceledException or WebSocketException;

    private static async Task PersistStateAsync(HttpContext ctx, Guid ownerId, Guid? deviceId, Envelope env)
    {
        using var scope = ctx.RequestServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditService>();

        if (isAgentLike(env.Type) && deviceId.HasValue)
        {
            var device = await db.Devices.FindAsync([deviceId.Value]);
            if (device is not null) ownerId = device.OwnerId;
        }

        var eventType = env.Type switch
        {
            "state.locked" => "locked",
            "state.unlocked" => "unlocked",
            _ => env.Payload.TryGetProperty("eventType", out var e) ? e.GetString() ?? "unknown" : "unknown"
        };
        var actor = env.Payload.TryGetProperty("actor", out var a) ? a.GetString() ?? "child" : "child";
        await audit.RecordAsync(ownerId, deviceId, eventType, actor, new { envelopeId = env.Id, payload = env.Payload });
    }

    private static bool isAgentLike(string type) => type is "state.locked" or "state.unlocked";

    /// <summary>
    /// 续期设备在线 presence。仅在启用 Redis 的多实例部署下有意义；
    /// 单实例内存实现无需处理，这里做类型判断避免耦合。
    /// </summary>
    private static async Task TouchPresenceAsync(HttpContext ctx, Guid deviceId, CancellationToken ct)
    {
        var registry = ctx.RequestServices.GetRequiredService<IConnectionRegistry>();
        if (registry is FamilyGuard.Infrastructure.Services.RedisConnectionRegistry redis)
            await redis.TouchPresenceAsync(deviceId, ct);
    }
}
