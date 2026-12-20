using FamilyGuard.Application.DTOs;

namespace FamilyGuard.Application.Abstractions;

public interface IPolicyService
{
    Task<string> GetModeAsync(Guid ownerId, CancellationToken ct = default);
    Task<string> SetModeAsync(Guid ownerId, string mode, CancellationToken ct = default);
    Task<PolicyDto?> GetPolicyAsync(Guid ownerId, string scope, Guid? deviceId, CancellationToken ct = default);
    Task<PolicyDto> SetPolicyAsync(Guid ownerId, SetPolicyRequest request, CancellationToken ct = default);
    Task<PolicyDto?> GetEffectivePolicyAsync(Guid ownerId, Guid deviceId, CancellationToken ct = default);
}
