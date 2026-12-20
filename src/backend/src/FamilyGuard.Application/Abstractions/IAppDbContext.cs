using FamilyGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyGuard.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Account> Accounts { get; }
    DbSet<Session> Sessions { get; }
    DbSet<Device> Devices { get; }
    DbSet<DeviceSecret> DeviceSecrets { get; }
    DbSet<BindingCode> BindingCodes { get; }
    DbSet<Policy> Policies { get; }
    DbSet<LimitMode> LimitModes { get; }
    DbSet<AuditEvent> AuditEvents { get; }
    DbSet<UsageDaily> UsageDaily { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
