using FamilyGuard.Agent.Core.Abstractions;
using FamilyGuard.Agent.Core.Services;
using FamilyGuard.Security;
using Xunit;

namespace FamilyGuard.Tests;

public sealed class AgentCoreTests
{
    [Fact]
    public void LocalUnlock_CorrectPassword_Succeeds()
    {
        var svc = new LocalUnlockService();
        svc.SetPasswordHash(PasswordHasher.Hash("Device!Pass2026#"));
        var result = svc.Verify("Device!Pass2026#");
        Assert.True(result.Success);
    }

    [Fact]
    public void LocalUnlock_WrongPassword_ReportsRemaining()
    {
        var svc = new LocalUnlockService(maxAttempts: 3);
        svc.SetPasswordHash(PasswordHasher.Hash("Device!Pass2026#"));
        var result = svc.Verify("wrong");
        Assert.False(result.Success);
        Assert.Equal(2, result.RemainingAttempts);
    }

    [Fact]
    public void LocalUnlock_LocksAfterMaxAttempts()
    {
        var svc = new LocalUnlockService(maxAttempts: 3, TimeSpan.FromMinutes(5));
        svc.SetPasswordHash(PasswordHasher.Hash("Device!Pass2026#"));
        svc.Verify("wrong"); svc.Verify("wrong");
        var third = svc.Verify("wrong");
        Assert.True(third.Locked);
        Assert.NotNull(third.LockedUntil);
    }

    [Fact]
    public void LocalUnlock_WorksOffline_NoBackendNeeded()
    {
        // 纯本地校验，无网络依赖：正确性由无 IO 的 Verify 保证
        var svc = new LocalUnlockService();
        svc.SetPasswordHash(PasswordHasher.Hash("Offline!Pass2026#"));
        Assert.True(svc.Verify("Offline!Pass2026#").Success);
    }

    [Fact]
    public void Exemption_SystemAndTerminalAppsExempt()
    {
        var rules = new ExemptionRules();
        Assert.True(rules.IsExempt(new AppProcess("s", "SystemSettings", "C:\\Windows\\System32\\SystemSettings.exe")));
        Assert.True(rules.IsExempt(new AppProcess("t", "terminal", "/usr/bin/gnome-terminal")));
        Assert.False(rules.IsExempt(new AppProcess("g", "Game", "C:\\Games\\game.exe")));
    }

    [Fact]
    public void Exemption_CustomAppExempt()
    {
        var rules = new ExemptionRules();
        rules.SetCustomExemptions(["game.exe"]);
        Assert.True(rules.IsExempt(new AppProcess("g", "game.exe", "C:\\Games\\game.exe")));
    }

    [Fact]
    public void PolicyEnforcer_LocksOutsideWindow()
    {
        var rules = new PolicyEnforcer.Rules(
            [new PolicyEnforcer.Window("18:00", "21:00", [1, 2, 3, 4, 5])], 0, 0);
        var enforcer = new PolicyEnforcer();
        // 2026-12-21 是周一，14:00 不在窗口内
        Assert.True(enforcer.ShouldLock(rules, new DateTimeOffset(2026, 12, 21, 14, 0, 0, TimeSpan.Zero)));
        Assert.False(enforcer.ShouldLock(rules, new DateTimeOffset(2026, 12, 21, 19, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void PolicyEnforcer_LocksWhenQuotaExceeded()
    {
        var rules = new PolicyEnforcer.Rules([], 120, 120);
        Assert.True(new PolicyEnforcer().ShouldLock(rules, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void CommandVerifier_ValidSignatureAccepted_ReplayRejected()
    {
        var (priv, pub) = Signing.GenerateKeyPair();
        using var privateKey = Signing.LoadPrivateKey(priv);
        var device = Guid.NewGuid();
        var ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var nonce = Guid.NewGuid().ToString("N");
        var input = Signing.CommandSigningInput(device, "remote_unlock", ts, nonce);
        var sig = Signing.Sign(privateKey, input);

        var verifier = new CommandVerifier(pub);
        Assert.True(verifier.Verify(device, "remote_unlock", ts, nonce, sig));
        Assert.False(verifier.Verify(device, "remote_unlock", ts, nonce, sig)); // 重放
    }

    [Fact]
    public void CommandVerifier_StaleTimestampRejected()
    {
        var (priv, pub) = Signing.GenerateKeyPair();
        using var privateKey = Signing.LoadPrivateKey(priv);
        var device = Guid.NewGuid();
        var ts = DateTimeOffset.UtcNow.AddHours(-1).ToUnixTimeMilliseconds();
        var nonce = Guid.NewGuid().ToString("N");
        var sig = Signing.Sign(privateKey, Signing.CommandSigningInput(device, "remote_unlock", ts, nonce));
        Assert.False(new CommandVerifier(pub).Verify(device, "remote_unlock", ts, nonce, sig));
    }
}
