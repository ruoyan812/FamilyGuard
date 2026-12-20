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
        var sig = privateKey.SignData(Encoding.UTF8.GetBytes(canonicalJson), HashAlgorithmName.SHA256);
        var raw = ECDsaSignatureFormat.ToRaw(sig, 32);
        return Base64Url(raw);
    }

    public static bool Verify(ECDsa publicKey, string canonicalJson, string signatureBase64Url)
    {
        try
        {
            var raw = FromBase64Url(signatureBase64Url);
            if (raw.Length != 64) return false;
            var der = ECDsaSignatureFormat.ToDer(raw);
            return publicKey.VerifyData(Encoding.UTF8.GetBytes(canonicalJson), der, HashAlgorithmName.SHA256);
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

internal static class ECDsaSignatureFormat
{
    public static byte[] ToRaw(byte[] der, int componentSize)
    {
        var r = new byte[componentSize];
        var s = new byte[componentSize];
        var pos = 0;
        ReadInteger(der, ref pos, r);
        ReadInteger(der, ref pos, s);
        var raw = new byte[componentSize * 2];
        r.CopyTo(raw, 0);
        s.CopyTo(raw, componentSize);
        return raw;
    }

    public static byte[] ToDer(byte[] raw)
    {
        var half = raw.Length / 2;
        var r = raw[..half];
        var s = raw[half..];
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)0x30);
        var body = EncodeInteger(r).Concat(EncodeInteger(s)).ToArray();
        WriteLength(w, body.Length);
        w.Write(body);
        w.Flush();
        return ms.ToArray();
    }

    private static void ReadInteger(byte[] der, ref int pos, byte[] dest)
    {
        if (der[pos++] != 0x02) throw new FormatException("Expected INTEGER");
        var len = ReadLength(der, ref pos);
        var src = der.AsSpan(pos, len);
        pos += len;
        var start = 0;
        while (start < src.Length - 1 && src[start] == 0) start++;
        src[(start == src.Length ? src.Length - 1 : start)..].CopyTo(dest.AsSpan(dest.Length - Math.Min(src.Length - start, dest.Length)));
    }

    private static byte[] EncodeInteger(byte[] value)
    {
        var start = 0;
        while (start < value.Length - 1 && value[start] == 0) start++;
        var v = value[start..];
        if (v.Length == 0) v = [0];
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)0x02);
        WriteLength(w, (v[0] & 0x80) != 0 ? v.Length + 1 : v.Length);
        if ((v[0] & 0x80) != 0) w.Write((byte)0);
        w.Write(v);
        w.Flush();
        return ms.ToArray();
    }

    private static int ReadLength(byte[] der, ref int pos)
    {
        var b = der[pos++];
        if ((b & 0x80) == 0) return b;
        var count = b & 0x7F;
        var len = 0;
        for (var i = 0; i < count; i++) len = (len << 8) | der[pos++];
        return len;
    }

    private static void WriteLength(BinaryWriter w, int len)
    {
        if (len < 0x80) w.Write((byte)len);
        else
        {
            var bytes = new List<byte>();
            while (len > 0) { bytes.Insert(0, (byte)(len & 0xFF)); len >>= 8; }
            w.Write((byte)(0x80 | bytes.Count));
            foreach (var b in bytes) w.Write(b);
        }
    }
}
