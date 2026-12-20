namespace FamilyGuard.Agent.Core.Services;

/// <summary>本地策略判定：当前是否应锁定（时段 + 每日配额）。</summary>
public sealed class PolicyEnforcer
{
    public sealed record Window(string Start, string End, List<int> Days);
    public sealed record Rules(List<Window> Windows, int DailyQuotaMinutes, int UsedMinutesToday);

    public bool ShouldLock(Rules rules, DateTimeOffset localNow)
    {
        if (!IsWithinAllowedWindow(rules.Windows, localNow)) return true;
        if (rules.DailyQuotaMinutes > 0 && rules.UsedMinutesToday >= rules.DailyQuotaMinutes) return true;
        return false;
    }

    private static bool IsWithinAllowedWindow(IReadOnlyList<Window> windows, DateTimeOffset now)
    {
        if (windows.Count == 0) return true; // 无时段限制表示全天允许
        var day = (int)now.DayOfWeek;
        var minutes = now.Hour * 60 + now.Minute;
        foreach (var w in windows)
        {
            if (!w.Days.Contains(day)) continue;
            if (!TryParse(w.Start, out var start) || !TryParse(w.End, out var end)) continue;
            if (start <= end)
            {
                if (minutes >= start && minutes < end) return true;
            }
            else if (minutes >= start || minutes < end) // 跨零点
            {
                return true;
            }
        }
        return false;
    }

    private static bool TryParse(string hhmm, out int minutes)
    {
        minutes = 0;
        var parts = hhmm.Split(':');
        if (parts.Length != 2) return false;
        if (!int.TryParse(parts[0], out var h) || !int.TryParse(parts[1], out var m)) return false;
        if (h is < 0 or > 23 || m is < 0 or > 59) return false;
        minutes = h * 60 + m;
        return true;
    }
}
