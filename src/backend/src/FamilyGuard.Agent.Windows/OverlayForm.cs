using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// 透明遮罩：无边框、全屏置顶、半透明，中间显示「时间已到」。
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
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpShowWindow = 0x0040;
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

    public OverlayForm()
    {
        SessionLauncher.ClearUnlock();
        GestureGuard.Disable();

        Text = "FamilyGuard";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;

        // 覆盖整个虚拟桌面（单显示器下即主屏；多显示器时也正确）
        Bounds = SystemInformation.VirtualScreen;

        TopMost = true;
        ShowInTaskbar = false;
        ControlBox = false;
        MaximizeBox = false;
        MinimizeBox = false;

        // 半透明黑罩 + 白字。窗口本身接收双击事件。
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

        // 服务跨会话启动的进程容易被压在后面：每秒重申 SW_SHOW + HWND_TOPMOST + 前台。
        _foregroundTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _foregroundTimer.Tick += (_, _) => KeepOnTop();
        _foregroundTimer.Start();

        InstallKeyboardHook();
    }

    /// <summary>防止 DPI 缩放导致罩子没盖满屏，并立刻抢到最上层。</summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Bounds = SystemInformation.VirtualScreen;
        KeepOnTop();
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
        if (_unlocking || IsDisposed || !IsHandleCreated) return;
        NativeMethods.ShowWindow(Handle, SwShow);
        NativeMethods.SetWindowPos(
            Handle, HwndTopmost, 0, 0, 0, 0,
            SwpNoMove | SwpNoSize | SwpShowWindow);
        NativeMethods.SetForegroundWindow(Handle);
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
        if (nCode >= 0 && !_unlocking && wParam.ToInt32() == WmKeyDown)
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
