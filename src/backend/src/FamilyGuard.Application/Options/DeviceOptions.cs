namespace FamilyGuard.Application.Options;

public sealed class DeviceOptions
{
    public const string SectionName = "Device";

    /// <summary>绑定码有效期（分钟）。</summary>
    public int BindingCodeMinutes { get; set; } = 10;

    /// <summary>设备证书有效期（天）。V1 为 1 年。</summary>
    public int CertificateDays { get; set; } = 365;

    /// <summary>设备连接 WebSocket 端点，下发给 Agent。</summary>
    public string WsEndpoint { get; set; } = "wss://api.familyguard.example.com/v1/ws";

    /// <summary>后台私有 CA 证书（PEM，base64）。生产由密钥管理注入。</summary>
    public string CaCertificatePem { get; set; } = string.Empty;

    /// <summary>后台私有 CA 私钥（PKCS8 PEM，base64）。</summary>
    public string CaPrivateKeyPem { get; set; } = string.Empty;
}
