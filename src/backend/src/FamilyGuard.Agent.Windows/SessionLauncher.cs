using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// 把透明罩子启动到用户交互会话。服务在 Session 0，必须跨会话启动。
/// </summary>
internal static class SessionLauncher
{
    /// <summary>当前罩子进程的 PID（服务重启后为 0，看门狗会重新拉起）。</summary>
    private static int _overlayPid;

    public static bool IsOverlayRunning()
    {
        if (_overlayPid <= 0) return false;
        try
        {
            var p = Process.GetProcessById(_overlayPid);
            return !p.HasExited;
        }
        catch (ArgumentException) { return false; }   // 进程已退出
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>
    /// 在活动控制台会话里启动罩子进程。
    /// 失败时返回带原因的 error，便于写事件日志排查。
    /// </summary>
    public static bool TryLaunch(out string error)
    {
        error = string.Empty;
        try
        {
            uint sessionId = NativeMethods.WTSGetActiveConsoleSessionId();
            if (sessionId == 0xFFFFFFFF)
            {
                error = "没有活动的控制台会话（用户尚未登录？）";
                return false;
            }

            if (!NativeMethods.WTSQueryUserToken(sessionId, out var userToken) || userToken == IntPtr.Zero)
            {
                error = $"WTSQueryUserToken 失败，Win32={Marshal.GetLastWin32Error()}";
                return false;
            }

            try
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                {
                    error = $"找不到可执行文件：{exePath}";
                    return false;
                }

                var si = new NativeMethods.STARTUPINFO
                {
                    cb = Marshal.SizeOf<NativeMethods.STARTUPINFO>(),
                    lpDesktop = "winsta0\\default"
                };

                // 命令行必须带引号包住路径（防空格路径），并附 --overlay 参数
                var cmdLine = $"\"{exePath}\" --overlay";
                var ok = NativeMethods.CreateProcessAsUser(
                    userToken,
                    exePath,
                    cmdLine,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    false,
                    0,
                    IntPtr.Zero,
                    null,
                    ref si,
                    out var pi);

                if (!ok)
                {
                    error = $"CreateProcessAsUser 失败，Win32={Marshal.GetLastWin32Error()}";
                    return false;
                }

                NativeMethods.CloseHandle(pi.hThread);
                NativeMethods.CloseHandle(pi.hProcess);
                _overlayPid = pi.dwProcessId;
                return true;
            }
            finally
            {
                NativeMethods.CloseHandle(userToken);
            }
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }
}
