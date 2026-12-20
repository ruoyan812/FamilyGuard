using System.Security.Cryptography;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Application.Options;
using FamilyGuard.Domain.Entities;
using FamilyGuard.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FamilyGuard.Application.Services;

public sealed class DeviceService(
    IAppDbContext db,
    IDeviceCertificateService certificates,
    IOptions<DeviceOptions> options) : IDeviceService
{
    private readonly DeviceOptions _opt = options.Value;

    public async Task<BindingCodeDto> CreateBindingCodeAsync(Guid ownerId, CreateBindingRequest request, CancellationToken ct = default)
    {
        if (!Platforms.IsValid(request.Platform))
            throw new ValidationException("平台仅支持 windows 或 linux。");
        if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Length > 64)
            throw new ValidationException("设备名称长度须在 1-64 之间。");

        var code = Base64Url(RandomNumberGenerator.GetBytes(24));
        var now = DateTimeOffset.UtcNow;
        var binding = new BindingCode
        {
            OwnerId = ownerId,
            CodeHash = Hash(code),
            DisplayName = request.DisplayName.Trim(),
            Platform = request.Platform,
            ExpiresAt = now.AddMinutes(_opt.BindingCodeMinutes),
            CreatedAt = now
        };
        db.BindingCodes.Add(binding);
        await db.SaveChangesAsync(ct);

        return new BindingCodeDto(code, $"familyguard://bind?code={code}", binding.ExpiresAt);
    }

    public async Task<BindResultDto> BindAsync(BindRequest request, CancellationToken ct = default)
    {
        var binding = await db.BindingCodes.FirstOrDefaultAsync(b => b.CodeHash == Hash(request.Code), ct)
            ?? throw new UnauthorizedException("绑定码无效。");
        var now = DateTimeOffset.UtcNow;
        if (binding.UsedAt.HasValue || binding.ExpiresAt < now)
            throw new ConflictException("绑定码已使用或已过期。");
        if (!Platforms.IsValid(binding.Platform))
            throw new ValidationException("设备平台无效。");

        DateTimeOffset expires = now.AddDays(_opt.CertificateDays);
        IssuedCertificate cert;
        try
        {
            cert = certificates.Issue(Guid.NewGuid().ToString(), request.CertificateCsr, expires);
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            throw new ValidationException($"CSR 格式无效: {ex.Message}");
        }

        var device = new Device
        {
            OwnerId = binding.OwnerId,
            DisplayName = binding.DisplayName,
            Platform = binding.Platform,
            Status = DeviceStatus.Active,
            AgentVersion = request.AgentVersion,
            LastSeenAt = now,
            CreatedAt = now
        };
        db.Devices.Add(device);
        db.DeviceSecrets.Add(new DeviceSecret
        {
            DeviceId = device.Id,
            CertFingerprint = cert.Sha256Fingerprint,
            CertSerial = cert.Serial,
            CertExpiresAt = cert.ExpiresAt
        });
        binding.UsedAt = now;
        binding.DeviceId = device.Id;
        await db.SaveChangesAsync(ct);

        return new BindResultDto(device.Id, cert.CertificatePem, cert.CaCertificatePem, "wss://api.familyguard.example.com/v1/ws");
    }

    public async Task SetPasswordAsync(Guid ownerId, Guid deviceId, SetDevicePasswordRequest request, CancellationToken ct = default)
    {
        var device = await FindOwnedAsync(ownerId, deviceId, ct);
        PasswordPolicy.Validate(request.Password);
        var secret = await db.DeviceSecrets.FindAsync([deviceId], ct)
            ?? throw new NotFoundException("设备密钥不存在。");
        secret.PasswordHash = PasswordHasher.Hash(request.Password);
        secret.PasswordUpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<DeviceDto>> ListAsync(Guid ownerId, CancellationToken ct = default)
    {
        var devices = await db.Devices.Where(d => d.OwnerId == ownerId).OrderBy(d => d.CreatedAt).ToListAsync(ct);
        var result = new List<DeviceDto>();
        foreach (var d in devices)
        {
            var secret = await db.DeviceSecrets.FindAsync([d.Id], ct);
            result.Add(ToDto(d, secret));
        }
        return result;
    }

    public async Task<DeviceDto> GetAsync(Guid ownerId, Guid deviceId, CancellationToken ct = default)
    {
        var device = await FindOwnedAsync(ownerId, deviceId, ct);
        var secret = await db.DeviceSecrets.FindAsync([deviceId], ct);
        return ToDto(device, secret);
    }

    public async Task RevokeAsync(Guid ownerId, Guid deviceId, CancellationToken ct = default)
    {
        var device = await FindOwnedAsync(ownerId, deviceId, ct);
        device.Status = DeviceStatus.Revoked;
        await db.SaveChangesAsync(ct);
    }

    private async Task<Device> FindOwnedAsync(Guid ownerId, Guid deviceId, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.OwnerId == ownerId, ct)
            ?? throw new NotFoundException("设备不存在。");
        return device;
    }

    private static DeviceDto ToDto(Device d, DeviceSecret? s) => new(
        d.Id, d.DisplayName, d.Platform, d.Status,
        d.LastSeenAt.HasValue && d.LastSeenAt > DateTimeOffset.UtcNow.AddMinutes(-5),
        d.LastSeenAt, s?.PasswordHash is not null, d.CreatedAt);

    private static string Hash(string code) => Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code)));

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
