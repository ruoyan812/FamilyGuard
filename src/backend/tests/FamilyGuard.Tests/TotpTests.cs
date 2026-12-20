using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Application.Services;
using FamilyGuard.Infrastructure.Persistence;
using FamilyGuard.Infrastructure.Services;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class TotpTests
{
    private static (AuthService service, AppDbContext db) CreateService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new AppDbContext(options);
        var authOptions = Options.Create(new AuthOptions
        {
            JwtSigningKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()),
            MasterKey = Convert.ToBase64String(Enumerable.Range(33, 32).Select(i => (byte)i).ToArray())
        });
        ITokenService tokens = new JwtTokenService(authOptions);
        return (new AuthService(db, tokens, authOptions), db);
    }

    private const string Strong = "Str0ng!Passw0rd#2026";

    [Fact]
    public async Task Verify_WithValidTotpCode_ReturnsTokensAndEnablesTotp()
    {
        var (svc, db) = CreateService();
        var enroll = await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        var login = await svc.LoginAsync(new LoginRequest("parent@example.com", Strong));

        var code = Totp.GenerateCode(Totp.FromBase32(enroll.Secret), DateTimeOffset.UtcNow);
        var tokens = await svc.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, code));

        Assert.NotEmpty(tokens.AccessToken);
        Assert.NotEmpty(tokens.RefreshToken);
        var account = await db.Accounts.FirstAsync();
        Assert.True(account.TotpEnabled);
        var session = await db.Sessions.FirstAsync();
        Assert.False(session.TotpPending);
        Assert.Null(session.ChallengeId);
    }

    [Fact]
    public async Task Verify_WithRecoveryCode_EnablesTotpAndConsumesCode()
    {
        var (svc, db) = CreateService();
        var enroll = await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        var login = await svc.LoginAsync(new LoginRequest("parent@example.com", Strong));

        var recovery = enroll.RecoveryCodes[0];
        var tokens = await svc.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, recovery));

        Assert.NotEmpty(tokens.AccessToken);
        var account = await db.Accounts.FirstAsync();
        Assert.True(account.TotpEnabled);

        // 恢复码用后即失效
        var remaining = System.Text.Json.JsonSerializer.Deserialize<string[]>(account.RecoveryCodesJson)!;
        Assert.Equal(9, remaining.Length);
    }

    [Fact]
    public async Task Verify_WithWrongCode_Throws()
    {
        var (svc, _) = CreateService();
        await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        var login = await svc.LoginAsync(new LoginRequest("parent@example.com", Strong));
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            svc.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, "000000")));
    }

    [Fact]
    public async Task Verify_ChallengeReplayed_Throws()
    {
        var (svc, _) = CreateService();
        var enroll = await svc.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        var login = await svc.LoginAsync(new LoginRequest("parent@example.com", Strong));
        var code = Totp.GenerateCode(Totp.FromBase32(enroll.Secret), DateTimeOffset.UtcNow);

        await svc.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, code));
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            svc.VerifyTotpAsync(new TotpVerifyRequest(login.ChallengeId!, code)));
    }

    [Fact]
    public void Totp_CodeIsSixDigitsAndVerifies()
    {
        var secret = Totp.GenerateSecret();
        var code = Totp.GenerateCode(secret, DateTimeOffset.UtcNow);
        Assert.Matches("^[0-9]{6}$", code);
        Assert.True(Totp.Verify(secret, code, DateTimeOffset.UtcNow));
        Assert.False(Totp.Verify(secret, code, DateTimeOffset.UtcNow.AddMinutes(10)));
    }
}
