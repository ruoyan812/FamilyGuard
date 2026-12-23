using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// 透明遮罩：无边框、工作区置顶（不盖任务栏）、半透明，中间显示「时间已到」。
///
/// 测试阶段：双击任意位置弹出密码框，输入 520812cc 后解锁 30 秒，
/// 到期由服务看门狗自动重新上锁，方便反复验证密码流程。
/// 罩子存在期间临时禁用三指/四指系统手势，退出或解锁后恢复原值；
/// 同时用低级键盘钩子兜底拦截手势触发的组合键，并用定时器反复重申置顶/前台。
/// </summary>
public sealed class OverlayForm : Form
{
    private const string TestPassword = "520812cc";
    private static readonly TimeSpan UnlockDuration = TimeSpan.FromSeconds(30);

    private static readonly IntPtr HwndTopmost = new IntPtr(-1);
    private static readonly IntPtr HwndNoTopMost = new IntPtr(-2);
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpShowWindow = 0x0040;
    private const uint SwpNoActivate = 0x0010;
    private const int SwShow = 5;
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;

    // 虚拟键
    private const int VkTab = 0x09;
    private const int VkD = 0x44;
    private const int VkLeft = 0x25;
    private const int VkRight = 0x27;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;
    private const int VkMenu = 0x12;
    private const int VkControl = 0x11;

    private System.Windows.Forms.Timer? _foregroundTimer;
    private IntPtr _keyboardHook;
    private NativeMethods.LowLevelKeyboardProc? _keyboardProc;
    private bool _unlocking;
    private bool _guardsSuspended;

    public OverlayForm()
    {
        SessionLauncher.ClearUnlock();
        GestureGuard.Disable();

        Text = "FamilyGuard";
        Icon = AppIcon.Create();
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;

        // 只覆盖工作区，不盖任务栏：家长仍可点托盘图标登录
        Bounds = GetOverlayBounds();

        TopMost = true;
        ShowInTaskbar = false;
        ControlBox = false;
        MaximizeBox = false;
        MinimizeBox = false;

        // 半透明黑罩 + 白字：整窗 Opacity 是 WinForms 唯一可靠的半透明方式。
        // 不要用 AllowTransparency + Alpha BackColor（会导致窗口不可见）。
        BackColor = Color.Black;
        Opacity = 0.38;
        Cursor = Cursors.Default;

        var label = new Label
        {
            Dock = DockStyle.Fill,
            Text = "时间已到",
            Font = new Font("Microsoft YaHei UI", 72, FontStyle.Bold),
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleCenter,
            UseCompatibleTextRendering = false
        };
        Controls.Add(label);

        // 测试阶段：双击罩子任意位置进入密码解锁（服务模式和 standalone 模式一致）。
        label.DoubleClick += (_, _) => ShowPasswordDialog();

        // 服务跨会话启动的进程容易被压在后面：每秒重申 SW_SHOW + HWND_TOPMOST；
        // 同时检查前台进程是否属于豁免清单，让豁免应用显示在薄膜上层。
        _foregroundTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _foregroundTimer.Tick += (_, _) => ApplyForegroundExemption();
        _foregroundTimer.Start();

        InstallKeyboardHook();
    }

