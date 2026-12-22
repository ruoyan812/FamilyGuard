using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// 把透明罩子启动到用户交互会话。服务在 Session 0，必须跨会话启动。
/// </summary>
internal static class SessionLauncher
{
    private const string OverlayProcessName = "FamilyGuard.Agent.Windows";
    private static readonly string PidFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FamilyGuard",
        "overlay.pid");
    private static readonly string UnlockUntilFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FamilyGuard",
        "unlocked-until.txt");

    /// <summary>本进程（服务）拉起的罩子 PID；跨进程以 overlay.pid 为准。</summary>
    private static int _overlayPid;

    public static bool IsOverlayRunning()
    {
        if (IsAlive(_overlayPid)) return true;

        var pid = ReadPidFile();
        if (pid <= 0) return false;
        if (!IsAlive(pid))
        {
            ClearOverlayPid();
            return false;
        }
        _overlayPid = pid;
        return true;
    }

    private static bool IsAlive(int pid)
    {
        if (pid <= 0) return false;
        try
        {
            var p = Process.GetProcessById(pid);
            return !p.HasExited &&
                   p.ProcessName.Equals(OverlayProcessName, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    public static void WriteOverlayPid(int pid)
    {
        try
        {
            var dir = Path.GetDirectoryName(PidFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(PidFilePath, pid.ToString());
        }
        catch
        {
            // 写不进 ProgramData 时不影响罩子本身，仅影响跨进程去重。
        }
    }

    public static void ClearOverlayPid()
    {
        try { File.Delete(PidFilePath); } catch { }
    }

    private static int ReadPidFile()
    {
        try
        {
            if (!File.Exists(PidFilePath)) return 0;
            return int.TryParse(File.ReadAllText(PidFilePath).Trim(), out var pid) ? pid : 0;
        }
        catch { return 0; }
    }

    /// <summary>测试阶段解锁后暂时不再显示罩子；到期后看门狗会自动重新上锁。</summary>
    public static bool IsUnlocked()
    {
        try
        {
            if (!File.Exists(UnlockUntilFilePath)) return false;
            var text = File.ReadAllText(UnlockUntilFilePath).Trim();
            return long.TryParse(text, out var ticks) && DateTime.UtcNow.Ticks < ticks;
        }
        catch { return false; }
    }

    public static void SetUnlocked(TimeSpan duration)
    {
        try
        {
            var dir = Path.GetDirectoryName(UnlockUntilFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(UnlockUntilFilePath, DateTime.UtcNow.Add(duration).Ticks.ToString());
        }
        catch
        {
            // 写不进 ProgramData 时只看罩子是否还在，不影响解锁动作本身。
        }
    }

    public static void ClearUnlock()
    {
        try { File.Delete(UnlockUntilFilePath); } catch { }
    }

    /// <summary>
    /// 在活动控制台会话里启动罩子进程。
    /// 失败时返回带原因的 error，便于写事件日志排查。
    /// </summary>
    public static bool TryLaunch(out string error, string? executablePath = null)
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
                var exePath = executablePath ?? Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                {
                    error = $"找不到可执行文件：{exePath}";
                    return false;
                }

                var si = new NativeMethods.STARTUPINFO
                {
                    cb = Marshal.SizeOf<NativeMethods.STARTUPINFO>(),
                    lpDesktop = "winsta0\\default",
                    dwFlags = 0x0001,   // STARTF_USESHOWWINDOW
                    wShowWindow = 5     // SW_SHOW：让罩子一启动就显示，而不是躲在任务视图里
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
                WriteOverlayPid(_overlayPid);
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
