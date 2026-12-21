using System.Text.Json;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyGuard.Application.Services;

public sealed class AuthService(
    IAppDbContext db,
    ITokenService tokens,
    IOptions<AuthOptions> options) : IAuthService
{
    private readonly AuthOptions _opt = options.Value;

    public async Task<TotpEnrollResponse> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (!IsValidEmail(email)) throw new ValidationException("邮箱格式无效。");
        PasswordPolicy.Validate(request.Password);

        if (await db.Accounts.AnyAsync(a => a.Email == email, ct))
            throw new ConflictException("邮箱已注册。");

        var configuredKey = LoadMasterKey();
        var secret = Totp.GenerateSecret();
        var recoveryCodes = Totp.GenerateRecoveryCodes();
        var recoveryHashes = recoveryCodes.Select(c => PasswordHasher.Hash(c)).ToArray();

        var now = DateTimeOffset.UtcNow;
        var account = new Account
        {
            Email = email,
            PasswordHash = PasswordHasher.Hash(request.Password),
            TotpSecret = Convert.FromBase64String(AesGcmCipher.Encrypt(Totp.ToBase32(secret), configuredKey, email)),
            TotpEnabled = false,
            RecoveryCodesJson = JsonSerializer.Serialize(recoveryHashes),
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Accounts.Add(account);
        await db.SaveChangesAsync(ct);

        return new TotpEnrollResponse(
            Totp.ToBase32(secret),
            Totp.BuildUri(email, secret),
            recoveryCodes);
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var account = await db.Accounts.FirstOrDefaultAsync(a => a.Email == email, ct);
        if (account is null)
            throw new UnauthorizedException("邮箱或密码错误。");

        var now = DateTimeOffset.UtcNow;
        if (account.LockedUntil.HasValue && account.LockedUntil > now)
            throw new UnauthorizedException("账号已锁定，请稍后重试。");

        if (!PasswordHasher.Verify(request.Password, account.PasswordHash))
        {
            account.FailedLoginCount++;
            if (account.FailedLoginCount >= _opt.MaxFailedLogins)
            {
                account.LockedUntil = now.AddMinutes(_opt.LockoutMinutes);
                account.FailedLoginCount = 0;
            }
            account.UpdatedAt = now;
            await db.SaveChangesAsync(ct);
            throw new UnauthorizedException("邮箱或密码错误。");
        }

        account.FailedLoginCount = 0;
        account.LockedUntil = null;
        account.UpdatedAt = now;

        var challengeId = Guid.NewGuid().ToString("N");
        var session = new Session
        {
            AccountId = account.Id,
            // challenge 阶段尚无 refresh token，留 null；唯一索引允许多个 null
            TotpPending = true,
            ChallengeId = challengeId,
            ChallengeExpiresAt = now.AddMinutes(_opt.ChallengeMinutes),
            ExpiresAt = now.AddDays(_opt.RefreshTokenDays),
            CreatedAt = now
        };
        db.Sessions.Add(session);
        await db.SaveChangesAsync(ct);

        TotpEnrollResponse? enroll = null;
        if (!account.TotpEnabled)
        {
            var secretBase32 = AesGcmCipher.Decrypt(Convert.ToBase64String(account.TotpSecret!), LoadMasterKey(), account.Email);
            enroll = new TotpEnrollResponse(
                secretBase32,
                Totp.BuildUri(account.Email, Totp.FromBase32(secretBase32)),
                []);
        }

        return new LoginResult("totp_required", null, enroll, challengeId);
    }

    public async Task<TokenPair> VerifyTotpAsync(TotpVerifyRequest request, CancellationToken ct = default)
    {
        var session = await db.Sessions.FirstOrDefaultAsync(
            s => s.ChallengeId == request.ChallengeId && s.TotpPending, ct)
            ?? throw new UnauthorizedException("挑战不存在或已使用。");

        var now = DateTimeOffset.UtcNow;
        if (session.ChallengeExpiresAt is null || session.ChallengeExpiresAt < now)
            throw new UnauthorizedException("挑战已过期，请重新登录。");
        if (session.RevokedAt.HasValue)
            throw new UnauthorizedException("会话已吊销。");

        var account = await db.Accounts.FindAsync([session.AccountId], ct)
            ?? throw new UnauthorizedException("账号不存在。");
        var masterKey = LoadMasterKey();
        var secretBase32 = AesGcmCipher.Decrypt(Convert.ToBase64String(account.TotpSecret!), masterKey, account.Email);
        var secret = Totp.FromBase32(secretBase32);

        var verified = Totp.Verify(secret, request.Code, now);
        if (!verified)
        {
            verified = await TryConsumeRecoveryCodeAsync(account, request.Code);
        }
        if (!verified)
            throw new UnauthorizedException("验证码无效。");

        account.TotpEnabled = true;
        account.UpdatedAt = now;
        session.TotpPending = false;
        session.ChallengeId = null;
        session.ChallengeExpiresAt = null;

        // 会话签名密钥（ECDSA P-256），私钥加密存储，用于家长远程解锁指令签名。
        var (privateKeyPkcs8, _) = Signing.GenerateKeyPair();
        session.SigningKey = Convert.FromBase64String(
            AesGcmCipher.Encrypt(privateKeyPkcs8, masterKey, session.Id.ToString()));

        var pair = tokens.IssueTokens(account, session);
        session.RefreshTokenHash = tokens.HashRefreshToken(pair.RefreshToken);
        await db.SaveChangesAsync(ct);

        return pair;
    }

    public async Task<TotpEnrollResponse> RecoverPasswordAsync(PasswordRecoverRequest request, CancellationToken ct = default)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var account = await db.Accounts.FirstOrDefaultAsync(a => a.Email == email, ct)
            ?? throw new UnauthorizedException("邮箱或验证码错误。");

        // 只有已绑定 TOTP 的账号才能用 TOTP 找回
        if (!account.TotpEnabled || account.TotpSecret is null)
            throw new UnauthorizedException("该账号未绑定 TOTP，无法通过 TOTP 找回密码。");

        // 用当前 TOTP 密钥校验用户输入的验证码
        var masterKey = LoadMasterKey();
        var oldSecretBase32 = AesGcmCipher.Decrypt(Convert.ToBase64String(account.TotpSecret), masterKey, account.Email);
        var oldSecret = Totp.FromBase32(oldSecretBase32);
        if (!Totp.Verify(oldSecret, request.TotpCode, DateTimeOffset.UtcNow))
            throw new UnauthorizedException("邮箱或验证码错误。");

        PasswordPolicy.Validate(request.NewPassword);

        // 重置密码
        account.PasswordHash = PasswordHasher.Hash(request.NewPassword);
        account.FailedLoginCount = 0;
        account.LockedUntil = null;

        // 轮换 TOTP：新密钥入库、重新生成恢复码，并要求用户重新绑定
        var newSecret = Totp.GenerateSecret();
        var recoveryCodes = Totp.GenerateRecoveryCodes();
        var recoveryHashes = recoveryCodes.Select(c => PasswordHasher.Hash(c)).ToArray();
        account.TotpSecret = Convert.FromBase64String(
            AesGcmCipher.Encrypt(Totp.ToBase32(newSecret), masterKey, account.Email));
        account.TotpEnabled = false;
        account.RecoveryCodesJson = JsonSerializer.Serialize(recoveryHashes);
        account.UpdatedAt = DateTimeOffset.UtcNow;

        // 吊销该账号所有现有会话，旧 token 立即失效
        var sessions = await db.Sessions
            .Where(s => s.AccountId == account.Id && s.RevokedAt == null)
            .ToListAsync(ct);
        foreach (var session in sessions) session.RevokedAt = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(ct);

        return new TotpEnrollResponse(Totp.ToBase32(newSecret), Totp.BuildUri(account.Email, newSecret), recoveryCodes);
    }

    private async Task<bool> TryConsumeRecoveryCodeAsync(Account account, string code)
    {
        var hashes = JsonSerializer.Deserialize<string[]>(account.RecoveryCodesJson) ?? [];
        var match = hashes.FirstOrDefault(h => PasswordHasher.Verify(code, h));
        if (match is null) return false;
        account.RecoveryCodesJson = JsonSerializer.Serialize(hashes.Where(h => h != match).ToArray());
        await db.SaveChangesAsync();
        return true;
    }

    public async Task<TokenPair> RefreshAsync(RefreshRequest request, CancellationToken ct = default)
    {
        var hash = tokens.HashRefreshToken(request.RefreshToken);
        var session = await db.Sessions.FirstOrDefaultAsync(s => s.RefreshTokenHash == hash, ct)
            ?? throw new UnauthorizedException("刷新令牌无效。");
        var now = DateTimeOffset.UtcNow;
        if (session.RevokedAt.HasValue || session.ExpiresAt < now)
            throw new UnauthorizedException("会话已失效，请重新登录。");

        var account = await db.Accounts.FindAsync([session.AccountId], ct)
            ?? throw new UnauthorizedException("账号不存在。");

        // 轮换 refresh token
        var pair = tokens.IssueTokens(account, session);
        session.RefreshTokenHash = tokens.HashRefreshToken(pair.RefreshToken);
        await db.SaveChangesAsync(ct);
        return pair;
    }

    public async Task RevokeAsync(Guid sessionId, CancellationToken ct = default)
    {
        var session = await db.Sessions.FindAsync([sessionId], ct)
            ?? throw new NotFoundException("会话不存在。");
        session.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<AccountDto> GetMeAsync(Guid accountId, CancellationToken ct = default)
    {
        var account = await db.Accounts.FindAsync([accountId], ct)
            ?? throw new NotFoundException("账号不存在。");
        return new AccountDto(account.Id, account.Email, account.TotpEnabled, account.Role, account.CreatedAt);
    }

    private byte[] LoadMasterKey()
    {
        var key = Convert.FromBase64String(_opt.MasterKey);
        if (key.Length != 32) throw new InvalidOperationException("MasterKey must be 32 bytes.");
        return key;
    }

    private static bool IsValidEmail(string email)
    {
        try
        {
            var addr = new System.Net.Mail.MailAddress(email);
            return addr.Address == email && email.Contains('@');
        }
        catch
        {
            return false;
        }
    }
}
