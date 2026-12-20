namespace FamilyGuard.Application.DTOs;

public sealed record SetPolicyRequest(string Scope, Guid? DeviceId, PolicyPayloadDto Payload, string Signature);
public sealed record PolicyPayloadDto(
    List<TimeWindowDto> Windows,
    int DailyQuotaMinutes,
    List<string> Exemptions,
    int Version);
public sealed record TimeWindowDto(string Start, string End, List<int> Days);
public sealed record PolicyDto(Guid Id, string Scope, Guid? DeviceId, int Version, PolicyPayloadDto Payload, string Signature, DateTimeOffset SignedAt);
public sealed record ModeDto(string Mode);
