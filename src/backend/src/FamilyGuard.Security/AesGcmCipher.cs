using System.Security.Cryptography;
using System.Text;

namespace FamilyGuard.Security;

/// <summary>
/// AES-GCM encryption for secrets at rest (TOTP secret, local key material).
/// Per docs/05-security-spec.md section 6.
/// Nonce (12 bytes) is random and prepended to the ciphertext.
/// AAD binds ciphertext to an account/device id to prevent swapping.
/// </summary>
public static class AesGcmCipher
{
    public const int KeyBytes = 32;
    public const int NonceBytes = 12;
    public const int TagBytes = 16;

    public static byte[] GenerateKey() => RandomNumberGenerator.GetBytes(KeyBytes);

    public static string Encrypt(string plaintext, byte[] key, string associatedData)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeyBytes) throw new ArgumentException($"Key must be {KeyBytes} bytes.", nameof(key));
        var nonce = RandomNumberGenerator.GetBytes(NonceBytes);
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagBytes];
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plain, cipher, tag, Encoding.UTF8.GetBytes(associatedData));
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray());
    }

    public static string Decrypt(string encoded, byte[] key, string associatedData)
    {
        ArgumentNullException.ThrowIfNull(key);
        var blob = Convert.FromBase64String(encoded);
        if (blob.Length < NonceBytes + TagBytes) throw new FormatException("Ciphertext too short.");
        var nonce = blob[..NonceBytes];
        var tag = blob[NonceBytes..(NonceBytes + TagBytes)];
        var cipher = blob[(NonceBytes + TagBytes)..];
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(key, TagBytes);
        aes.Decrypt(nonce, cipher, tag, plain, Encoding.UTF8.GetBytes(associatedData));
        return Encoding.UTF8.GetString(plain);
    }
}
