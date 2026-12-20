using System.Text.Json;
using FamilyGuard.Application.Abstractions;
using FamilyGuard.Application.DTOs;
using FamilyGuard.Application.Exceptions;
using FamilyGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyGuard.Application.Services;

public sealed class PolicyService(IAppDbContext db) : IPolicyService
{
    public async Task<string> GetModeAsync(Guid ownerId, CancellationToken ct = default)
    {
        var mode = await db.LimitModes.FindAsync([ownerId], ct);
        return mode?.Mode ?? LimitModes.PerDevice;
    }

    public async Task<string> SetModeAsync(Guid ownerId, string mode, CancellationToken ct = default)
    {
        if (mode is not (LimitModes.PerDevice or LimitModes.Global))
            throw new ValidationException("模式仅支持 per_device 或 global。");
        var entity = await db.LimitModes.FindAsync([ownerId], ct);
        if (entity is null)
        {
            entity = new LimitMode { OwnerId = ownerId, Mode = mode, UpdatedAt = DateTimeOffset.UtcNow };
            db.LimitModes.Add(entity);
        }
        else
        {
            entity.Mode = mode;
            entity.UpdatedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(ct);
        return mode;
    }

    public async Task<PolicyDto?> GetPolicyAsync(Guid ownerId, string scope, Guid? deviceId, CancellationToken ct = default)
    {
        ValidateScope(scope, deviceId);
        var policy = await QueryLatest(ownerId, scope, deviceId).FirstOrDefaultAsync(ct);
        return policy is null ? null : ToDto(policy);
    }

    public async Task<PolicyDto> SetPolicyAsync(Guid ownerId, SetPolicyRequest request, CancellationToken ct = default)
    {
        ValidateScope(request.Scope, request.DeviceId);
        ValidatePayload(request.Payload);
        if (string.IsNullOrWhiteSpace(request.Signature))
            throw new ValidationException("策略签名不能为空。");

        var latest = await QueryLatest(ownerId, request.Scope, request.DeviceId).FirstOrDefaultAsync(ct);
        var version = (latest?.Version ?? 0) + 1;

        var payload = new PolicyPayload
        {
            Windows = request.Payload.Windows.Select(w => new TimeWindow { Start = w.Start, End = w.End, Days = w.Days }).ToList(),
            DailyQuotaMinutes = request.Payload.DailyQuotaMinutes,
            Exemptions = request.Payload.Exemptions.ToList(),
            Version = version
        };
        var now = DateTimeOffset.UtcNow;
        var policy = new Policy
        {
            OwnerId = ownerId,
            Scope = request.Scope,
            DeviceId = request.DeviceId,
            Version = version,
            PayloadJson = JsonSerializer.Serialize(payload),
            Signature = request.Signature,
            SignedAt = now,
            CreatedAt = now
        };
        db.Policies.Add(policy);
        await db.SaveChangesAsync(ct);
        return ToDto(policy);
    }

    public async Task<PolicyDto?> GetEffectivePolicyAsync(Guid ownerId, Guid deviceId, CancellationToken ct = default)
    {
        var mode = await GetModeAsync(ownerId, ct);
        if (mode == LimitModes.Global)
        {
            var global = await QueryLatest(ownerId, PolicyScope.Global, null).FirstOrDefaultAsync(ct);
            if (global is not null) return ToDto(global);
        }
        var device = await QueryLatest(ownerId, PolicyScope.Device, deviceId).FirstOrDefaultAsync(ct);
        return device is null ? null : ToDto(device);
    }

    private IQueryable<Policy> QueryLatest(Guid ownerId, string scope, Guid? deviceId) =>
        db.Policies.Where(p => p.OwnerId == ownerId && p.Scope == scope && p.DeviceId == deviceId)
                   .OrderByDescending(p => p.Version);

    private static void ValidateScope(string scope, Guid? deviceId)
    {
        if (scope is not (PolicyScope.Global or PolicyScope.Device))
            throw new ValidationException("scope 仅支持 global 或 device。");
        if (scope == PolicyScope.Device && deviceId is null)
            throw new ValidationException("分设备策略须提供 deviceId。");
        if (scope == PolicyScope.Global && deviceId is not null)
            throw new ValidationException("全局策略不应提供 deviceId。");
    }

    private static void ValidatePayload(PolicyPayloadDto p)
    {
        if (p.DailyQuotaMinutes < 0) throw new ValidationException("每日配额不能为负。");
        foreach (var w in p.Windows)
        {
            if (!TimeSpan.TryParse(w.Start, out _) || !TimeSpan.TryParse(w.End, out _))
                throw new ValidationException("时段格式须为 HH:mm。");
            if (w.Days.Any(d => d < 0 || d > 6))
                throw new ValidationException("星期值须在 0-6 之间。");
        }
    }

    private static PolicyDto ToDto(Policy p)
    {
        var payload = p.GetPayload();
        return new PolicyDto(p.Id, p.Scope, p.DeviceId, p.Version, new PolicyPayloadDto(
            payload.Windows.Select(w => new TimeWindowDto(w.Start, w.End, w.Days)).ToList(),
            payload.DailyQuotaMinutes,
            payload.Exemptions.ToList(),
            payload.Version), p.Signature, p.SignedAt);
    }
}
