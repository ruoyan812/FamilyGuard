namespace FamilyGuard.Agent.Windows;

/// <summary>
/// 透明遮罩：无边框、全屏置顶、半透明，中间显示「时间已到」。
///
/// 按用户重新定义的需求，不做 Esc/Alt+F4/Alt+Tab 屏蔽（那些属于原 T5.1 防绕过范围，已取消）。
/// 罩子进程本身可以被任务管理器结束 —— 抗关闭由 LocalSystem 服务 + 看门狗保证：
/// 罩子被关掉后服务会在几秒内重新拉起。
/// </summary>
public sealed class OverlayForm : Form
{
    public OverlayForm()
    {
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

        // 半透明黑罩 + 白字。Opacity 走 layered window，不拦截任何输入。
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

        // spike 排查用：双击罩子退出（仅 --standalone 模式挂上；服务模式不挂，
        // 避免用户误触后以为「关不掉」失效）
        if (Environment.GetCommandLineArgs().Contains("--standalone"))
            label.DoubleClick += (_, _) => Close();
    }

    /// <summary>防止 DPI 缩放导致罩子没盖满屏。</summary>
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Bounds = SystemInformation.VirtualScreen;
    }
}
