using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace FamilyGuard.Agent.Windows;

/// <summary>
/// 用户交互会话里的托盘应用：登录家长账号、显示登录态、立即上锁。
/// 不提供退出入口——退出由服务/看门狗体系管理。
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly Icon _icon;
    private readonly TaskbarIconForm _button;
    private static readonly string TrayLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FamilyGuard", "tray.log");
    private readonly ToolStripMenuItem _loginItem;
    private readonly ToolStripMenuItem _statusItem;
    private readonly System.Windows.Forms.Timer _refreshTimer;
    private ParentApiClient _api;
    private ParentToken? _token;
    private bool _busy;

    public TrayApplicationContext()
    {
        _api = new ParentApiClient(ParentApiClient.DefaultBaseUrl);
        _token = ParentTokenStore.Load();
        _ = RefreshIfNeededAsync();

        _loginItem = new ToolStripMenuItem("登录家长账号...", null, async (_, _) => await ShowLoginAsync());
        _statusItem = new ToolStripMenuItem("未登录", null) { Enabled = false };
        var lockItem = new ToolStripMenuItem("立即上锁", null, (_, _) => SessionLauncher.ClearUnlock());
        var aboutItem = new ToolStripMenuItem("关于 FamilyGuard", null, (_, _) =>
            MessageBox.Show("FamilyGuard Agent\nWindows 家长守护端", "关于",
                MessageBoxButtons.OK, MessageBoxIcon.Information));

        var menu = new ContextMenuStrip();
        menu.Items.Add(_loginItem);
        menu.Items.Add(_statusItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(lockItem);
        menu.Items.Add(aboutItem);

        _icon = CreateTrayIcon();
        _tray = new NotifyIcon
        {
            Icon = _icon,
            Text = "FamilyGuard",
            ContextMenuStrip = menu
        };
        _tray.DoubleClick += async (_, _) => await ShowLoginAsync();
        _tray.Visible = true;
        _tray.ShowBalloonTip(6000, "FamilyGuard", "已启动，点击任务栏 🏠 图标登录家长账号", ToolTipIcon.Info);

        _button = new TaskbarIconForm(() => _ = ShowLoginAsync());
        _button.Show();
        WriteTrayLog("托盘与任务栏 🏠 图标已启动。");

        _refreshTimer = new System.Windows.Forms.Timer { Interval = 60_000 };
        _refreshTimer.Tick += async (_, _) => await RefreshIfNeededAsync();
        _refreshTimer.Start();

        UpdateStatus();
    }

    private async Task ShowLoginAsync()
    {
        if (_busy) return;
        _busy = true;
        _loginItem.Enabled = false;
        SessionLauncher.SetTrayDialogOpen(true);
        try
        {
            using var form = new LoginForm(_api.BaseUrl);
            if (form.ShowDialog() != DialogResult.OK) return;

            _api = new ParentApiClient(form.ApiBase);
            var token = await _api.LoginAsync(form.Email, form.Password);
            var me = await _api.GetMeAsync(token.AccessToken);
            if (!string.Equals(me.Role, "parent", StringComparison.OrdinalIgnoreCase))
                throw new ParentApiException(403, "FORBIDDEN", "该账号不是家长账号。");

            _token = token;
            ParentTokenStore.Save(token);
            UpdateStatus();
            MessageBox.Show($"已登录家长账号：{me.Email}", "FamilyGuard",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (ParentApiException ex)
        {
            WriteTrayLog($"登录失败 {ex.Code}: {ex.Message}");
            MessageBox.Show($"{ex.Code}\n{ex.Message}", "登录失败",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            WriteTrayLog($"登录异常: {ex.Message}");
            MessageBox.Show(ex.Message, "登录失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            SessionLauncher.SetTrayDialogOpen(false);
            _loginItem.Enabled = true;
            _busy = false;
        }
    }

    private async Task RefreshIfNeededAsync()
    {
        if (_token is null || _busy) return;
        if (_token.ExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1)) return;

        try
        {
            var refreshed = await _api.RefreshAsync(_token.RefreshToken, _token.Email);
            _token = refreshed;
            ParentTokenStore.Save(refreshed);
            UpdateStatus();
        }
        catch
        {
            ParentTokenStore.Clear();
            _token = null;
            UpdateStatus();
        }
    }

    private void UpdateStatus()
    {
        var label = _token is null
            ? "未登录"
            : $"已登录：{_token.Email}";
        _statusItem.Text = label;
        _tray.Text = $"FamilyGuard - {label}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _refreshTimer.Stop();
            _refreshTimer.Dispose();
            _tray.Visible = false;
            _tray.Dispose();
            _icon.Dispose();
            _button.Close();
            _button.Dispose();
        }
        base.Dispose(disposing);
    }

    private static Icon CreateTrayIcon() => AppIcon.Create();

    private static void WriteTrayLog(string message)
    {
        try
        {
            var dir = Path.GetDirectoryName(TrayLogPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.AppendAllText(TrayLogPath,
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch { }
    }
}

/// <summary>全局应用图标：纯 🏠 emoji（无底色、无圆圈、无其它图案），托盘/登录窗/任务栏共用。</summary>
internal static class AppIcon
{
    public static Bitmap CreateBitmap(int size = 64)
    {
        var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        // 用 Segoe UI Emoji 直接渲染 🏠，不加任何底色/图形
        using var font = new Font("Segoe UI Emoji", size * 0.78f, GraphicsUnit.Pixel);
        TextRenderer.DrawText(
            graphics, "🏠", font,
            new Rectangle(0, 0, size, size),
            Color.White,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        return bitmap;
    }

    public static Icon Create()
    {
        using var bitmap = CreateBitmap(64);
        return Icon.FromHandle(bitmap.GetHicon());
    }
}

/// <summary>
/// 真正的任务栏图标：最小化窗口 + ShowInTaskbar=true，任务栏显示纯 🏠 emoji，
/// 不会被托盘折叠隐藏、也不会浮在屏幕右下角。点击任务栏按钮时拦截还原并打开登录页。
/// </summary>
internal sealed class TaskbarIconForm : Form
{
    private const int WmSysCommand = 0x0112;
    private const int ScRestore = 0xF120;
    private readonly Action _onClick;
    private DateTime _lastTrigger = DateTime.MinValue;

    public TaskbarIconForm(Action onClick)
    {
        _onClick = onClick;
        Text = ""; // 任务栏只显示 🏠 图标，不显示文字
        Icon = AppIcon.Create();
        ShowInTaskbar = true;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        ControlBox = false;
        MinimizeBox = false;
        MaximizeBox = false;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(-32000, -32000);
        Size = new Size(1, 1);
        WindowState = FormWindowState.Minimized;
    }

    private void Trigger()
    {
        var now = DateTime.UtcNow;
        if (now - _lastTrigger < TimeSpan.FromMilliseconds(600)) return;
        _lastTrigger = now;
        _onClick();
    }

    protected override void WndProc(ref Message m)
    {
        // 点击任务栏按钮时系统尝试还原最小化窗口：拦截，改为打开登录页，窗口继续最小化
        if (m.Msg == WmSysCommand && (m.WParam.ToInt32() & 0xFFF0) == ScRestore)
        {
            Trigger();
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (WindowState != FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Minimized;
            Trigger();
        }
    }
}

internal sealed class LoginForm : Form
{
    private readonly string _apiBase;
    private readonly TextBox _email;
    private readonly TextBox _password;

    public string ApiBase => _apiBase;
    public string Email => _email.Text.Trim();
    public string Password => _password.Text;

    public LoginForm(string apiBase)
    {
        _apiBase = apiBase;

        // 手工按 DPI 等比缩放，避免 AutoScaleMode.Dpi 与固定像素坐标叠加导致控件溢出被裁切
        float s;
        using (var g = Graphics.FromHwnd(IntPtr.Zero))
            s = Math.Max(1f, g.DpiX / 96f);
        int S(int v) => (int)Math.Round(v * s);
        Font F(float size, FontStyle style = FontStyle.Regular) =>
            new Font("Microsoft YaHei UI", size * s, style);

        Text = "家长登录";
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(S(720), S(460));
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        Font = F(9);
        BackColor = Color.FromArgb(247, 249, 252);
        Icon = AppIcon.Create();

        var header = new Panel
        {
            Location = new Point(0, 0),
            Size = new Size(S(720), S(76)),
            BackColor = Color.FromArgb(32, 78, 207)
        };
        header.Controls.Add(new Label
        {
            Text = "🏠  FamilyGuard 家长登录",
            Dock = DockStyle.Fill,
            ForeColor = Color.White,
            Font = F(12, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter
        });
        Controls.Add(header);

        Controls.Add(new Label
        {
            Text = $"服务器：{apiBase}",
            Location = new Point(S(40), S(96)),
            Size = new Size(S(640), S(20)),
            Font = F(8),
            ForeColor = Color.FromArgb(95, 105, 122)
        });

        var emailLabel = new Label
        {
            Text = "邮箱",
            Location = new Point(S(40), S(152)),
            Size = new Size(S(80), S(24)),
            Font = F(9)
        };
        _email = new TextBox
        {
            Location = new Point(S(130), S(148)),
            Size = new Size(S(550), S(32)),
            Font = F(10),
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(emailLabel);
        Controls.Add(_email);

        var passwordLabel = new Label
        {
            Text = "密码",
            Location = new Point(S(40), S(222)),
            Size = new Size(S(80), S(24)),
            Font = F(9)
        };
        _password = new TextBox
        {
            Location = new Point(S(130), S(218)),
            Size = new Size(S(550), S(32)),
            Font = F(10),
            PasswordChar = '*',
            UseSystemPasswordChar = true,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(passwordLabel);
        Controls.Add(_password);

        var cancel = new Button
        {
            Text = "取消",
            DialogResult = DialogResult.Cancel,
            Location = new Point(S(410), S(330)),
            Size = new Size(S(130), S(34)),
            FlatStyle = FlatStyle.Flat,
            Font = F(9)
        };
        var ok = new Button
        {
            Text = "登 录",
            DialogResult = DialogResult.OK,
            Location = new Point(S(550), S(330)),
            Size = new Size(S(130), S(34)),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(32, 78, 207),
            ForeColor = Color.White,
            Font = F(9, FontStyle.Bold)
        };
        ok.FlatAppearance.BorderSize = 0;
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(Email) || string.IsNullOrWhiteSpace(Password))
            {
                MessageBox.Show(this, "请输入邮箱和密码。", "登录失败",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
            }
        };

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(cancel);
        Controls.Add(ok);
        Shown += (_, _) => _email.Focus();
    }
}
