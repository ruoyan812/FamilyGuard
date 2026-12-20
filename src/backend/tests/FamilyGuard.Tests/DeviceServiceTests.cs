using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Application.Services;
using FamilyGuard.Infrastructure.Persistence;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class DeviceServiceTests
{
    private static (DeviceService service, AppDbContext db) Create()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var db = new AppDbContext(options);
        var devOptions = Options.Create(new DeviceOptions { BindingCodeMinutes = 10, CertificateDays = 365 });
        var service = new DeviceService(db, new FakeCertService(), devOptions);
        return (service, db);
    }

    private static string MakeCsrPem()
    {
        using var rsa = RSA.Create(2048);
        var req = new CertificateRequest("CN=test-device", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return req.CreateSigningRequestPem();
    }

    [Fact]
    public async Task CreateBindingCode_ReturnsOneTimeCode()
    {
        var (svc, _) = Create();
        var result = await svc.CreateBindingCodeAsync(Guid.NewGuid(), new CreateBindingRequest("孩子电脑", "windows"));
        Assert.NotEmpty(result.Code);
        Assert.Contains("familyguard://bind", result.QrPayload);
        Assert.True(result.ExpiresAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task CreateBindingCode_InvalidPlatform_Throws()
    {
        var (svc, _) = Create();
        await Assert.ThrowsAsync<ValidationException>(() =>
            svc.CreateBindingCodeAsync(Guid.NewGuid(), new CreateBindingRequest("x", "macos")));
    }

    [Fact]
    public async Task Bind_WithValidCode_CreatesActiveDevice()
    {
        var (svc, db) = Create();
        var owner = Guid.NewGuid();
        var code = await svc.CreateBindingCodeAsync(owner, new CreateBindingRequest("孩子电脑", "windows"));
        var result = await svc.BindAsync(new BindRequest(code.Code, MakeCsrPem(), "1.0.0"));

        var device = await db.Devices.FindAsync(result.DeviceId);
        Assert.NotNull(device);
        Assert.Equal("active", device.Status);
        Assert.Equal(owner, device.OwnerId);
        Assert.NotEmpty(result.Certificate);
    }

    [Fact]
    public async Task Bind_CodeReused_ThrowsConflict()
    {
        var (svc, _) = Create();
        var code = await svc.CreateBindingCodeAsync(Guid.NewGuid(), new CreateBindingRequest("x", "linux"));
        await svc.BindAsync(new BindRequest(code.Code, MakeCsrPem(), "1.0.0"));
        await Assert.ThrowsAsync<ConflictException>(() =>
            svc.BindAsync(new BindRequest(code.Code, MakeCsrPem(), "1.0.0")));
    }

    [Fact]
    public async Task Bind_WrongCode_ThrowsUnauthorized()
    {
        var (svc, _) = Create();
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            svc.BindAsync(new BindRequest("not-a-code", MakeCsrPem(), "1.0.0")));
    }

    [Fact]
    public async Task SetPassword_StoresHashNotPlaintext()
    {
        var (svc, db) = Create();
        var owner = Guid.NewGuid();
        var code = await svc.CreateBindingCodeAsync(owner, new CreateBindingRequest("x", "windows"));
        var bound = await svc.BindAsync(new BindRequest(code.Code, MakeCsrPem(), "1.0.0"));

        await svc.SetPasswordAsync(owner, bound.DeviceId, new SetDevicePasswordRequest("Device!Pass2026#"));

        var secret = await db.DeviceSecrets.FindAsync(bound.DeviceId);
        Assert.NotNull(secret?.PasswordHash);
        Assert.StartsWith("$argon2id$", secret.PasswordHash);
        Assert.DoesNotContain("Device!Pass2026#", secret.PasswordHash);
    }

    [Fact]
    public async Task List_OnlyReturnsOwnedDevices()
    {
        var (svc, _) = Create();
        var ownerA = Guid.NewGuid();
        var ownerB = Guid.NewGuid();
        var codeA = await svc.CreateBindingCodeAsync(ownerA, new CreateBindingRequest("A", "windows"));
        var codeB = await svc.CreateBindingCodeAsync(ownerB, new CreateBindingRequest("B", "linux"));
        await svc.BindAsync(new BindRequest(codeA.Code, MakeCsrPem(), "1.0.0"));
        await svc.BindAsync(new BindRequest(codeB.Code, MakeCsrPem(), "1.0.0"));

        var list = await svc.ListAsync(ownerA);
        Assert.Single(list);
        Assert.Equal("A", list[0].DisplayName);
    }

    [Fact]
    public async Task Get_NotOwned_ThrowsNotFound()
    {
        var (svc, _) = Create();
        var code = await svc.CreateBindingCodeAsync(Guid.NewGuid(), new CreateBindingRequest("x", "windows"));
        var bound = await svc.BindAsync(new BindRequest(code.Code, MakeCsrPem(), "1.0.0"));
        await Assert.ThrowsAsync<NotFoundException>(() => svc.GetAsync(Guid.NewGuid(), bound.DeviceId));
    }

    [Fact]
    public async Task Revoke_SetsStatusRevoked()
    {
        var (svc, db) = Create();
        var owner = Guid.NewGuid();
        var code = await svc.CreateBindingCodeAsync(owner, new CreateBindingRequest("x", "windows"));
        var bound = await svc.BindAsync(new BindRequest(code.Code, MakeCsrPem(), "1.0.0"));
        await svc.RevokeAsync(owner, bound.DeviceId);
        Assert.Equal("revoked", (await db.Devices.FindAsync(bound.DeviceId))!.Status);
    }

    private sealed class FakeCertService : IDeviceCertificateService
    {
        public IssuedCertificate Issue(string deviceId, string csrPem, DateTimeOffset expiresAt)
        {
            using var rsa = RSA.Create(2048);
            var req = new CertificateRequest("CN=Fake CA", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            using var ca = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
            var body = csrPem.Replace("-----BEGIN CERTIFICATE REQUEST-----", "").Replace("-----END CERTIFICATE REQUEST-----", "");
            var csrDer = Convert.FromBase64String(new string(body.Where(c => !char.IsWhiteSpace(c)).ToArray()));
            var csr = CertificateRequest.LoadSigningRequest(csrDer, HashAlgorithmName.SHA256);
            var leafReq = new CertificateRequest(csr.SubjectName, csr.PublicKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var serial = RandomNumberGenerator.GetBytes(16);
            using var leaf = leafReq.Create(ca, DateTimeOffset.UtcNow, expiresAt, serial);
            return new IssuedCertificate(leaf.ExportCertificatePem(), ca.ExportCertificatePem(), Convert.ToHexString(serial), Convert.ToHexString(SHA256.HashData(leaf.RawData)), expiresAt);
        }
    }
}
