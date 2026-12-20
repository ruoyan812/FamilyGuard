namespace FamilyGuard.Agent.Core.Abstractions;

/// <summary>平台相关能力抽象：由 Windows/Linux Agent 各自实现。</summary>
public interface IAgentPlatform
{
    string Platform { get; }
    Task<IntPtr> ShowBlockingOverlayAsync(string message);
    Task CloseOverlayAsync(IntPtr handle);
    Task StartServiceAsync();
    Task<IReadOnlyList<AppProcess>> GetRunningAppsAsync();
    Task<string> LoadLocalKeyAsync();
    Task StoreLocalKeyAsync(string encryptedKey);
}

public sealed record AppProcess(string Id, string Name, string Path);

/// <summary>本地密钥存储（DPAPI / libsecret）。</summary>
public interface ILocalKeyStore
{
    Task<byte[]> UnprotectAsync(byte[] data);
    Task<byte[]> ProtectAsync(byte[] data);
}
