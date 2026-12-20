using FamilyGuard.Agent.Core.Abstractions;

namespace FamilyGuard.Agent.Core.Services;

/// <summary>
/// 豁免规则：系统设置、终端、后台自定义应用不触发弹窗。
/// 弹窗出现后任何应用不可绕过（由 OverlayController 强制模态保证）。
/// </summary>
public sealed class ExemptionRules
{
    private static readonly string[] SystemAppPaths =
    [
        "system32\\systemsettings.exe", "system32\\control.exe",
        "/usr/bin/gnome-control-center", "/usr/bin/settings",
        "/usr/bin/kate", "/usr/bin/xterm", "/usr/bin/gnome-terminal",
        "windows\\system32\\cmd.exe", "windows\\system32\\windowspowershell"
    ];

    private readonly HashSet<string> _customExemptions = new(StringComparer.OrdinalIgnoreCase);

    public void SetCustomExemptions(IEnumerable<string> appIds)
    {
        _customExemptions.Clear();
        foreach (var id in appIds) _customExemptions.Add(id);
    }

    public bool IsExempt(AppProcess app)
    {
        if (_customExemptions.Contains(app.Id) || _customExemptions.Contains(app.Name))
            return true;
        var normalized = app.Path.Replace('/', '\\').ToLowerInvariant();
        return SystemAppPaths.Any(p => normalized.Contains(p.Replace('/', '\\')));
    }

    public IReadOnlyList<AppProcess> FilterTriggering(IEnumerable<AppProcess> apps)
        => apps.Where(a => !IsExempt(a)).ToList();
}
