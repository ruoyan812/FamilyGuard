using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace FamilyGuard.Security;

/// <summary>
/// Argon2id password hashing per docs/05-security-spec.md section 2.
/// PHC-like string: $argon2id$v=19$m=65536,t=3,p=4$&lt;salt&gt;$&lt;hash&gt;
/// </summary>
public static class PasswordHasher
{
    public const int MemoryKiB = 65536;
    public const int Iterations = 3;
    public const int Parallelism = 4;
    public const int SaltBytes = 16;
    public const int HashBytes = 32;

    public static string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Derive(password, salt);
        return Format(salt, hash);
    }

    public static bool Verify(string password, string encoded)
    {
        if (!TryParse(encoded, out var salt, out var expected)) return false;
        var actual = Derive(password, salt);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    private static byte[] Derive(string password, byte[] salt)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(password))
        {
            Salt = salt,
            DegreeOfParallelism = Parallelism,
            Iterations = Iterations,
            MemorySize = MemoryKiB
        };
        return argon2.GetBytes(HashBytes);
    }

    private static string Format(byte[] salt, byte[] hash) =>
        $"$argon2id$v=19$m={MemoryKiB},t={Iterations},p={Parallelism}${Base64Url(salt)}${Base64Url(hash)}";

    private static bool TryParse(string encoded, out byte[] salt, out byte[] hash)
    {
        salt = [];
        hash = [];
        var parts = encoded.Split('$');
        // parts: ["", "argon2id", "v=19", "m=...,t=...,p=...", salt, hash]
        if (parts.Length != 6 || parts[1] != "argon2id" || parts[2] != "v=19") return false;
        try
        {
            salt = FromBase64Url(parts[4]);
            hash = FromBase64Url(parts[5]);
            return salt.Length == SaltBytes && hash.Length == HashBytes;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string s)
    {
        var padded = s.Replace('-', '+').Replace('_', '/');
        padded += (padded.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        return Convert.FromBase64String(padded);
    }
}
