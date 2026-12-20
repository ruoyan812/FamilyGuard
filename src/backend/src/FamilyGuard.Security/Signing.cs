using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FamilyGuard.Security;

/// <summary>
/// ECDSA P-256 signing/verification per docs/05-security-spec.md section 3.
/// Signature = base64url(r || s), 32 bytes each.
/// </summary>
public static class Signing
{
    public static (string PrivateKeyPkcs8, string PublicKeySubjectPublicKeyInfo) GenerateKeyPair()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (
            Convert.ToBase64String(ecdsa.ExportPkcs8PrivateKey()),
            Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo())
        );
    }

    public static ECDsa LoadPrivateKey(string pkcs8Base64)
    {
        var ecdsa = ECDsa.Create();
        ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(pkcs8Base64), out _);
        return ecdsa;
    }

    public static ECDsa LoadPublicKey(string spkiBase64)
    {
        var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(spkiBase64), out _);
        return ecdsa;
    }

    /// <summary>Canonical JSON: fields sorted by name, no whitespace.</summary>
    public static string CanonicalJson(object value)
    {
        return JsonSerializer.Serialize(value, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()
        });
    }

    public static string Sign(ECDsa privateKey, string canonicalJson)
    {
        var raw = privateKey.SignData(
            Encoding.UTF8.GetBytes(canonicalJson),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return Base64Url(raw);
    }

    public static bool Verify(ECDsa publicKey, string canonicalJson, string signatureBase64Url)
    {
        try
        {
            var raw = FromBase64Url(signatureBase64Url);
            if (raw.Length != 64) return false;
            return publicKey.VerifyData(
                Encoding.UTF8.GetBytes(canonicalJson),
                raw,
                HashAlgorithmName.SHA256,
                DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Command signature input: deviceId|type|timestampMs|nonce</summary>
    public static string CommandSigningInput(Guid deviceId, string type, long timestampMs, string nonce) =>
        $"{deviceId}|{type}|{timestampMs}|{nonce}";

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var padded = s.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        return Convert.FromBase64String(padded);
    }
}
