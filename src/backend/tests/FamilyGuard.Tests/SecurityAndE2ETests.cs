using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Application.Services;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Infrastructure.Persistence;
using FamilyGuard.Infrastructure.Services;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace FamilyGuard.Tests;

/// <summary>T10 安全测试与端到端联调。</summary>
public sealed class SecurityAndE2ETests
{
    private static (AppDbContext db, AuthService auth, DeviceService devices, PolicyService policies,
        CommandService commands, ReportService reports, SessionSigningService signing, ConnectionRegistry conn) Build()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var authOpt = Options.Create(new AuthOptions
        {
            JwtSigningKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()),
            MasterKey = Convert.ToBase64String(Enumerable.Range(33, 32).Select(i => (byte)i).ToArray())
        });
        ITokenService tokens = new JwtTokenService(authOpt);
        var auth = new AuthService(db, tokens, authOpt);
        var signing = new SessionSigningService(db, authOpt);
        var certs = new StubCertService();
        var devices = new DeviceService(db, certs, Options.Create(new DeviceOptions()));
        var policies = new PolicyService(db);
        var conn = new ConnectionRegistry();
        var audit = new AuditService(db);
        var commands = new CommandService(db, conn, signing, audit);
        var reports = new ReportService(db);
        return (db, auth, devices, policies, commands, reports, signing, conn);
    }

    private static string Csr()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=e2e-device", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return req.CreateSigningRequestPem();
    }

    [Fact]
    public async Task E2E_RegisterToReport_HappyPath()
    {
        var (db, auth, devices, policies, commands, reports, _, conn) = Build();
        const string pw = "Str0ng!Passw0rd#2026";

        // 1. 注册 + 登录 + TOTP
        var enroll = await auth.RegisterAsync(new RegisterRequest("parent@example.com", pw));
        var login = await auth.LoginAsync(new LoginRequest("parent@example.com", pw));
        var code = Totp.GenerateCode(Totp.FromBase32(enroll.Secret), DateTimeOffset.UtcNow);
        var pair = await auth.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, code));
        Assert.NotEmpty(pair.AccessToken);
        var owner = (await db.Accounts.FirstAsync()).Id;
        var session = await db.Sessions.FirstAsync();

        // 2. 设备绑定 + 设密码
        var binding = await devices.CreateBindingCodeAsync(owner, new CreateBindingRequest("孩子电脑", "windows"));
        var bound = await devices.BindAsync(new BindRequest(binding.Code, Csr(), "1.0.0"));
        await devices.SetPasswordAsync(owner, bound.DeviceId, new SetDevicePasswordRequest("Device!Pass2026#"));

        // 3. 策略 + 模式切换
        await policies.SetPolicyAsync(owner, new SetPolicyRequest("device", bound.DeviceId,
            new PolicyPayloadDto([new TimeWindowDto("18:00", "21:00", [1, 2, 3, 4, 5])], 120, [], 1), "sig"));
        await policies.SetModeAsync(owner, "global");

        // 4. 远程解锁（签名指令 → 设备收到 → 审计）
        var received = new List<string>();
        conn.RegisterAgent(bound.DeviceId, "agent", m => { received.Add(m); return Task.CompletedTask; });
        var ack = await commands.RemoteUnlockAsync(owner, session.Id, bound.DeviceId, "parent_remote");
        Assert.Equal("accepted", ack.Status);
        Assert.Single(received);

        // 5. 报表可见（家长）
        var audit = await reports.QueryAuditAsync(owner, new AuditQuery(bound.DeviceId, null, null, null, 50));
        Assert.Contains(audit.Items, e => e.EventType == "remote_unlock");
    }

    [Fact]
    public void Security_TamperedSignature_Rejected()
    {
        var (priv, pub) = Signing.GenerateKeyPair();
        using var key = Signing.LoadPrivateKey(priv);
        var input = Signing.CommandSigningInput(Guid.NewGuid(), "remote_unlock", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), "n");
        var sig = Signing.Sign(key, input);
        using var pubKey = Signing.LoadPublicKey(pub);
        Assert.False(Signing.Verify(pubKey, input + "tampered", sig));
    }

    [Fact]
    public async Task Security_ChildCannotReachReports()
    {
        // 服务层按 ownerId 强制隔离：不同家长/孩子无 owner 上下文拿不到数据
        var (db, _, _, _, _, reports, _, _) = Build();
        var owner = Guid.NewGuid();
        db.Devices.Add(new Device { Id = Guid.NewGuid(), OwnerId = owner, DisplayName = "x", Platform = "windows", Status = "active", CreatedAt = DateTimeOffset.UtcNow });
        db.AuditEvents.Add(new AuditEvent { OwnerId = owner, EventType = "unlocked", Actor = "child", OccurredAt = DateTimeOffset.UtcNow, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();

        var page = await reports.QueryAuditAsync(Guid.NewGuid(), new AuditQuery(null, null, null, null, 50));
        Assert.Empty(page.Items);
    }

    [Fact]
    public void Security_PasswordHashIsSalted()
    {
        var h1 = PasswordHasher.Hash("Same!Pass1234#");
        var h2 = PasswordHasher.Hash("Same!Pass1234#");
        Assert.NotEqual(h1, h2);
        Assert.True(PasswordHasher.Verify("Same!Pass1234#", h1));
        Assert.True(PasswordHasher.Verify("Same!Pass1234#", h2));
    }

    private sealed class StubCertService : IDeviceCertificateService
    {
        public IssuedCertificate Issue(string deviceId, string csrPem, DateTimeOffset expiresAt)
        {
            using var rsa = RSA.Create(2048);
            var req = new CertificateRequest("CN=Stub CA", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            using var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
            var body = csrPem.Replace("-----BEGIN CERTIFICATE REQUEST-----", "").Replace("-----END CERTIFICATE REQUEST-----", "");
            var der = Convert.FromBase64String(new string(body.Where(c => !char.IsWhiteSpace(c)).ToArray()));
            var csr = CertificateRequest.LoadSigningRequest(der, HashAlgorithmName.SHA256);
            var leafReq = new CertificateRequest(csr.SubjectName, csr.PublicKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var serial = RandomNumberGenerator.GetBytes(16);
            using var leaf = leafReq.Create(ca, DateTimeOffset.UtcNow, expiresAt, serial);
            return new IssuedCertificate(leaf.ExportCertificatePem(), ca.ExportCertificatePem(), Convert.ToHexString(serial), Convert.ToHexString(SHA256.HashData(leaf.RawData)), expiresAt);
        }
    }
}
