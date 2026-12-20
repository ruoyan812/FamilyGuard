using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.Options;
using Microsoft.Extensions.Options;

namespace FamilyGuard.Infrastructure.Services;

/// <summary>
/// V1 私有 CA：从配置加载 CA 证书/私钥，为设备 CSR 签发终端证书。
/// 生产应将 CA 私钥置于 HSM；配置注入方式保持接口一致。
/// </summary>
public sealed class DeviceCertificateService(IOptions<DeviceOptions> options) : IDeviceCertificateService
{
    private readonly DeviceOptions _opt = options.Value;

    public IssuedCertificate Issue(string deviceId, string csrPem, DateTimeOffset expiresAt)
    {
        using var ca = LoadCa();
        var csrDer = DecodePemBody(csrPem, "CERTIFICATE REQUEST");
        var csr = CertificateRequest.LoadSigningRequest(csrDer, HashAlgorithmName.SHA256);

        var request = new CertificateRequest(csr.SubjectName, csr.PublicKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.2") }, false)); // client auth
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName($"device-{deviceId}.familyguard.local");
        request.CertificateExtensions.Add(san.Build());

        var serial = RandomNumberGenerator.GetBytes(16);
        using var cert = request.Create(ca, DateTimeOffset.UtcNow.AddMinutes(-5), expiresAt, serial);

        return new IssuedCertificate(
            cert.ExportCertificatePem(),
            ca.ExportCertificatePem(),
            Convert.ToHexString(serial),
            Convert.ToHexString(SHA256.HashData(cert.RawData)),
            expiresAt);
    }

    private X509Certificate2 LoadCa()
    {
        var (certPem, keyPem) = LoadCaPem();
        if (string.IsNullOrWhiteSpace(certPem) || string.IsNullOrWhiteSpace(keyPem))
            throw new InvalidOperationException("Device CA certificate/key not configured.");
        return X509Certificate2.CreateFromPem(certPem, keyPem);
    }

    private (string Cert, string Key) LoadCaPem()
    {
        // 文件优先：长期私钥不必出现在环境变量中
        var cert = _opt.CaCertificateFile is { Length: > 0 } certFile
            ? File.ReadAllText(certFile)
            : DecodeOrEmpty(_opt.CaCertificatePem);
        var key = _opt.CaPrivateKeyFile is { Length: > 0 } keyFile
            ? File.ReadAllText(keyFile)
            : DecodeOrEmpty(_opt.CaPrivateKeyPem);
        return (cert, key);
    }

    private static string DecodeOrEmpty(string base64) =>
        string.IsNullOrWhiteSpace(base64) ? string.Empty : Decode(base64);

    private static string Decode(string base64) => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(base64));

    private static byte[] DecodePemBody(string pem, string label)
    {
        var start = pem.IndexOf($"-----BEGIN {label}-----", StringComparison.Ordinal);
        var end = pem.IndexOf($"-----END {label}-----", StringComparison.Ordinal);
        if (start < 0 || end < 0) throw new CryptographicException("Invalid PEM label.");
        start += $"-----BEGIN {label}-----".Length;
        var body = pem[start..end];
        return Convert.FromBase64String(new string(body.Where(c => !char.IsWhiteSpace(c)).ToArray()));
    }
}
