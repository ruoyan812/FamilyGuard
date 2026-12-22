using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyGuard.Application.Options;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Infrastructure.Persistence;
using FamilyGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace FamilyGuard.Tests;

/// <summary>
/// 生产缺陷回归测试。
///
/// 这些缺陷是在生产服务器上真实跑出来的，CI 之前没发现的原因有两个：
/// 1. 单测用 InMemory provider —— 它**不校验外键约束**，也不按外键关系排命令顺序；
/// 2. 证书测试只用 RSA CSR —— 恰好与测试里生成的 RSA CA 同算法，
///    掩盖了「生产 CA 是 RSA、设备端用 ECDSA」时的算法不匹配。
/// </summary>
public sealed class ProductionDefectTests
{
    // ---------------------------------------------------------------- 外键关系

    /// <summary>
    /// EF 模型必须声明与数据库一致的外键关系。
    ///
    /// 缺失时 EF 无法建立命令依赖图，SaveChanges 会把
    /// `UPDATE binding_codes SET device_id=...` 排在 `INSERT INTO devices` 之前，
    /// 真实 Postgres 上直接触发 23503 外键约束错误 → 设备绑定 100% 失败。
    /// </summary>
    [Fact]
    public void EfModel_DeclaresAllForeignKeysMatchingDatabase()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        AssertForeignKey(db, typeof(Device), "OwnerId", typeof(Account));
        AssertForeignKey(db, typeof(DeviceSecret), "DeviceId", typeof(Device));
        AssertForeignKey(db, typeof(BindingCode), "OwnerId", typeof(Account));
        AssertForeignKey(db, typeof(BindingCode), "DeviceId", typeof(Device));
        AssertForeignKey(db, typeof(Policy), "OwnerId", typeof(Account));
        AssertForeignKey(db, typeof(Policy), "DeviceId", typeof(Device));
        AssertForeignKey(db, typeof(LimitMode), "OwnerId", typeof(Account));
        AssertForeignKey(db, typeof(AuditEvent), "OwnerId", typeof(Account));
        AssertForeignKey(db, typeof(AuditEvent), "DeviceId", typeof(Device));
        AssertForeignKey(db, typeof(UsageDaily), "DeviceId", typeof(Device));
        AssertForeignKey(db, typeof(Session), "AccountId", typeof(Account));
    }

    private static void AssertForeignKey(AppDbContext db, Type dependent, string property, Type principal)
    {
        var entity = db.Model.FindEntityType(dependent);
        Assert.NotNull(entity);
        var fk = entity!.GetForeignKeys().FirstOrDefault(f =>
            f.Properties.Count == 1 && f.Properties[0].Name == property
            && f.PrincipalEntityType.ClrType == principal);
        Assert.True(fk is not null,
            $"{dependent.Name}.{property} → {principal.Name} 的外键关系缺失。" +
            " 缺失会让 EF 无法排序 INSERT/UPDATE，生产上表现为设备绑定报外键约束错误。");
    }

    // ---------------------------------------------------------------- 证书算法

    /// <summary>
    /// 生产 CA 是 RSA-4096，设备端通常用 ECDSA P-256 生成密钥对。
    /// CA 与叶子公钥算法不一致时必须仍能签发（走 X509SignatureGenerator）。
    /// </summary>
    [Fact]
    public void Issue_RsaCaWithEcdsaCsr_Succeeds()
    {
        var (certPem, keyPem) = MakeCa(RsaCa);
        var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
        {
            CaCertificateFile = WriteTemp(certPem, ".pem"),
            CaPrivateKeyFile = WriteTemp(keyPem, ".pem")
        }));

        var issued = svc.Issue(Guid.NewGuid().ToString(), MakeEcdsaCsr(), DateTimeOffset.UtcNow.AddDays(365));

        using var leaf = X509Certificate2.CreateFromPem(issued.CertificatePem);
        // 叶子公钥是 ECDSA，但签发者是 RSA CA —— 链仍然成立
        Assert.Equal("1.2.840.10045.2.1", leaf.PublicKey.Oid.Value);
        Assert.Equal("CN=FamilyGuard Device CA", leaf.Issuer);
    }

    /// <summary>RSA CSR + RSA CA 仍是主路径，不能被回归。</summary>
    [Fact]
    public void Issue_RsaCaWithRsaCsr_Succeeds()
    {
        var (certPem, keyPem) = MakeCa(RsaCa);
        var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
        {
            CaCertificateFile = WriteTemp(certPem, ".pem"),
            CaPrivateKeyFile = WriteTemp(keyPem, ".pem")
        }));

        var issued = svc.Issue(Guid.NewGuid().ToString(), MakeRsaCsr(), DateTimeOffset.UtcNow.AddDays(365));

        using var leaf = X509Certificate2.CreateFromPem(issued.CertificatePem);
        Assert.Equal("CN=FamilyGuard Device CA", leaf.Issuer);
    }

    /// <summary>ECDSA CA 签发 ECDSA 设备也要能工作（CA 算法不写死为 RSA）。</summary>
    [Fact]
    public void Issue_EcdsaCaWithEcdsaCsr_Succeeds()
    {
        var (certPem, keyPem) = MakeCa(EcdsaCa);
        var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
        {
            CaCertificateFile = WriteTemp(certPem, ".pem"),
            CaPrivateKeyFile = WriteTemp(keyPem, ".pem")
        }));

        var issued = svc.Issue(Guid.NewGuid().ToString(), MakeEcdsaCsr(), DateTimeOffset.UtcNow.AddDays(365));

        using var leaf = X509Certificate2.CreateFromPem(issued.CertificatePem);
        Assert.Equal("CN=FamilyGuard Device CA", leaf.Issuer);
    }

    // ---------------------------------------------------------------- CA 文件读取

    /// <summary>
    /// CA 私钥文件不可读时必须给出明确异常，而不是 UnauthorizedAccessException
    /// 冒泡成 500（生产上正是这个原因导致设备绑定全线失败）。
    /// </summary>
    [Fact]
    public void Issue_CaPrivateKeyUnreadable_ThrowsInformativeError()
    {
        var (certPem, _) = MakeCa(RsaCa);
        var certFile = WriteTemp(certPem, ".pem");
        var missingKey = Path.Combine(Path.GetTempPath(), $"fg-missing-{Guid.NewGuid():N}.pem");
        try
        {
            var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
            {
                CaCertificateFile = certFile,
                CaPrivateKeyFile = missingKey
            }));
            var ex = Assert.Throws<InvalidOperationException>(() =>
                svc.Issue(Guid.NewGuid().ToString(), MakeRsaCsr(), DateTimeOffset.UtcNow.AddDays(365)));
            Assert.Contains("CA 私钥", ex.Message);
            Assert.Contains(missingKey, ex.Message);
        }
        finally
        {
            File.Delete(certFile);
        }
    }

    /// <summary>
    /// CA 私钥文件权限不足（生产真实故障：宿主机 0600 root:root，容器内非 root 读不到）
    /// 必须转成可操作的 InvalidOperationException，而不是 UnauthorizedAccessException。
    /// </summary>
    [Fact]
    public void Issue_CaPrivateKeyPermissionDenied_ThrowsInformativeError()
    {
        if (OperatingSystem.IsWindows()) return; // Windows 上无法用 chmod 模拟 POSIX 权限

        var (certPem, keyPem) = MakeCa(RsaCa);
        var certFile = WriteTemp(certPem, ".pem");
        var keyFile = WriteTemp(keyPem, ".pem");
        try
        {
            File.SetUnixFileMode(keyFile, UnixFileMode.UserRead);
            var svc = new DeviceCertificateService(Options.Create(new DeviceOptions
            {
                CaCertificateFile = certFile,
                CaPrivateKeyFile = keyFile
            }));
            var ex = Assert.Throws<InvalidOperationException>(() =>
                svc.Issue(Guid.NewGuid().ToString(), MakeRsaCsr(), DateTimeOffset.UtcNow.AddDays(365)));
            Assert.Contains("权限不足", ex.Message);
        }
        finally
        {
            File.Delete(certFile);
            File.Delete(keyFile);
        }
    }

    private const bool RsaCa = true;
    private const bool EcdsaCa = false;

    private static string WriteTemp(string content, string suffix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"fg-ca-{Guid.NewGuid():N}{suffix}");
        File.WriteAllText(path, content);
        return path;
    }

    private static (string Cert, string Key) MakeCa(bool rsa)
    {
        if (rsa)
        {
            using var key = RSA.Create(2048);
            var req = new CertificateRequest("CN=FamilyGuard Device CA", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
            using var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
            return (ca.ExportCertificatePem(), key.ExportPkcs8PrivateKeyPem());
        }

        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var ecReq = new CertificateRequest("CN=FamilyGuard Device CA", ec, HashAlgorithmName.SHA256);
        ecReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        ecReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        using var ecCa = ecReq.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(10));
        return (ecCa.ExportCertificatePem(), ec.ExportPkcs8PrivateKeyPem());
    }

    private static string MakeRsaCsr()
    {
        using var rsa = RSA.Create(2048);
        return new CertificateRequest("CN=test-device", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSigningRequestPem();
    }

    private static string MakeEcdsaCsr()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return new CertificateRequest("CN=test-device", ec, HashAlgorithmName.SHA256)
            .CreateSigningRequestPem();
    }
}
