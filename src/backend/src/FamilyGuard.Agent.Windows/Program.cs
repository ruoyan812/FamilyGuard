using System.ServiceProcess;

namespace FamilyGuard.Agent.Windows;

internal static class Program
{
    private const string WatchdogMutexName = @"Local\FamilyGuard.Agent.Windows.Watchdog";

    /// <summary>
    /// 单可执行文件六种运行模式：
    /// - 无参数：作为 Windows Service 启动（LocalSystem，守护核心）
    /// - --overlay：作为用户会话里的透明罩子进程启动（由服务拉起）
    /// - --tray：作为用户会话里的托盘进程启动（由服务拉起，家长登录入口）
    /// - --standalone：前台直接跑罩子，方便 spike 阶段不装服务就能看效果
    /// - --watchdog：独立看门狗（由 SYSTEM 计划任务拉起，只负责把服务拉回）
    /// - --restore-gestures：卸载时恢复被临时禁用的系统手势
    /// </summary>
    private static void Main(string[] args)
    {
        if (args.Contains("--watchdog"))
        {
            RunWatchdog();
            return;
        }

        if (args.Contains("--restore-gestures"))
        {
            GestureGuard.Restore();
            return;
        }

        if (args.Contains("--tray"))
        {
            SessionLauncher.WriteTrayPid(Environment.ProcessId);
            try
            {
                ApplicationConfiguration.Initialize();
                Application.Run(new TrayApplicationContext());
            }
            finally
            {
                SessionLauncher.ClearTrayPid();
            }
            return;
        }

        if (args.Contains("--overlay") || args.Contains("--standalone"))
        {
            SessionLauncher.WriteOverlayPid(Environment.ProcessId);
            try
            {
                ApplicationConfiguration.Initialize();
                Application.Run(new OverlayForm());
            }
            finally
            {
                SessionLauncher.ClearOverlayPid();
            }
            return;
        }

        ServiceBase.Run(new AgentService());
    }

    /// <summary>
    /// 以 SYSTEM 运行的独立看门狗。计划任务每分钟会再触发一个实例，
    /// 用 Mutex 保证同时只有一个长驻实例；实例被结束后最多 1 分钟被任务拉回。
    /// </summary>
    private static void RunWatchdog()
    {
        using var singleton = new Mutex(true, WatchdogMutexName, out var createdNew);
        if (!createdNew) return;

        while (true)
        {
            try
            {
                using var svc = new ServiceController("FamilyGuardAgent");
                svc.Refresh();
                if (svc.Status == ServiceControllerStatus.Stopped)
                {
                    svc.Start();
                    WriteWatchdogLog("检测到 FamilyGuardAgent 已停止，已重新拉起。");
                }
            }
            catch (Exception ex)
            {
                WriteWatchdogLog($"检查服务失败：{ex.Message}");
            }

            Thread.Sleep(TimeSpan.FromSeconds(2));
        }
    }

    private static void WriteWatchdogLog(string message)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "FamilyGuard");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "watchdog.log"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch
        {
            // 日志失败不影响守护逻辑。
        }
    }
}
