using System.Text.Json;

namespace FamilyGuard.Domain.Entities;

/// <summary>策略（版本化）。scope=device 时 DeviceId 必填；global 时为 null。</summary>
public class Policy
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string Scope { get; set; } = PolicyScope.Device;
    public Guid? DeviceId { get; set; }
    public int Version { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string Signature { get; set; } = string.Empty;
    public DateTimeOffset SignedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public PolicyPayload GetPayload() => JsonSerializer.Deserialize<PolicyPayload>(PayloadJson) ?? new PolicyPayload();
}

public static class PolicyScope
{
    public const string Global = "global";
    public const string Device = "device";
}

public static class LimitModes
{
    public const string PerDevice = "per_device";
    public const string Global = "global";
}

public sealed class PolicyPayload
{
    public List<TimeWindow> Windows { get; set; } = [];
    public int DailyQuotaMinutes { get; set; }
    public List<string> Exemptions { get; set; } = [];
    public int Version { get; set; }
}

public sealed class TimeWindow
{
    public string Start { get; set; } = "00:00";
    public string End { get; set; } = "23:59";
    public List<int> Days { get; set; } = [0, 1, 2, 3, 4, 5, 6];
}

/// <summary>每个家长的限时模式（默认分设备）。</summary>
public class LimitMode
{
    public Guid OwnerId { get; set; }
    public string Mode { get; set; } = LimitModes.PerDevice;
    public DateTimeOffset UpdatedAt { get; set; }
}
