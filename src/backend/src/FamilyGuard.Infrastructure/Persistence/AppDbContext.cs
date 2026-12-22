using FamilyGuard.Application.Abstractions;
using FamilyGuard.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FamilyGuard.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Session> Sessions => Set<Session>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<DeviceSecret> DeviceSecrets => Set<DeviceSecret>();
    public DbSet<BindingCode> BindingCodes => Set<BindingCode>();
    public DbSet<Policy> Policies => Set<Policy>();
    public DbSet<LimitMode> LimitModes => Set<LimitMode>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<UsageDaily> UsageDaily => Set<UsageDaily>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Account>(e =>
        {
            e.ToTable("accounts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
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
            e.Property(x => x.Id).HasColumnName("id");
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

        b.Entity<Device>(e =>
        {
            e.ToTable("devices");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OwnerId).HasColumnName("owner_id");
            e.Property(x => x.DisplayName).HasColumnName("display_name");
            e.Property(x => x.Platform).HasColumnName("platform");
            e.Property(x => x.Status).HasColumnName("status");
            e.Property(x => x.LastSeenAt).HasColumnName("last_seen_at");
            e.Property(x => x.AgentVersion).HasColumnName("agent_version");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => x.OwnerId);
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<DeviceSecret>(e =>
        {
            e.ToTable("device_secrets");
            e.HasKey(x => x.DeviceId);
            e.Property(x => x.DeviceId).HasColumnName("device_id");
            e.Property(x => x.PasswordHash).HasColumnName("password_hash");
            e.Property(x => x.PasswordUpdatedAt).HasColumnName("password_updated_at");
            e.Property(x => x.CertFingerprint).HasColumnName("cert_fingerprint");
            e.Property(x => x.CertSerial).HasColumnName("cert_serial");
            e.Property(x => x.CertExpiresAt).HasColumnName("cert_expires_at");
            e.Property(x => x.HelloPublicKey).HasColumnName("hello_public_key");
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BindingCode>(e =>
        {
            e.ToTable("binding_codes");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OwnerId).HasColumnName("owner_id");
            e.Property(x => x.CodeHash).HasColumnName("code_hash");
            e.HasIndex(x => x.CodeHash).IsUnique();
            e.Property(x => x.DisplayName).HasColumnName("display_name");
            e.Property(x => x.Platform).HasColumnName("platform");
            e.Property(x => x.ExpiresAt).HasColumnName("expires_at");
            e.Property(x => x.UsedAt).HasColumnName("used_at");
            e.Property(x => x.DeviceId).HasColumnName("device_id");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
            // 必须显式声明 Device 外键：EF 依赖关系图排序命令，
            // 缺少该关系时 UPDATE binding_codes 会排在 INSERT devices 之前 → 外键约束失败。
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Policy>(e =>
        {
            e.ToTable("policies");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OwnerId).HasColumnName("owner_id");
            e.Property(x => x.Scope).HasColumnName("scope");
            e.Property(x => x.DeviceId).HasColumnName("device_id");
            e.Property(x => x.Version).HasColumnName("version");
            e.Property(x => x.PayloadJson).HasColumnName("payload").HasColumnType("jsonb");
            e.Property(x => x.Signature).HasColumnName("signature");
            e.Property(x => x.SignedAt).HasColumnName("signed_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => new { x.OwnerId, x.Scope, x.DeviceId, x.Version });
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LimitMode>(e =>
        {
            e.ToTable("limit_modes");
            e.HasKey(x => x.OwnerId);
            e.Property(x => x.OwnerId).HasColumnName("owner_id");
            e.Property(x => x.Mode).HasColumnName("mode");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AuditEvent>(e =>
        {
            e.ToTable("audit_events");
            e.HasKey(x => new { x.Id, x.OccurredAt });
            e.Property(x => x.Id).HasColumnName("id");
            e.Property(x => x.OwnerId).HasColumnName("owner_id");
            e.Property(x => x.DeviceId).HasColumnName("device_id");
            e.Property(x => x.EventType).HasColumnName("event_type");
            e.Property(x => x.Actor).HasColumnName("actor");
            e.Property(x => x.DetailJson).HasColumnName("detail").HasColumnType("jsonb");
            e.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            e.Property(x => x.CreatedAt).HasColumnName("created_at");
            e.HasIndex(x => new { x.OwnerId, x.OccurredAt });
            e.HasOne<Account>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<UsageDaily>(e =>
        {
            e.ToTable("usage_daily");
            e.HasKey(x => new { x.DeviceId, x.Date });
            e.Property(x => x.DeviceId).HasColumnName("device_id");
            e.Property(x => x.Date).HasColumnName("date");
            e.Property(x => x.LockedMinutes).HasColumnName("locked_minutes");
            e.Property(x => x.UnlockedMinutes).HasColumnName("unlocked_minutes");
            e.Property(x => x.QuotaMinutes).HasColumnName("quota_minutes");
            e.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            e.HasOne<Device>().WithMany().HasForeignKey(x => x.DeviceId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
