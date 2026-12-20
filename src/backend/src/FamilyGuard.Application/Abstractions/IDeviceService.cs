using FamilyGuard.Application.DTOs;

namespace FamilyGuard.Application.Abstractions;

public interface IDeviceService
{
    Task<BindingCodeDto> CreateBindingCodeAsync(Guid ownerId, CreateBindingRequest request, CancellationToken ct = default);
    Task<BindResultDto> BindAsync(BindRequest request, CancellationToken ct = default);
    Task SetPasswordAsync(Guid ownerId, Guid deviceId, SetDevicePasswordRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<DeviceDto>> ListAsync(Guid ownerId, CancellationToken ct = default);
    Task<DeviceDto> GetAsync(Guid ownerId, Guid deviceId, CancellationToken ct = default);
    Task RevokeAsync(Guid ownerId, Guid deviceId, CancellationToken ct = default);
}
