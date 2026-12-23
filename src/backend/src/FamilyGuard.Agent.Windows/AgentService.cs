using System.ServiceProcess;
using System.Timers;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// FamilyGuard 守护服务（以 LocalSystem 运行）。
///
/// 职责：
/// 1. 开机自启（服务 StartupType=Automatic，由 SCM 拉起，不依赖登录用户）
/// 2. 把透明罩子和托盘进程启动到用户会话（服务在 Session 0，必须跨会话）
/// 3. 看门狗：罩子/托盘被任务管理器结束后几秒内自动重新拉起
///
/// 「关不掉」的真实实现方式（务必理解，之前的理解是错的）：
/// - 管理员令牌带 SeDebugPrivilege，以管理员运行的任务管理器**可以**结束 SYSTEM 进程；
///   「SYSTEM 完整性级别高就被拒绝访问」不成立。
/// - 因此不追求「禁止结束」，而是「关掉立刻恢复」：
///   a) CanStop=false → services.msc 的「停止」按钮灰掉、sc stop 被拒（堵正常停止）；
///   b) SCM failure actions → 进程被任务管理器结束后，SCM 判定异常退出并自动重启；
///   c) 计划任务每分钟兜底 → 即使 SCM 恢复失效也能拉回服务；
///   d) 本服务内 2 秒看门狗 → 罩子被结束后立刻拉回。
/// 四层叠加，效果上「关不掉」。
/// </summary>
public sealed class AgentService : ServiceBase
{
    private System.Timers.Timer? _watchdog;

    public AgentService()
    {
        ServiceName = "FamilyGuardAgent";
        // 关键：设为不可停止。services.msc 的「停止」按钮会灰掉，sc stop 会被拒，
        // 这样用户无法通过正常途径停止服务（正常停止不会触发 SCM 失败恢复）。
        CanStop = false;
        CanShutdown = true;
        AutoLog = true;
    }

    protected override void OnStart(string[] args)
    {
        TryEnsureTray();
        TryEnsureOverlay();

        _watchdog = new System.Timers.Timer(TimeSpan.FromSeconds(2));
        _watchdog.Elapsed += OnWatchdogTick;
        _watchdog.AutoReset = true;
        _watchdog.Start();

        EventLog.WriteEntry("FamilyGuard 服务已启动，看门狗运行中。");
    }

    protected override void OnStop()
    {
        if (_watchdog is not null)
        {
            _watchdog.Stop();
            _watchdog.Dispose();
            _watchdog = null;
        }
        EventLog.WriteEntry("FamilyGuard 服务已停止。");
    }

    protected override void OnShutdown()
    {
        OnStop();
    }

    private void OnWatchdogTick(object? sender, ElapsedEventArgs e)
    {
        TryEnsureTray();
        TryEnsureOverlay();
    }

    private void TryEnsureOverlay()
    {
        // 测试阶段双击输入正确密码后，短时间内不再盖回去；到期自动恢复上锁。
        if (SessionLauncher.IsUnlocked()) return;
        if (SessionLauncher.IsOverlayRunning()) return;

        if (SessionLauncher.TryLaunch(out var error))
            EventLog.WriteEntry("透明罩子已（重新）启动。");
        else
            EventLog.WriteEntry($"罩子启动失败：{error}", System.Diagnostics.EventLogEntryType.Warning);
    }

    private void TryEnsureTray()
    {
        if (SessionLauncher.IsTrayRunning()) return;

        if (SessionLauncher.TryLaunchTray(out var error))
        {
            EventLog.WriteEntry("托盘进程已（重新）启动。");
        }
        else
        {
            EventLog.WriteEntry($"托盘启动失败：{error}", System.Diagnostics.EventLogEntryType.Warning);
        }
    }
}
