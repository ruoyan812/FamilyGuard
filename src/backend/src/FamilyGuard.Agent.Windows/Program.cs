using System.ServiceProcess;

namespace FamilyGuard.Agent.Windows;

internal static class Program
{
    /// <summary>
    /// 单可执行文件两种运行模式：
    /// - 无参数：作为 Windows Service 启动（LocalSystem，守护核心）
    /// - --overlay：作为用户会话里的透明罩子进程启动（由服务拉起）
    /// - --standalone：前台直接跑罩子，方便 spike 阶段不装服务就能看效果
    /// </summary>
    private static void Main(string[] args)
    {
        if (args.Contains("--overlay") || args.Contains("--standalone"))
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new OverlayForm());
            return;
        }

        ServiceBase.Run(new AgentService());
    }
}
