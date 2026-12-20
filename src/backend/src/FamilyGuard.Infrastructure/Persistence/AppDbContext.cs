using FamilyGuard.Application.Abstractions;
using FamilyGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyGuard.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Session> Sessions => Set<Session>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Account>(e =>
        {
            e.ToTable("accounts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Email).HasColumnName("email").IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PasswordHash).HasColumnName("password_hash");
            e.Property(x => x.TotpSecret).HasColumnName("totp_secret");
            e.Property(x => x.TotpEnabled).HasColumnName("totp_enabled");
            e.Property(x => x.RecoveryCodesJson).HasColumnName("recovery_codes").HasColumnType("jsonb");
            e.Property(x => x.FailedLoginCount).HasColumnName("failed_login_count");
            e.Property(x => x.LockedUntil).HasColumnName("locked_until");
            e.Property(x => x.Role).HasColumnName("role");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
        });

        b.Entity<Session>(e =>
        {
            e.ToTable("sessions");
            e.HasKey(x => x.Id);
            e.Property(x => x.AccountId).HasColumnName("account_id");
            e.Property(x => x.RefreshTokenHash).HasColumnName("refresh_token_hash");
            e.HasIndex(x => x.RefreshTokenHash).IsUnique();
            e.Property(x => x.TotpPending).HasColumnName("totp_pending");
            e.Property(x => x.ChallengeId).HasColumnName("challenge_id");
            e.Property(x => x.ChallengeExpiresAt).HasColumnName("challenge_expires_at");
            e.Property(x => x.SigningKey).HasColumnName("signing_key");
            e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            e.Property(x => x.RevokedAt).HasColumnName("revoked_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
