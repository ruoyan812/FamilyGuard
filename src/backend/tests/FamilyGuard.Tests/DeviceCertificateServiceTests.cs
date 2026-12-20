using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.Options;
using FamilyGuard.Infrastructure.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace FamilyGuard.Tests;

/// <summary>设备 CA 加载：文件优先于环境变量（T10 部署可用性）。</summary>
public sealed class DeviceCertificateServiceTests
{
    private static string WriteTemp(string content, string suffix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"fg-ca-{Guid.NewGuid():N}{suffix}");
        File.WriteAllText(path, content);
        return path;
    }

    private static (string Cert, string Key) MakeCa()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=FamilyGuard Device CA, O=FamilyGuard", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        using var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        return (ca.ExportCertificatePem(), rsa.ExportPkcs8PrivateKeyPem());
    }

    private static string MakeCsr()
    {
        using var rsa = RSA.Create(2048);
        return new CertificateRequest("CN=test-device", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSigningRequestPem();
    }

    [Fact]
    public void Issue_FromPemFiles_Works()
    {
        var (certPem, keyPem) = MakeCa();
        var certFile = WriteTemp(certPem, ".pem");
        var keyFile = WriteTemp(keyPem, ".pem");
        try
        {
            var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
            {
                CaCertificateFile = certFile,
                CaPrivateKeyFile = keyFile
            }));
            var issued = svc.Issue(Guid.NewGuid().ToString(), MakeCsr(), DateTimeOffset.UtcNow.AddDays(365));
            Assert.Contains("BEGIN CERTIFICATE", issued.CertificatePem);
            Assert.NotEmpty(issued.Serial);
            Assert.Equal(64, issued.Sha256Fingerprint.Length);
        }
        finally
        {
            File.Delete(certFile);
            File.Delete(keyFile);
        }
    }

    [Fact]
    public void Issue_FromInlineBase64Pem_Works()
    {
        var (certPem, keyPem) = MakeCa();
        var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
        {
            CaCertificatePem = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(certPem)),
            CaPrivateKeyPem = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(keyPem))
        }));
        var issued = svc.Issue(Guid.NewGuid().ToString(), MakeCsr(), DateTimeOffset.UtcNow.AddDays(365));
        Assert.Contains("BEGIN CERTIFICATE", issued.CertificatePem);
    }

    [Fact]
    public void Issue_FileOverridesInline()
    {
        var (fileCert, fileKey) = MakeCa();
        var (inlineCert, inlineKey) = MakeCa();
        var certFile = WriteTemp(fileCert, ".pem");
        var keyFile = WriteTemp(fileKey, ".pem");
        try
        {
            var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
            {
                CaCertificateFile = certFile,
                CaPrivateKeyFile = keyFile,
                CaCertificatePem = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(inlineCert)),
                CaPrivateKeyPem = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(inlineKey))
            }));
            var issued = svc.Issue(Guid.NewGuid().ToString(), MakeCsr(), DateTimeOffset.UtcNow.AddDays(365));
            // 文件里的 CA 签发 → 链上应是 fileCert
            using var leaf = X509Certificate2.CreateFromPem(issued.CertificatePem);
            Assert.Equal("CN=FamilyGuard Device CA, O=FamilyGuard", leaf.Issuer);
        }
        finally
        {
            File.Delete(certFile);
            File.Delete(keyFile);
        }
    }

    [Fact]
    public void Issue_NoCaConfigured_Throws()
    {
        var svc = new DeviceCertificateService(Options.Create(new DeviceOptions()));
        Assert.Throws<InvalidOperationException>(() =>
            svc.Issue(Guid.NewGuid().ToString(), MakeCsr(), DateTimeOffset.UtcNow.AddDays(365)));
    }
}
