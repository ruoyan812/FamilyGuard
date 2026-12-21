namespace FamilyGuard.Domain.Entities;

/// <summary>
/// 家长登录会话。remote unlock 指令用会话签名私钥签名。
/// </summary>
public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AccountId { get; set; }
    /// <summary>登录 challenge 阶段为 null，TOTP 验证通过后才写入哈希。</summary>
    public string? RefreshTokenHash { get; set; }
    public bool TotpPending { get; set; }
    public string? ChallengeId { get; set; }
    public DateTimeOffset? ChallengeExpiresAt { get; set; }
    public byte[]? SigningKey { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
