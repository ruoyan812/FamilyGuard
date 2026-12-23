using System.Text.Json;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// 豁免应用清单：这些应用运行时不被罩子屏蔽、不禁用手势、不拦截快捷键。
///
/// = 内置固定清单（FamilyGuard 自身 + 系统工具）
/// + 管理后台动态清单（%ProgramData%\FamilyGuard\exempt-apps.json，进程名数组）。
///
/// 后台下发豁免应用时只需重写 exempt-apps.json，例如：
///   ["chrome", "msedge", "WeChat"]
/// 罩子每秒检测前台进程时会自动热加载，无需重启服务。
/// </summary>
internal static class ExemptApps
{
    private static readonly string CustomPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FamilyGuard", "exempt-apps.json");

    // 内置豁免：FamilyGuard 自身 + 系统工具 / 管理入口（进程名，不含 .exe）
    private static readonly HashSet<string> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        "FamilyGuard.Agent.Windows", "FamilyGuard.Watchdog",
        "SystemSettings", "ControlPanel", "cmd", "powershell", "pwsh",
        "WindowsTerminal", "Taskmgr", "mmc", "services", "explorer",
        "ApplicationFrameHost", "ShellExperienceHost", "SearchHost"
    };

    private static DateTime _lastWrite = DateTime.MinValue;
    private static HashSet<string> _custom = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>管理后台窗口标题特征（浏览器打开 admin-familyguard.812669.xyz 时标题含此串）。</summary>
    private static readonly string[] AdminTitleMarkers =
    {
        "FamilyGuard 管理后台",
        "admin-familyguard.812669.xyz"
    };

    public static bool IsExempt(string processName)
    {
        var name = Normalize(processName);
        if (name is null) return false;

        ReloadIfChanged();
        return BuiltIn.Contains(name) || _custom.Contains(name);
    }

    /// <summary>
    /// 进程名豁免，或窗口标题命中管理后台（例如浏览器打开 FamilyGuard 管理后台网页）。
    /// 这样只对管理后台标签页放行，不把整个浏览器都放进豁免清单。
    /// </summary>
    public static bool IsExemptWindow(string? processName, string? windowTitle)
    {
        if (IsExempt(processName ?? string.Empty)) return true;
        if (string.IsNullOrWhiteSpace(windowTitle)) return false;
        foreach (var marker in AdminTitleMarkers)
            if (windowTitle.Contains(marker, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>只去掉进程名末尾的 .exe，不能逐字符 TrimEnd，否则 chrome 会变成 chrom。</summary>
    private static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var name = value.Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? name[..^4]
            : name;
    }

    private static void ReloadIfChanged()
    {
        try
        {
            var write = File.Exists(CustomPath) ? File.GetLastWriteTimeUtc(CustomPath) : DateTime.MinValue;
            if (write == _lastWrite) return;

            if (!File.Exists(CustomPath))
            {
                _custom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            else
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(CustomPath));
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        var name = Normalize(item.GetString());
                        if (name is not null)
                            set.Add(name);
                    }
                }
                _custom = set;
            }
            _lastWrite = write;
        }
        catch
        {
            // 配置文件不存在或格式错误时保留上次的有效清单。
        }
    }
}
