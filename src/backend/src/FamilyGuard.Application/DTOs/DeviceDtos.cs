namespace FamilyGuard.Application.DTOs;

public sealed record CreateBindingRequest(string DisplayName, string Platform);
public sealed record BindingCodeDto(string Code, string QrPayload, DateTimeOffset ExpiresAt);
public sealed record BindRequest(string Code, string CertificateCsr, string AgentVersion);
public sealed record BindResultDto(Guid DeviceId, string Certificate, string CaCertificate, string WsEndpoint);
public sealed record SetDevicePasswordRequest(string Password);
public sealed record CommandAckDto(Guid CommandId, string Status, DateTimeOffset AcceptedAt);
public sealed record DeviceDto(
    Guid Id,
    string DisplayName,
    string Platform,
    string Status,
    bool Online,
    DateTimeOffset? LastSeenAt,
    bool PasswordConfigured,
    DateTimeOffset CreatedAt);
