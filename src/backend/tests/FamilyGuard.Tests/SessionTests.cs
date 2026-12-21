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

public sealed class SessionTests
{
    private static (AuthService auth, SessionSigningService signing, AppDbContext db, ITokenService tokens) Create()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new AppDbContext(options);
        var opt = new AuthOptions
        {
            JwtSigningKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()),
            MasterKey = Convert.ToBase64String(Enumerable.Range(33, 32).Select(i => (byte)i).ToArray())
        };
        var authOptions = Options.Create(opt);
        ITokenService tokens = new JwtTokenService(authOptions);
        return (new AuthService(db, tokens, authOptions), new SessionSigningService(db, authOptions), db, tokens);
    }

    private const string Strong = "Str0ng!Passw0rd#2026";

    private static async Task<TokenPair> RegisterLoginVerifyAsync(AuthService auth)
    {
        var enroll = await auth.RegisterAsync(new RegisterRequest("parent@example.com", Strong));
        var code = Totp.GenerateCode(Totp.FromBase32(enroll.Secret), DateTimeOffset.UtcNow);
        return await auth.ConfirmTotpBindAsync(new TotpBindConfirmRequest(enroll.ChallengeId!, code));
    }

    [Fact]
    public async Task Login_Twice_CreatesDistinctSessions()
    {
        var (auth, _, db, _) = Create();
        await auth.RegisterAsync(new RegisterRequest("parent@example.com", Strong));

        var first = await auth.LoginAsync(new LoginRequest("parent@example.com", Strong));
        var second = await auth.LoginAsync(new LoginRequest("parent@example.com", Strong));

        Assert.NotNull(first.Tokens);
        Assert.NotNull(second.Tokens);
        Assert.NotEqual(first.Tokens.RefreshToken, second.Tokens.RefreshToken);
        var sessions = await db.Sessions.ToListAsync();
        Assert.Equal(3, sessions.Count); // 1 个注册绑定挑战 + 2 个登录会话
        Assert.Equal(2, sessions.Count(s => s.TotpPending == false));
    }

    [Fact]
    public async Task Refresh_WithValidToken_ReturnsNewPairAndRotates()
    {
        var (auth, _, db, tokens) = Create();
        var pair = await RegisterLoginVerifyAsync(auth);
        var refreshed = await auth.RefreshAsync(new RefreshRequest(pair.RefreshToken));

        Assert.NotEmpty(refreshed.AccessToken);
        Assert.NotEqual(pair.RefreshToken, refreshed.RefreshToken);
        var session = await db.Sessions.FirstAsync();
        Assert.Equal(tokens.HashRefreshToken(refreshed.RefreshToken), session.RefreshTokenHash);
    }

    [Fact]
    public async Task Refresh_OldTokenAfterRotation_Throws()
    {
        var (auth, _, _, _) = Create();
        var pair = await RegisterLoginVerifyAsync(auth);
        await auth.RefreshAsync(new RefreshRequest(pair.RefreshToken));
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            auth.RefreshAsync(new RefreshRequest(pair.RefreshToken)));
    }

    [Fact]
    public async Task Revoke_ThenRefresh_Throws()
    {
        var (auth, _, db, _) = Create();
        var pair = await RegisterLoginVerifyAsync(auth);
        var session = await db.Sessions.FirstAsync();
        await auth.RevokeAsync(session.Id);
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            auth.RefreshAsync(new RefreshRequest(pair.RefreshToken)));
    }

    [Fact]
    public async Task SessionSigning_SignAndVerifyRoundTrip()
    {
        var (auth, signing, db, _) = Create();
        await RegisterLoginVerifyAsync(auth);
        var session = await db.Sessions.FirstAsync();

        var publicKey = await signing.GetPublicKeyAsync(session.Id);
        var canonical = Signing.CanonicalJson(new { deviceId = Guid.NewGuid().ToString(), reason = "parent_remote" });
        var signature = await signing.SignAsync(session.Id, canonical);

        using var pub = Signing.LoadPublicKey(publicKey);
        Assert.True(Signing.Verify(pub, canonical, signature));
        Assert.False(Signing.Verify(pub, canonical + "x", signature));
    }

    [Fact]
    public async Task SessionSigning_RevokedSession_Throws()
    {
        var (auth, signing, db, _) = Create();
        await RegisterLoginVerifyAsync(auth);
        var session = await db.Sessions.FirstAsync();
        await auth.RevokeAsync(session.Id);
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            signing.SignAsync(session.Id, "{}"));
    }
}
