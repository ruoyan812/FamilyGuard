namespace FamilyGuard.Domain.Entities;

/// <summary>
/// 家长账号。密码只存 Argon2id 哈希；TOTP 密钥以密文存储。
/// </summary>
public class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public byte[]? TotpSecret { get; set; }
    public bool TotpEnabled { get; set; }
    public string RecoveryCodesJson { get; set; } = "[]";
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }
    public string Role { get; set; } = Roles.Parent;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public static class Roles
{
    public const string Parent = "parent";
    public const string Child = "child";
}
