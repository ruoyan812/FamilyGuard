namespace FamilyGuard.Application.Abstractions;

/// <summary>
/// 用家长会话密钥对远程解锁指令签名（T1.4）。
/// </summary>
public interface ISessionSigningService
{
    /// <summary>返回会话公钥（SPKI, base64），供设备验签。</summary>
    Task<string> GetPublicKeyAsync(Guid sessionId, CancellationToken ct = default);

    /// <summary>对规范化 JSON 签名，返回 base64url(r||s)。</summary>
    Task<string> SignAsync(Guid sessionId, string canonicalJson, CancellationToken ct = default);
}
