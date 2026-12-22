using System.ServiceProcess;
using System.Timers;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// FamilyGuard 守护服务（以 LocalSystem 运行）。
///
/// 职责：
/// 1. 开机自启（服务 StartupType=Automatic，由 SCM 拉起，不依赖登录用户）
/// 2. 把透明罩子启动到用户会话（服务在 Session 0，必须跨会话）
/// 3. 看门狗：罩子被任务管理器结束后几秒内自动重新拉起
///
/// 为什么任务管理器关不掉：
/// 服务进程以 LocalSystem 运行，完整性级别高于管理员账号；
/// 任务管理器（即使以管理员运行）对 SYSTEM 进程点「结束任务」会被拒绝访问。
/// 罩子进程本身在用户会话、可被结束，但看门狗会立刻拉回 —— 效果上同样关不掉。
/// </summary>
public sealed class AgentService : ServiceBase
{
    private System.Timers.Timer? _watchdog;

    public AgentService()
    {
        ServiceName = "FamilyGuardAgent";
        CanStop = true;
        CanShutdown = true;
        AutoLog = true;
    }

    protected override void OnStart(string[] args)
    {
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
        TryEnsureOverlay();
    }

    private void TryEnsureOverlay()
    {
        if (SessionLauncher.IsOverlayRunning()) return;

        if (SessionLauncher.TryLaunch(out var error))
            EventLog.WriteEntry("透明罩子已（重新）启动。");
        else
            EventLog.WriteEntry($"罩子启动失败：{error}", System.Diagnostics.EventLogEntryType.Warning);
    }
}
