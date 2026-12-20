using System.Security.Cryptography;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyGuard.Application.Services;

/// <summary>
/// 家长会话签名：私钥在服务端，设备仅拿公钥验签。
/// Per docs/05-security-spec.md section 3.
/// </summary>
public sealed class SessionSigningService(
    IAppDbContext db,
    IOptions<AuthOptions> options) : ISessionSigningService
{
    private readonly AuthOptions _opt = options.Value;

    public async Task<string> GetPublicKeyAsync(Guid sessionId, CancellationToken ct = default)
    {
        using var key = await LoadKeyAsync(sessionId, ct);
        return Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    }

    public async Task<string> SignAsync(Guid sessionId, string canonicalJson, CancellationToken ct = default)
    {
        using var key = await LoadKeyAsync(sessionId, ct);
        return Signing.Sign(key, canonicalJson);
    }

    private async Task<ECDsa> LoadKeyAsync(Guid sessionId, CancellationToken ct)
    {
        var session = await db.Sessions.FindAsync([sessionId], ct)
            ?? throw new NotFoundException("会话不存在。");
        if (session.RevokedAt.HasValue || session.SigningKey is null)
            throw new UnauthorizedException("会话签名密钥不可用。");

        var masterKey = Convert.FromBase64String(_opt.MasterKey);
        if (masterKey.Length != 32) throw new InvalidOperationException("MasterKey must be 32 bytes.");
        var pkcs8 = AesGcmCipher.Decrypt(
            Convert.ToBase64String(session.SigningKey), masterKey, session.Id.ToString());
        return Signing.LoadPrivateKey(pkcs8);
    }
}
