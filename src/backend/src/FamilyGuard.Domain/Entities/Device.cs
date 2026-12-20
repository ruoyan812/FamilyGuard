namespace FamilyGuard.Domain.Entities;

/// <summary>被管控设备档案。</summary>
public class Device
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public string Status { get; set; } = DeviceStatus.Pending;
    public DateTimeOffset? LastSeenAt { get; set; }
    public string? AgentVersion { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public static class DeviceStatus
{
    public const string Pending = "pending";
    public const string Active = "active";
    public const string Revoked = "revoked";
}

public static class Platforms
{
    public const string Windows = "windows";
    public const string Linux = "linux";

    public static bool IsValid(string p) => p is Windows or Linux;
}

/// <summary>设备密钥与密码哈希（与 Device 1:1）。后台不存明文密码。</summary>
public class DeviceSecret
{
    public Guid DeviceId { get; set; }
    public string? PasswordHash { get; set; }
    public DateTimeOffset? PasswordUpdatedAt { get; set; }
    public string? CertFingerprint { get; set; }
    public string? CertSerial { get; set; }
    public DateTimeOffset? CertExpiresAt { get; set; }
    public byte[]? HelloPublicKey { get; set; }
}

/// <summary>一次性绑定码。<see cref="UsedAt"/> 非空或过期即失效。</summary>
public class BindingCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public string CodeHash { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Platform { get; set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? UsedAt { get; set; }
    public Guid? DeviceId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
