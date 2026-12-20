namespace FamilyGuard.Domain.Entities;

public class UsageDaily
{
    public Guid DeviceId { get; set; }
    public DateOnly Date { get; set; }
    public int LockedMinutes { get; set; }
    public int UnlockedMinutes { get; set; }
    public int QuotaMinutes { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
