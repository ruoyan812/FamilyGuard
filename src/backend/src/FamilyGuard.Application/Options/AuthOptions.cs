namespace FamilyGuard.Application.Options;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    /// <summary>JWT 签名密钥（base64，至少 32 字节）。生产由密钥管理服务注入。</summary>
    public string JwtSigningKey { get; set; } = string.Empty;

    /// <summary>AES-GCM 主密钥（base64，32 字节），加密 TOTP secret。</summary>
    public string MasterKey { get; set; } = string.Empty;

    public string Issuer { get; set; } = "FamilyGuard";
    public string Audience { get; set; } = "FamilyGuard.Clients";

    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;

    /// <summary>失败多少次后锁定。</summary>
    public int MaxFailedLogins { get; set; } = 5;

    /// <summary>锁定时长（分钟）。</summary>
    public int LockoutMinutes { get; set; } = 15;

    /// <summary>TOTP 挑战有效期（分钟）。</summary>
    public int ChallengeMinutes { get; set; } = 5;
}
