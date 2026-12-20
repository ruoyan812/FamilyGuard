using System.Security.Cryptography;
using System.Text;

namespace FamilyGuard.Security;

/// <summary>
/// RFC 6238 TOTP: HMAC-SHA1, 6 digits, 30s step, +/-1 step window.
/// Per docs/05-security-spec.md section 5.
/// </summary>
public static class Totp
{
    public const int StepSeconds = 30;
    public const int Digits = 6;
    public const int Window = 1;
    public const int SecretBytes = 20;

    public static byte[] GenerateSecret() => RandomNumberGenerator.GetBytes(SecretBytes);

    public static string ToBase32(byte[] secret) => Base32.Encode(secret);

    public static byte[] FromBase32(string base32) => Base32.Decode(base32);

    public static string BuildUri(string email, byte[] secret) =>
        $"otpauth://totp/FamilyGuard:{Uri.EscapeDataString(email)}?secret={ToBase32(secret)}&issuer=FamilyGuard&algorithm=SHA1&digits={Digits}&period={StepSeconds}";

    public static string GenerateCode(byte[] secret, DateTimeOffset utcNow)
    {
        var counter = utcNow.ToUnixTimeSeconds() / StepSeconds;
        return Compute(secret, counter);
    }

    public static bool Verify(byte[] secret, string code, DateTimeOffset utcNow)
    {
        if (code.Length != Digits || !code.All(char.IsDigit)) return false;
        var counter = utcNow.ToUnixTimeSeconds() / StepSeconds;
        for (var delta = -Window; delta <= Window; delta++)
        {
            var candidate = Compute(secret, counter + delta);
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(candidate), Encoding.ASCII.GetBytes(code)))
                return true;
        }
        return false;
    }

    private static string Compute(byte[] secret, long counter)
    {
        var msg = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            msg[i] = (byte)(counter & 0xFF);
            counter >>= 8;
        }
        using var hmac = new HMACSHA1(secret);
        var hash = hmac.ComputeHash(msg);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
                     | (hash[offset + 1] << 16)
                     | (hash[offset + 2] << 8)
                     | hash[offset + 3];
        return (binary % 1_000_000).ToString($"D{Digits}");
    }

    public static string[] GenerateRecoveryCodes(int count = 10)
    {
        return Enumerable.Range(0, count)
            .Select(_ => Base32.Encode(RandomNumberGenerator.GetBytes(12)))
            .ToArray();
    }
}

internal static class Base32
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string Encode(byte[] data)
    {
        var bits = 0;
        var value = 0;
        var sb = new StringBuilder();
        foreach (var b in data)
        {
            value = (value << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(Alphabet[(value >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) sb.Append(Alphabet[(value << (5 - bits)) & 31]);
        return sb.ToString();
    }

    public static byte[] Decode(string input)
    {
        var cleaned = input.TrimEnd('=').ToUpperInvariant();
        var bits = 0;
        var value = 0;
        var result = new List<byte>();
        foreach (var c in cleaned)
        {
            var idx = Alphabet.IndexOf(c);
            if (idx < 0) throw new FormatException($"Invalid base32 char: {c}");
            value = (value << 5) | idx;
            bits += 5;
            if (bits >= 8)
            {
                result.Add((byte)((value >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }
        return result.ToArray();
    }
}