    /// <summary>防止 DPI 缩放导致罩子没盖满工作区，并立刻抢到最上层。</summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Bounds = GetOverlayBounds();
        KeepOnTop();
        NativeMethods.SetForegroundWindow(Handle);
    }

    /// <summary>覆盖所有显示器工作区，但保留任务栏可点击。</summary>
    private static Rectangle GetOverlayBounds()
    {
        var screens = Screen.AllScreens;
        if (screens.Length == 0) return SystemInformation.VirtualScreen;

        var left = screens.Min(s => s.WorkingArea.Left);
        var top = screens.Min(s => s.WorkingArea.Top);
        var right = screens.Max(s => s.WorkingArea.Right);
        var bottom = screens.Max(s => s.WorkingArea.Bottom);
        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _foregroundTimer?.Stop();
        _foregroundTimer?.Dispose();
        UninstallKeyboardHook();
        GestureGuard.Restore();
        base.OnFormClosed(e);
    }

    private void KeepOnTop()
    {
        if (IsDisposed || !IsHandleCreated) return;
        NativeMethods.ShowWindow(Handle, SwShow);
        NativeMethods.SetWindowPos(
            Handle, HwndTopmost, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpShowWindow);
    }

    /// <summary>
    /// 枚举所有可见顶层窗口，找出豁免窗口（进程名命中清单，或窗口标题命中管理后台）。
    /// 不依赖 GetForegroundWindow：薄膜自己是全屏 TOPMOST，一旦它抢回前台，
    /// 用前台判断就会把前台进程认成我们自己，导致豁免应用「刚点开能开、之后永远锁死」。
    /// </summary>
    private static List<IntPtr> FindExemptWindows()
    {
        var result = new List<IntPtr>();
        NativeMethods.EnumWindows((hwnd, _) =>
        {
            if (hwnd == IntPtr.Zero || !NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd))
                return true;
            if (IsDesktopWindow(hwnd)) return true;

            var processName = GetWindowProcessName(hwnd);
            if (processName is null || IsOurProcess(processName)) return true;

            var title = GetWindowTitle(hwnd);
            if (ExemptApps.IsExemptWindow(processName, title))
                result.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return result;
    }

    private static string GetWindowTitle(IntPtr hwnd)
    {
        var buffer = new StringBuilder(512);
        var length = NativeMethods.GetWindowText(hwnd, buffer, buffer.Capacity);
        return length > 0 ? buffer.ToString() : string.Empty;
    }

    /// <summary>
    /// 薄膜始终 TOPMOST 可见、不隐藏、不降级，保证非豁免窗口始终被挡住。
    /// 存在豁免窗口（清单内进程或管理后台窗口）时，只把这些豁免窗口提到薄膜之上，
    /// 并恢复手势/按键；判定基于枚举窗口而非 GetForegroundWindow，
    /// 避免「薄膜抢回前台→前台变成自己→豁免应用再也起不来」的死锁。
    /// 豁免窗口全部关闭后，薄膜重新成为唯一最上层并恢复拦截。
    /// </summary>
    private void ApplyForegroundExemption()
    {
        if (IsDisposed || !IsHandleCreated) return;

        if (_unlocking || SessionLauncher.IsTrayDialogOpen())
        {
            SetGuardsSuspended(true);
            return;
        }

        var exemptWindows = FindExemptWindows();
        if (exemptWindows.Count > 0)
        {
            SetGuardsSuspended(true);
            KeepOnTop(); // 先确保薄膜 TOPMOST
            foreach (var hwnd in exemptWindows)
                NativeMethods.SetWindowPos(
                    hwnd, HwndTopmost, 0, 0, 0, 0,
                    SwpNoMove | SwpNoSize | SwpShowWindow);
            return;
        }

        // 没有豁免窗口：薄膜恢复最上层并恢复手势/按键拦截
        SetGuardsSuspended(false);
        KeepOnTop();
    }

    private static bool IsDesktopWindow(IntPtr hwnd)
    {
        var buffer = new StringBuilder(64);
        var length = NativeMethods.GetClassName(hwnd, buffer, buffer.Capacity);
        if (length <= 0) return false;
        return buffer.ToString() is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";
    }

    private static string? GetWindowProcessName(IntPtr hwnd)
    {
        if (NativeMethods.GetWindowThreadProcessId(hwnd, out var pid) == 0 || pid == 0)
            return null;
        try
        {
            return Process.GetProcessById((int)pid).ProcessName;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsOurProcess(string processName) =>
        string.Equals(processName, Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase);

    private void SetGuardsSuspended(bool suspended)
    {
        if (_guardsSuspended == suspended) return;
        _guardsSuspended = suspended;

        if (suspended)
        {
            UninstallKeyboardHook();
            GestureGuard.Restore();
        }
        else
        {
            GestureGuard.Disable();
            InstallKeyboardHook();
        }
    }

    private void InstallKeyboardHook()
    {
        _keyboardProc = KeyboardHookProc;
        _keyboardHook = NativeMethods.SetWindowsHookEx(WhKeyboardLl, _keyboardProc, IntPtr.Zero, 0);
    }

    private void UninstallKeyboardHook()
    {
        if (_keyboardHook == IntPtr.Zero) return;
        NativeMethods.UnhookWindowsHookEx(_keyboardHook);
        _keyboardHook = IntPtr.Zero;
    }

    private IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && !_unlocking && !_guardsSuspended && wParam.ToInt32() == WmKeyDown)
        {
            var kb = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);
            if (IsBlockedCombo(kb.vkCode))
                return new IntPtr(1); // 吞掉按键，不给 Shell 处理
        }
        return NativeMethods.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static bool IsBlockedCombo(uint vk)
    {
        bool win = IsKeyDown(VkLWin) || IsKeyDown(VkRWin);
        bool alt = IsKeyDown(VkMenu);
        bool ctrl = IsKeyDown(VkControl);

        // 三指手势对应的系统组合键：上滑=任务视图/切应用，下滑=显示桌面
        if (vk == VkTab && (win || alt || (ctrl && alt))) return true;
        if (vk == VkD && win) return true;
        if ((vk == VkLeft || vk == VkRight) && win) return true;
        return false;
    }

    private static bool IsKeyDown(int vk) => (NativeMethods.GetAsyncKeyState(vk) & 0x8000) != 0;

    private void ShowPasswordDialog()
    {
        // 密码框打开时暂停抢前台和键盘拦截，否则输入框拿不到焦点和 Tab/Enter。
        _unlocking = true;
        try
        {
            using var dlg = new Form
            {
                Text = "FamilyGuard 解锁",
                ClientSize = new Size(380, 170),
                StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                ShowInTaskbar = false,
                TopMost = true,
                MaximizeBox = false,
                MinimizeBox = false
            };

            var tip = new Label
            {
                Text = "测试阶段：请输入解锁密码",
                Location = new Point(20, 16),
                Size = new Size(340, 28),
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei UI", 11)
            };

            var input = new TextBox
            {
                PasswordChar = '*',
                Location = new Point(60, 54),
                Size = new Size(260, 34),
                Font = new Font("Microsoft YaHei UI", 14),
                TextAlign = HorizontalAlignment.Center
            };

            var ok = new Button
            {
                Text = "解锁",
                Location = new Point(90, 108),
                Size = new Size(90, 36)
            };

            var cancel = new Button
            {
                Text = "取消",
                DialogResult = DialogResult.Cancel,
                Location = new Point(200, 108),
                Size = new Size(90, 36)
            };

            ok.Click += (_, _) =>
            {
                if (input.Text == TestPassword)
                {
                    SessionLauncher.SetUnlocked(UnlockDuration);
                    GestureGuard.Restore();
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                }
                else
                {
                    MessageBox.Show(dlg, "密码错误，请重试。", "FamilyGuard",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    input.Clear();
                    input.Focus();
                }
            };

            dlg.AcceptButton = ok;
            dlg.CancelButton = cancel;
            dlg.Shown += (_, _) => input.Focus();
            dlg.Controls.Add(tip);
            dlg.Controls.Add(input);
            dlg.Controls.Add(ok);
            dlg.Controls.Add(cancel);

            if (dlg.ShowDialog(this) == DialogResult.OK)
                Close();
        }
        finally
        {
            _unlocking = false;
        }
    }
}

/// <summary>
/// 罩子存在期间临时禁用系统多指手势，避免三指上滑切应用、下滑显示桌面钻空子。
/// 原值备份在 HKCU\Software\FamilyGuard\Agent\GestureBackup；
/// 若罩子被强杀来不及恢复，下次启动时先恢复再重新禁用，不会把备份越改越乱。
/// 注册表改完广播 WM_SETTINGCHANGE，让 Shell 立即刷新手势设置。
/// </summary>
internal static class GestureGuard
{
    private const string TouchpadKey = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
    private const string TouchpadValue = "ThreeFingerSlideEnabled";
    private const string TouchKey = @"Control Panel\Desktop";
    private const string TouchValue = "TouchGestureSetting";
    private const string BackupKey = @"Software\FamilyGuard\Agent\GestureBackup";
    private const string Marker = "DisabledByFamilyGuard";

    public static void Disable()
    {
        try
        {
            Restore(); // 上次被强杀留下的标记先恢复，避免覆盖用户原值
            using var backup = Registry.CurrentUser.CreateSubKey(BackupKey);
            if (backup is null) return;

            SaveOriginal(backup, TouchpadKey, TouchpadValue, "Touchpad");
            SaveOriginal(backup, TouchKey, TouchValue, "Touch");

            SetDword(TouchpadKey, TouchpadValue, 0);
            SetDword(TouchKey, TouchValue, 0);
            backup.SetValue(Marker, 1, RegistryValueKind.DWord);
            NotifySettingChange();
        }
        catch
        {
            // 手势禁用失败不影响罩子本身，键盘钩子仍会兜底。
        }
    }

    public static void Restore()
    {
        try
        {
            using var backup = Registry.CurrentUser.OpenSubKey(BackupKey);
            if (backup is null) return;
            if (backup.GetValue(Marker) is not int marker || marker != 1) return;

            RestoreOne(backup, TouchpadKey, TouchpadValue, "Touchpad");
            RestoreOne(backup, TouchKey, TouchValue, "Touch");
            backup.SetValue(Marker, 0, RegistryValueKind.DWord);
            NotifySettingChange();
        }
        catch
        {
            // 恢复失败时保留标记，下次启动会再试。
        }
    }

    private static void NotifySettingChange()
    {
        try
        {
            var result = IntPtr.Zero;
            var broadcast = new IntPtr(0xffff);
            NativeMethods.SendMessageTimeout(broadcast, 0x001A, IntPtr.Zero, "Windows", 0x0002, 1000, out result);
            NativeMethods.SendMessageTimeout(broadcast, 0x001A, IntPtr.Zero, @"Control Panel\Desktop", 0x0002, 1000, out result);
        }
        catch
        {
            // 广播失败不影响注册表值本身。
        }
    }

    private static void SaveOriginal(RegistryKey backup, string subKey, string valueName, string prefix)
    {
        using var key = Registry.CurrentUser.OpenSubKey(subKey);
        var value = key?.GetValue(valueName);
        if (value is int original)
        {
            backup.SetValue(prefix + "Value", original, RegistryValueKind.DWord);
            backup.SetValue(prefix + "Missing", 0, RegistryValueKind.DWord);
        }
        else
        {
            backup.SetValue(prefix + "Missing", 1, RegistryValueKind.DWord);
        }
    }

    private static void RestoreOne(RegistryKey backup, string subKey, string valueName, string prefix)
    {
        using var key = Registry.CurrentUser.CreateSubKey(subKey);
        if (key is null) return;

        if (backup.GetValue(prefix + "Missing") is int missing && missing == 1)
        {
            key.DeleteValue(valueName, false);
            return;
        }

        if (backup.GetValue(prefix + "Value") is int original)
            key.SetValue(valueName, original, RegistryValueKind.DWord);
    }

    private static void SetDword(string subKey, string valueName, int value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(subKey);
        key?.SetValue(valueName, value, RegistryValueKind.DWord);
    }
}
