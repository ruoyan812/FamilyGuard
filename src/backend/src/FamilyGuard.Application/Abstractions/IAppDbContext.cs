using FamilyGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyGuard.Application.Abstractions;

public interface IAppDbContext
{
    DbSet<Account> Accounts { get; }
    DbSet<Session> Sessions { get; }
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
