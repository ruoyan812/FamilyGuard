using FamilyGuard.Security;

namespace FamilyGuard.Agent.Core.Services;

/// <summary>
/// 断网可用的本地密码校验（Argon2id），校验的是家长下发的密码哈希。
/// </summary>
public sealed class LocalUnlockService
{
    private string? _passwordHash;
    private int _failedAttempts;
    private DateTimeOffset? _lockedUntil;
    private readonly int _maxAttempts;
    private readonly TimeSpan _lockDuration;

    public LocalUnlockService(int maxAttempts = 5, TimeSpan? lockDuration = null)
    {
        _maxAttempts = maxAttempts;
        _lockDuration = lockDuration ?? TimeSpan.FromMinutes(5);
    }

    public void SetPasswordHash(string? hash) => _passwordHash = hash;

    public bool HasPassword => _passwordHash is not null;

    public UnlockResult Verify(string password)
    {
        var now = DateTimeOffset.UtcNow;
        if (_lockedUntil.HasValue && _lockedUntil > now)
            return UnlockResult.IsLocked(_lockedUntil.Value);

        if (_passwordHash is null || !PasswordHasher.Verify(password, _passwordHash))
        {
            _failedAttempts++;
            if (_failedAttempts >= _maxAttempts)
            {
                _lockedUntil = now.Add(_lockDuration);
                _failedAttempts = 0;
                return UnlockResult.IsLocked(_lockedUntil.Value);
            }
            return UnlockResult.Failed(_maxAttempts - _failedAttempts);
        }

        Reset();
        return UnlockResult.Ok();
    }

    public void Reset()
    {
        _failedAttempts = 0;
        _lockedUntil = null;
    }
}

public sealed record UnlockResult(bool Success, bool Locked, int RemainingAttempts, DateTimeOffset? LockedUntil)
{
    public static UnlockResult Ok() => new(true, false, 0, null);
    public static UnlockResult Failed(int remaining) => new(false, false, remaining, null);
    public static UnlockResult IsLocked(DateTimeOffset until) => new(false, true, 0, until);
}
