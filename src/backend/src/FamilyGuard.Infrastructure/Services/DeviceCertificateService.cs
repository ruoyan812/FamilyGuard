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

        var request = BuildLeafRequest(csr);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, false));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new Oid("1.3.6.1.5.5.7.3.2") }, false)); // client auth
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName($"device-{deviceId}.familyguard.local");
        request.CertificateExtensions.Add(san.Build());

        var serial = RandomNumberGenerator.GetBytes(16);
        using var cert = Sign(request, ca, DateTimeOffset.UtcNow.AddMinutes(-5), expiresAt, serial);

        return new IssuedCertificate(
            cert.ExportCertificatePem(),
            ca.ExportCertificatePem(),
            Convert.ToHexString(serial),
            Convert.ToHexString(SHA256.HashData(cert.RawData)),
            expiresAt);
    }

    /// <summary>
    /// 按 CSR 里的公钥算法构造叶子证书请求（RSA / ECDSA 都要支持）。
    /// </summary>
    private static CertificateRequest BuildLeafRequest(CertificateRequest csr)
    {
        // 公钥算法必须是 RSA 时才用带 padding 的构造函数；ECDSA 用无 padding 的重载。
        var rsa = csr.PublicKey.GetRSAPublicKey();
        if (rsa is not null)
        {
            using (rsa)
                return new CertificateRequest(csr.SubjectName, csr.PublicKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        var ecdsa = csr.PublicKey.GetECDsaPublicKey();
        if (ecdsa is not null)
        {
            using (ecdsa)
                return new CertificateRequest(csr.SubjectName, csr.PublicKey, HashAlgorithmName.SHA256);
        }

        throw new CryptographicException($"不支持的 CSR 公钥算法：{csr.PublicKey.Oid.Value ?? csr.PublicKey.Oid.FriendlyName}。");
    }

    /// <summary>
    /// 用 CA 私钥签发叶子证书。
    ///
    /// 关键：这里必须走 <see cref="X509SignatureGenerator"/> 重载，而不是
    /// <c>CertificateRequest.Create(X509Certificate2)</c>。后者要求叶子公钥算法与 CA
    /// 公钥算法**完全一致**，否则抛 "The issuer certificate public key algorithm does not
    /// match the value for this certificate request"。生产 CA 是 RSA-4096，而设备端
    /// 通常用 ECDSA P-256 生成密钥对 —— 用前者会让所有 ECDSA 设备绑定失败。
    /// X509SignatureGenerator 让 CA 用自己的私钥去签任意公钥算法的叶子证书（标准做法）。
    /// </summary>
    private static X509Certificate2 Sign(
        CertificateRequest request,
        X509Certificate2 ca,
        DateTimeOffset notBefore,
        DateTimeOffset notAfter,
        byte[] serial)
    {
        using var caRsa = ca.GetRSAPrivateKey();
        if (caRsa is not null)
        {
            var generator = X509SignatureGenerator.CreateForRSA(caRsa, RSASignaturePadding.Pkcs1);
            return request.Create(ca.SubjectName, generator, notBefore, notAfter, serial);
        }

        using var caEcdsa = ca.GetECDsaPrivateKey();
        if (caEcdsa is not null)
        {
            var generator = X509SignatureGenerator.CreateForECDsa(caEcdsa);
            return request.Create(ca.SubjectName, generator, notBefore, notAfter, serial);
        }

        throw new CryptographicException("CA 私钥既不是 RSA 也不是 ECDSA，无法签发设备证书。");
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
            ? ReadSecretFile(certFile, "CA 证书")
            : DecodeOrEmpty(_opt.CaCertificatePem);
        var key = _opt.CaPrivateKeyFile is { Length: > 0 } keyFile
            ? ReadSecretFile(keyFile, "CA 私钥")
            : DecodeOrEmpty(_opt.CaPrivateKeyPem);
        return (cert, key);
    }

    /// <summary>
    /// 读取密钥文件。权限不足是最常见的部署问题（容器内非 root 用户读不到宿主机 0600 的私钥），
    /// 这里给出可操作的错误信息，避免原始 UnauthorizedAccessException 冒泡成无意义的 500。
    /// </summary>
    private static string ReadSecretFile(string path, string what)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new InvalidOperationException(
                $"无法读取{what}文件 {path}：权限不足。容器以非 root 用户运行时，" +
                "密钥文件需对该用户可读（例如属组设为容器 gid、权限 640）。", ex);
        }
        catch (FileNotFoundException ex)
        {
            throw new InvalidOperationException($"未找到{what}文件 {path}。", ex);
        }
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
