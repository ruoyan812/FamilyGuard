using System.Security.Cryptography;
using FamilyGuard.Security;

namespace FamilyGuard.Agent.Core.Services;

/// <summary>
/// Agent 验签家长指令：公钥来自后台（经设备证书认证通道），验证 r||s 签名、
/// 时间戳偏差 ≤5 分钟、nonce 防重放。
/// </summary>
public sealed class CommandVerifier(string parentPublicKeyBase64)
{
    private readonly ECDsa _publicKey = Signing.LoadPublicKey(parentPublicKeyBase64);
    private readonly HashSet<string> _seenNonces = new();
    private readonly TimeSpan _maxSkew = TimeSpan.FromMinutes(5);

    public bool Verify(Guid deviceId, string type, long timestampMs, string nonce, string signature)
    {
        if (!_seenNonces.Add(nonce)) return false;
        var ts = DateTimeOffset.FromUnixTimeMilliseconds(timestampMs);
        if (Math.Abs((DateTimeOffset.UtcNow - ts).TotalMinutes) > _maxSkew.TotalMinutes)
            return false;
        var input = Signing.CommandSigningInput(deviceId, type, timestampMs, nonce);
        return Signing.Verify(_publicKey, input, signature);
    }
}
