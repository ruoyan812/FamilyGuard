using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace FamilyGuard.Security;

/// <summary>生成 V1 私有 CA 自签证书/私钥（PEM）。用于本地开发与测试；生产用 HSM 生成。</summary>
public static class CaKeyPair
{
    public static (string CertPem, string KeyPem) Generate(string commonName = "FamilyGuard Dev CA")
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest($"CN={commonName}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        using var cert = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        return (cert.ExportCertificatePem(), rsa.ExportRSAPrivateKeyPem());
    }
}
