using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Application.Services;
using FamilyGuard.Infrastructure.Persistence;
using FamilyGuard.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class AuthServiceTests
{
    private static (AuthService service, AppDbContext db) CreateService(int maxFailed = 5)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new AppDbContext(options);
        var authOptions = Options.Create(new AuthOptions
        {
            JwtSigningKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()),
            MasterKey = Convert.ToBase64String(Enumerable.Range(33, 32).Select(i => (byte)i).ToArray()),
            MaxFailedLogins = maxFailed
        });
        ITokenService tokens = new JwtTokenService(authOptions);
        return (new AuthService(db, tokens, authOptions), db);
    }

    private const string Strong = "Str0ng!Passw0rd#2026";

    [Fact]
    public async Task Register_WithStrongPassword_ReturnsEnroll()
    {
        var (svc, _) = CreateService();
        var result = await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        Assert.NotEmpty(result.Secret);
        Assert.Contains("otpauth://", result.OtpauthUri);
        Assert.Equal(10, result.RecoveryCodes.Count);
    }

    [Theory]
    [InlineData("short")]
    [InlineData("alllowercase")]
    [InlineData("12345678")]
    [InlineData("!!!!!!!!")]
    [InlineData("Abcdefgh")]
    public async Task Register_WithWeakPassword_Throws(string weak)
    {
        var (svc, _) = CreateService();
        await Assert.ThrowsAsync<ValidationException>(() =>
            svc.RegisterAsync(new RegisterRequest("parent@example.com", weak)));
    }

    [Fact]
    public async Task RecoverPassword_ValidTotp_RotatesSecretAndResetsPassword()
    {
        var (svc, db) = CreateService();
        var enroll = await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        // 完成首次绑定，使 TotpEnabled=true
        var login = await svc.LoginAsync(new LoginRequest("parent@example.com", Strong));
        var code = FamilyGuard.Security.Totp.GenerateCode(
            FamilyGuard.Security.Totp.FromBase32(enroll.Secret), DateTimeOffset.UtcNow);
        await svc.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, code));

        var newEnroll = await svc.RecoverPasswordAsync(new PasswordRecoverRequest(
            "parent@example.com", code, "N3w!Passw0rd#2026"));

        Assert.NotEqual(enroll.Secret, newEnroll.Secret);
        Assert.Contains("otpauth://", newEnroll.OtpauthUri);
        var account = await db.Accounts.FirstAsync();
        Assert.False(account.TotpEnabled);
        Assert.True(FamilyGuard.Security.PasswordHasher.Verify("N3w!Passw0rd#2026", account.PasswordHash));
        // 旧会话全部吊销
        Assert.All(db.Sessions, s => Assert.NotNull(s.RevokedAt));
        // 新密码可登录，旧密码不可
        await svc.LoginAsync(new LoginRequest("parent@example.com", "N3w!Passw0rd#2026"));
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            svc.LoginAsync(new LoginRequest("parent@example.com", Strong)));
    }

    [Fact]
    public async Task RecoverPassword_WrongTotp_Throws()
    {
        var (svc, _) = CreateService();
        var enroll = await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        var login = await svc.LoginAsync(new LoginRequest("parent@example.com", Strong));
        var code = FamilyGuard.Security.Totp.GenerateCode(
            FamilyGuard.Security.Totp.FromBase32(enroll.Secret), DateTimeOffset.UtcNow);
        await svc.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, code));

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            svc.RecoverPasswordAsync(new PasswordRecoverRequest(
                "parent@example.com", "000000", "N3w!Passw0rd#2026")));
    }

    [Fact]
    public async Task RecoverPassword_UnboundAccount_Throws()
    {
        var (svc, _) = CreateService();
        await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            svc.RecoverPasswordAsync(new PasswordRecoverRequest(
                "parent@example.com", "123456", "N3w!Passw0rd#2026")));
    }

    [Fact]
    public async Task Register_DuplicateEmail_ThrowsConflict()
    {
        var (svc, _) = CreateService();
        await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        await Assert.ThrowsAsync<ConflictException>(() =>
            svc.RegisterAsync(new RegisterRequest("PARENT@example.com", Strong)));
    }

    [Fact]
    public async Task Login_WrongPassword_ThrowsUnauthorized()
    {
        var (svc, _) = CreateService();
        await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            svc.LoginAsync(new LoginRequest("parent@example.com", "Wrong!Passw0rd#1")));
    }

    [Fact]
    public async Task Login_CorrectPassword_ReturnsTotpRequired()
    {
        var (svc, _) = CreateService();
        await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        var result = await svc.LoginAsync(new LoginRequest("parent@example.com", Strong));
        Assert.Equal("totp_required", result.Status);
        Assert.NotNull(result.ChallengeId);
        Assert.NotNull(result.Enroll);
        Assert.Null(result.Tokens);
    }

    [Fact]
    public async Task Login_AfterMaxFailures_LocksAccount()
    {
        var (svc, db) = CreateService(maxFailed: 3);
        await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        for (var i = 0; i < 3; i++)
            await Assert.ThrowsAsync<UnauthorizedException>(() =>
                svc.LoginAsync(new LoginRequest("parent@example.com", "Wrong!Passw0rd#1")));

        var account = await db.Accounts.FirstAsync();
        Assert.NotNull(account.LockedUntil);
        Assert.True(account.LockedUntil > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task PasswordHasher_Verify_IsCorrect()
    {
        Assert.True(FamilyGuard.Security.PasswordHasher.Verify(Strong, FamilyGuard.Security.PasswordHasher.Hash(Strong)));
        Assert.False(FamilyGuard.Security.PasswordHasher.Verify("other", FamilyGuard.Security.PasswordHasher.Hash(Strong)));
    }
}
