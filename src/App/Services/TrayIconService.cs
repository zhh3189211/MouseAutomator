using System.IO;
using System.Windows;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace MouseAutomator.App.Services;

/// <summary>
/// 托盘图标：窗口隐藏到托盘时提供「恢复 / 退出」入口。
/// 用 WinForms 的 NotifyIcon（WPF 没有等价物），菜单颜色跟随当前皮肤，
/// 否则深色皮肤下会冒出一块系统浅色的右键菜单。
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private const string IconUri = "pack://application:,,,/Resources/AppIcon.ico";

    private readonly Forms.NotifyIcon _notify;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _openItem;
    private readonly Forms.ToolStripMenuItem _exitItem;

    private MemoryStream? _iconStream;
    private Drawing.Icon? _icon;
    private bool _hintShown;
    private bool _disposed;

    /// <summary>双击/左键点图标，或菜单「打开」。</summary>
    public event EventHandler? OpenRequested;

    /// <summary>菜单「退出程序」。</summary>
    public event EventHandler? ExitRequested;

    public TrayIconService()
    {
        _openItem = new Forms.ToolStripMenuItem();
        _exitItem = new Forms.ToolStripMenuItem();
        _openItem.Click += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _exitItem.Click += (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty);

        _menu = new Forms.ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = false,
            DropShadowEnabled = false,
        };
        _menu.Items.Add(_openItem);
        _menu.Items.Add(new Forms.ToolStripSeparator());
        _menu.Items.Add(_exitItem);

        _notify = new Forms.NotifyIcon
        {
            ContextMenuStrip = _menu,
            Visible = false,
        };

        _icon = LoadAppIcon();
        _notify.Icon = _icon;
        _notify.DoubleClick += (_, _) => OpenRequested?.Invoke(this, EventArgs.Empty);
        _notify.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        RefreshTexts();
        ApplyTheme();
    }

    public bool IsVisible => _notify.Visible;

    public void Show() => _notify.Visible = true;

    public void Hide() => _notify.Visible = false;

    /// <summary>首次隐藏到托盘时提示一次：否则用户会以为程序被关掉了。</summary>
    public void ShowMinimizedHint()
    {
        if (_hintShown || _disposed)
        {
            return;
        }

        _hintShown = true;
        _notify.ShowBalloonTip(
            3000,
            Truncate(App.Loc["app.title"]),
            App.Loc["tray.minimizedTip"],
            Forms.ToolTipIcon.None);
    }

    /// <summary>语言切换后刷新托盘提示与菜单文字。</summary>
    public void RefreshTexts()
    {
        _notify.Text = Truncate(App.Loc["app.title"]);
        _openItem.Text = App.Loc["tray.open"];
        _exitItem.Text = App.Loc["tray.exit"];
        _menu.Refresh();
    }

    /// <summary>换肤后重排菜单配色（菜单是 WinForms 绘制，不会自动跟随 WPF 资源）。</summary>
    public void ApplyTheme()
    {
        var scheme = new MenuScheme(
            Background: FromResource("BgRaised", Drawing.Color.FromArgb(44, 49, 56)),
            Hover: FromResource("BgHover", Drawing.Color.FromArgb(61, 68, 77)),
            Text: FromResource("FgPrimary", Drawing.Color.FromArgb(228, 231, 234)),
            Disabled: FromResource("FgMuted", Drawing.Color.FromArgb(122, 130, 140)),
            Border: FromResource("BorderDefault", Drawing.Color.FromArgb(61, 68, 77)));

        _menu.BackColor = scheme.Background;
        _menu.ForeColor = scheme.Text;
        foreach (Forms.ToolStripItem item in _menu.Items)
        {
            item.ForeColor = scheme.Text;
        }

        _menu.Renderer = new ThemedMenuRenderer(scheme);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notify.Visible = false;
        _notify.Dispose();
        _menu.Dispose();
        _icon?.Dispose();
        _iconStream?.Dispose();
    }

    /// <summary>从程序资源里取同一个 ico，保证托盘/窗口/EXE 三处图标一致。</summary>
    private Drawing.Icon LoadAppIcon()
    {
        try
        {
            var resource = System.Windows.Application.GetResourceStream(new Uri(IconUri, UriKind.Absolute));
            if (resource is null)
            {
                return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
            }

            // Icon 会保留流引用，必须把 MemoryStream 留到 Dispose。
            _iconStream = new MemoryStream();
            using (var source = resource.Stream)
            {
                source.CopyTo(_iconStream);
            }

            _iconStream.Position = 0;
            return new Drawing.Icon(_iconStream, Forms.SystemInformation.SmallIconSize);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UriFormatException)
        {
            // 图标缺失不该让程序起不来，退到系统图标。
            return (Drawing.Icon)Drawing.SystemIcons.Application.Clone();
        }
    }

    private static Drawing.Color FromResource(string key, Drawing.Color fallback)
    {
        if (System.Windows.Application.Current?.TryFindResource(key) is System.Windows.Media.SolidColorBrush brush)
        {
            var color = brush.Color;
            return Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
        }

        return fallback;
    }

    /// <summary>NotifyIcon.Text 上限 63 字符，超出会被截断或抛异常。</summary>
    private static string Truncate(string text) =>
        text.Length <= 63 ? text : text[..63];

    private readonly record struct MenuScheme(
        Drawing.Color Background,
        Drawing.Color Hover,
        Drawing.Color Text,
        Drawing.Color Disabled,
        Drawing.Color Border);

    /// <summary>去掉系统主题的浅色 chrome：自绘背景、hover、分隔线。</summary>
    private sealed class ThemedMenuRenderer : Forms.ToolStripRenderer
    {
        private readonly MenuScheme _scheme;

        public ThemedMenuRenderer(MenuScheme scheme) => _scheme = scheme;

        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e)
        {
            using var brush = new Drawing.SolidBrush(_scheme.Background);
            e.Graphics.FillRectangle(brush, e.ToolStrip.ClientRectangle);
        }

        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e)
        {
            using var pen = new Drawing.Pen(_scheme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
            {
                return;
            }

            using var brush = new Drawing.SolidBrush(_scheme.Hover);
            e.Graphics.FillRectangle(brush, new Drawing.Rectangle(1, 1, e.Item.Width - 2, e.Item.Height - 2));
        }

        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? _scheme.Text : _scheme.Disabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
        {
            var y = e.Item.Height / 2;
            using var pen = new Drawing.Pen(_scheme.Border);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 10, y);
        }
    }
}
