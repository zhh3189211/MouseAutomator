using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using MouseAutomator.App.Services;
using MouseAutomator.App.ViewModels;
using MouseAutomator.App.Views;
using MouseAutomator.Core.Execution;
using MouseAutomator.Platform.Windows.Hotkeys;
using MouseAutomator.Platform.Windows.Input;

namespace MouseAutomator.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _main;
    private readonly ScreenToolsViewModel _tools;
    private readonly SettingsViewModel _settings;
    private readonly ScriptLibraryViewModel _scripts;
    private readonly TimelineViewModel _timeline;

    private readonly TrayIconService _tray;

    /// <summary>真正退出时置位：绕过关闭确认，避免「退出」被自己的拦截再问一次。</summary>
    private bool _allowClose;

    /// <summary>隐藏/还原时会改 WindowState，期间屏蔽状态变化回调，避免递归。</summary>
    private bool _suppressStateChange;

    /// <summary>自检截图会直接切皮肤，期间屏蔽下拉同步，避免反写 config.json。</summary>
    private bool _suppressSettingsSync;

    /// <summary>挂单实例唤醒消息的窗口源句柄。</summary>
    private System.Windows.Interop.HwndSource? _hwndSource;

    public MainWindow()
    {
        InitializeComponent();

        // 托盘图标：最小化/关闭到托盘后的唯一入口，必须比窗口活得久一点。
        _tray = new TrayIconService();
        _tray.OpenRequested += (_, _) => RestoreFromTray();
        _tray.ExitRequested += (_, _) => ExitApplication();

        StateChanged += OnWindowStateChanged;
        Closing += OnWindowClosing;

        _main = new MainViewModel();
        _tools = new ScreenToolsViewModel();
        _settings = new SettingsViewModel(App.Theme, App.Loc, _main.DescribeHotkey, _main.RegisterHotkey, App.Settings);
        _scripts = new ScriptLibraryViewModel(script => _main.ReplaceScript(script), _main.BuildScript);
        _timeline = new TimelineViewModel(_main);
        _timeline.ModelChanged += (_, _) => RenderTimeline();

        // 恢复上次的窗口尺寸（只恢复尺寸、不恢复位置：多显示器变动时不会开到屏幕外）。
        Width = Math.Clamp(App.Config.WindowWidth, MinWidth, 4000);
        Height = Math.Clamp(App.Config.WindowHeight, MinHeight, 3000);

        // 增删改后的重算由 TimelineViewModel 自身监听（集合 + 动作属性）负责，
        // 这里不再重复订阅，避免每次编辑触发两次重绘。

        // 取点热键/按钮触发后，等待下一次鼠标点击写入坐标。
        _main.PickCoordinateRequested += (_, _) => BeginCoordinateCapture();

        DataContext = _main;

        RebuildKindOptions();
        AddKindCombo.SelectedIndex = 0;
        LanguageCombo.ItemsSource = _settings.Languages;
        LanguageCombo.SelectedItem = _settings.SelectedLanguage;
        RebuildThemeOptions();

        _tools.CoordinatePicked += (_, point) => _main.ApplyPickedCoordinate(point);

        App.Theme.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(App.Theme.Backdrop))
            {
                BackdropBrush.ImageSource = App.Theme.Backdrop.ImageSource;

                // 换肤后时间轴是手工绘制的元素，不会自动跟随资源变化，必须重绘一次。
                RenderTimeline();

                // 托盘右键菜单是 WinForms 绘制，同样不会自动跟随 WPF 资源。
                _tray.ApplyTheme();
            }
        };
        BackdropBrush.ImageSource = App.Theme.Backdrop.ImageSource;

        RenderTimeline();
        Loaded += (_, _) => RenderTimeline(); // ActualWidth 就绪后重绘刻度轴

        // 时间轴可视宽度变化（窗口缩放/滚动条出现）后重算轴线长度。
        // 走 Rebuild 而不是直接重绘：拖拽期间 Rebuild 会被挂起，避免销毁正在拖的元素。
        TimelineScroll.SizeChanged += (_, _) => _timeline.Rebuild();

        BuildScriptsTab();
        BuildHotkeysTab();
        BuildToolsTab();

        // 热键捕获需要整窗预听，只挂一次；不能放在 BuildHotkeysTab 里（重建会重复订阅）。
        PreviewKeyDown += HotkeyCapture_PreviewKeyDown;

        Closed += (_, _) =>
        {
            SaveWindowSize();

            _tray.Dispose();
            _pickSource?.Dispose();
            _main.Dispose();
            _tools.Dispose();
            _timeline.Dispose();
        };
    }

    /// <summary>
    /// 最小化即收进托盘：任务栏不留按钮，热键/录制继续在后台运行。
    /// </summary>
    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (_suppressStateChange || WindowState != WindowState.Minimized)
        {
            return;
        }

        HideToTray(showHint: true);
    }

    private void HideToTray(bool showHint)
    {
        _suppressStateChange = true;
        try
        {
            Hide();
            _tray.Show();

            if (showHint)
            {
                _tray.ShowMinimizedHint();
            }
        }
        finally
        {
            _suppressStateChange = false;
        }
    }

    private void RestoreFromTray()
    {
        BringToFront();
        _tray.Hide();
    }

    /// <summary>
    /// 把窗口拉到前台。托盘还原、以及「第二次启动程序」的唤醒消息都走这里：
    /// 窗口被别的程序压住时，仅 Activate 常常拿不到焦点，需要短暂置顶。
    /// </summary>
    private void BringToFront()
    {
        _suppressStateChange = true;
        try
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }
        finally
        {
            _suppressStateChange = false;
        }
    }

    /// <summary>
    /// 监听「第二次启动」的唤醒消息。消息是广播的，隐藏的窗口同样能收到，
    /// 所以缩在托盘里时再双击 exe 也能把窗口叫回来。
    /// </summary>
    private IntPtr OnSingleInstanceMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == SingleInstance.RestoreMessage)
        {
            RestoreFromTray();
            handled = true;
        }

        return IntPtr.Zero;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        _hwndSource = System.Windows.Interop.HwndSource.FromHwnd(
            new System.Windows.Interop.WindowInteropHelper(this).Handle);
        _hwndSource?.AddHook(OnSingleInstanceMessage);
    }

    /// <summary>本次运行内记住的关闭选择（不落盘，重启后回到 Ask）。</summary>
    private CloseDecision _sessionCloseChoice = CloseDecision.Ask;

    /// <summary>
    /// 点关闭按钮：询问 / 直接退出 / 收进托盘。
    /// 勾选「不再询问」只在本次运行内生效，重启后仍会弹框。
    /// </summary>
    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;

        // 只在本进程内记住：重启后一律重新询问（用户要求不要跨重启记住）。
        var decision = _sessionCloseChoice;
        if (decision == CloseDecision.Exit)
        {
            ExitFromClosing(e);
            return;
        }

        if (decision == CloseDecision.Tray)
        {
            HideToTray(showHint: false);
            return;
        }

        var dialog = new CloseChoiceDialog { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            return; // 取消：继续留在界面里
        }

        if (dialog.Remember)
        {
            // 仅本次运行有效，不写 config.json：重启后还会再次询问。
            _sessionCloseChoice = dialog.Choice;
        }

        if (dialog.Choice == CloseDecision.Exit)
        {
            ExitFromClosing(e);
        }
        else
        {
            HideToTray(showHint: false);
        }
    }

    /// <summary>
    /// 在 Closing 事件内部想退出，只能「放行这次关闭」（e.Cancel = false），
    /// 不能再调 Close()：WPF 会抛 InvalidOperationException（窗口正在关闭中）。
    /// </summary>
    private void ExitFromClosing(CancelEventArgs e)
    {
        _allowClose = true;
        _tray.Dispose();
        e.Cancel = false;
    }

    /// <summary>真正退出：先撤托盘图标，避免进程结束后残留一个点不动的图标。</summary>
    private void ExitApplication()
    {
        _allowClose = true;
        _tray.Dispose();
        Close();
    }

    /// <summary>关窗时记录尺寸：最大化时取还原尺寸，避免下次启动就铺满整个屏幕。</summary>
    private void SaveWindowSize()
    {
        var bounds = WindowState == WindowState.Normal
            ? new Rect(Left, Top, ActualWidth, ActualHeight)
            : RestoreBounds;

        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        App.Config.WindowWidth = (int)Math.Round(bounds.Width);
        App.Config.WindowHeight = (int)Math.Round(bounds.Height);
        App.Settings.Save(App.Config);
    }

    private void RenderTimeline()
    {
        TimelineHost.Children.Clear();
        TimelineTotalText.Text = _timeline.TotalText;
        TimelineEmptyHint.Visibility = _timeline.Blocks.Count == 0
            ? Visibility.Visible : Visibility.Collapsed;

        // 内容宽度决定滚动条是否出现：按最后一块的右边界算（见 ContentWidth 的注释）。
        var contentWidth = TimelineViewModel.ContentWidth(
            _timeline.Blocks, _timeline.TotalMs, _timeline.PxPerMs);
        TimelineHost.MinWidth = contentWidth;

        var canvas = new Canvas { Background = System.Windows.Media.Brushes.Transparent };
        var y = 18.0;
        const double blockHeight = 46;

        // 刻度文字之间的最小水平间距，小于它就跳过该刻度。
        const double TickSpacing = 36;
        var lastTickX = double.NegativeInfinity;

        // 轴线要覆盖「内容宽度」和「可视宽度」中较大的那个，
        // 否则窗口比内容宽时轴线只画到内容末尾，看起来断开。
        var viewport = TimelineScroll.ViewportWidth > 0
            ? TimelineScroll.ViewportWidth
            : TimelineScroll.ActualWidth;
        var axisWidth = Math.Max(contentWidth, viewport);

        // 时间刻度轴线
        // 时间轴元素全部用 SetResourceReference 动态取色，
        // FindResource 是取值快照，换肤后不会更新，会残留旧配色。
        var axis = new System.Windows.Shapes.Line
        {
            X1 = 8, X2 = Math.Max(8, axisWidth - 8),
            Y1 = y + blockHeight + 10, Y2 = y + blockHeight + 10,
            StrokeThickness = 1,
        };
        axis.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "BorderDefault");
        canvas.Children.Add(axis);

        foreach (var block in _timeline.Blocks)
        {
            var border = new Border
            {
                BorderThickness = block.IsSelected ? new Thickness(2) : new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Width = block.Width,
                Height = blockHeight,
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = $"{block.Label}  {block.ExecutionStartMs:F0}–{block.ExecutionStartMs + block.DurationMs:F0} ms",
                Tag = block,
            };
            border.SetResourceReference(Border.BackgroundProperty, block.ColorKey);
            border.SetResourceReference(
                Border.BorderBrushProperty,
                block.IsSelected ? "FgPrimary" : "BorderSubtle");

            var label = new TextBlock
            {
                Text = block.Label,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3),
                IsHitTestVisible = false,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "FgOnAccent");
            border.Child = label;

            AttachTimelineDrag(border, block);
            Canvas.SetLeft(border, 8 + block.Left);
            Canvas.SetTop(border, y);
            canvas.Children.Add(border);

            // 刻度文字按最小间距抽稀，避免窄块并排时「0.1s0.2s0.3s」糊成一团。
            var tickX = 8 + block.Left;
            if (tickX >= lastTickX + TickSpacing)
            {
                lastTickX = tickX;

                var tick = new TextBlock
                {
                    Text = $"{block.ExecutionStartMs / 1000.0:F1}s",
                    FontSize = 10,
                    IsHitTestVisible = false,
                };
                tick.SetResourceReference(TextBlock.ForegroundProperty, "FgMuted");
                Canvas.SetLeft(tick, tickX);
                Canvas.SetTop(tick, y + blockHeight + 12);
                canvas.Children.Add(tick);
            }
        }

        TimelineHost.Children.Clear();
        TimelineHost.Children.Add(canvas);
    }

    /// <summary>边缘热区宽度：落在左右 8px 内分别是「拖左沿」「拖右沿」，其余为整块平移。</summary>
    private const double EdgeGrip = 8.0;

    /// <summary>拖拽自动滚动的触发区宽度与单次最大步长（像素）。</summary>
    private const double DragScrollZone = 28.0;
    private const double DragScrollStep = 24.0;

    /// <summary>
    /// 拖拽块靠近时间轴可视区左右边缘时自动横向滚动。
    /// 返回本次实际滚动的像素（正数=向右），供调用方补偿拖拽基线。
    /// </summary>
    private double AutoScrollWhileDragging(Point viewportPoint)
    {
        var width = TimelineScroll.ViewportWidth;
        if (width <= 0)
        {
            return 0;
        }

        double step = 0;
        if (viewportPoint.X > width - DragScrollZone)
        {
            step = Math.Min(DragScrollStep, viewportPoint.X - (width - DragScrollZone) + 4);
        }
        else if (viewportPoint.X < DragScrollZone)
        {
            step = -Math.Min(DragScrollStep, DragScrollZone - viewportPoint.X + 4);
        }

        if (step == 0)
        {
            return 0;
        }

        var before = TimelineScroll.HorizontalOffset;
        TimelineScroll.ScrollToHorizontalOffset(before + step);
        return TimelineScroll.HorizontalOffset - before;
    }

    /// <summary>
    /// 给时间轴块挂上拖拽：整块平移 / 拖左沿 / 拖右沿。
    /// 按下时判定手法并记录基线，移动中按累计像素增量驱动模型，
    /// 同时就地更新视觉（不重建，重建会销毁正在拖拽的元素）；松开后统一重建。
    /// </summary>
    private void AttachTimelineDrag(FrameworkElement element, TimelineBlock block)
    {
        var mode = TimelineDragMode.Move;
        var startX = 0.0;
        var appliedMs = 0;
        var dragging = false;

        // 拖拽期间保持不变的基线，用于从模型绝对值换算视觉位置。
        var baseDelay = block.Action.DelayBeforeMs;
        var baseLeft = block.Left;
        var baseWidth = block.Width;

        // 空闲时只切换光标形状，提示可拖拽方向。
        element.MouseMove += (_, e) =>
        {
            if (dragging)
            {
                return;
            }

            var pos = e.GetPosition(element);
            element.Cursor = pos.X <= EdgeGrip || pos.X >= element.ActualWidth - EdgeGrip
                ? System.Windows.Input.Cursors.SizeWE
                : System.Windows.Input.Cursors.SizeAll;
        };

        element.MouseLeftButtonDown += (_, e) =>
        {
            var pos = e.GetPosition(element);
            mode = pos.X <= EdgeGrip
                ? TimelineDragMode.ResizeStart
                : pos.X >= element.ActualWidth - EdgeGrip
                    ? TimelineDragMode.ResizeEnd
                    : TimelineDragMode.Move;

            startX = e.GetPosition(TimelineHost).X;
            appliedMs = 0;
            dragging = true;

            // 先挂起重绘再选中，否则 Select 触发的重绘会当场销毁本元素。
            _timeline.BeginDrag();
            _timeline.Select(block);
            element.CaptureMouse();
            e.Handled = true;
        };

        element.MouseMove += (_, e) =>
        {
            if (!dragging)
            {
                return;
            }

            // 先取内容坐标（未滚动基准），再判边缘自动滚动，最后按滚动量补偿基准，
            // 否则滚动一次会把整块往回带。
            var posX = e.GetPosition(TimelineHost).X;
            var scrolled = AutoScrollWhileDragging(e.GetPosition(TimelineScroll));
            startX -= scrolled;

            var totalMs = _timeline.PxToMs(posX - startX);
            var delta = totalMs - appliedMs;
            if (delta == 0)
            {
                return;
            }

            if (_timeline.ApplyDrag(block, mode, delta))
            {
                appliedMs = totalMs;
                UpdateBlockVisual(element, block, mode, baseDelay, baseLeft, baseWidth);
            }

            e.Handled = true;
        };

        element.MouseLeftButtonUp += (_, e) =>
        {
            if (!dragging)
            {
                _timeline.Select(block);
                return;
            }

            dragging = false;
            element.ReleaseMouseCapture();
            e.Handled = true;

            // 松手后解除挂起并统一重建，恢复正确的累计布局与刻度。
            _timeline.EndDrag();
            _timeline.Select(block);
            _timeline.Rebuild();
        };

        element.LostMouseCapture += (_, _) =>
        {
            if (dragging)
            {
                dragging = false;
                _timeline.EndDrag();
                _timeline.Rebuild();
            }
        };
    }

    /// <summary>
    /// 拖拽中的就地视觉更新：只动当前块，不重建时间轴。
    /// 位置由「相对基线的延时差」换算，宽度由「当前时长」换算。
    /// </summary>
    private void UpdateBlockVisual(
        FrameworkElement element,
        TimelineBlock block,
        TimelineDragMode mode,
        int baseDelay,
        double baseLeft,
        double baseWidth)
    {
        // 块的 Left 已按「执行开始时刻」定位，而执行开始时刻 = 槽位起点 + 延时，
        // 因此延时的变化量就是块左边界的变化量，方向天然一致。

        var pxPerMs = _timeline.PxPerMs;
        const double minWidth = 26;

        var delayShiftPx = (block.Action.DelayBeforeMs - baseDelay) * pxPerMs;
        var durationPx = Math.Max(minWidth, block.Action.GetDurationMs() * pxPerMs);

        switch (mode)
        {
            case TimelineDragMode.Move:
                // 整块平移：宽度不变，仅左边位置随延时移动。
                element.Width = baseWidth;
                Canvas.SetLeft(element, 8 + baseLeft + delayShiftPx);
                break;

            case TimelineDragMode.ResizeStart:
                // 左沿：右端固定 → 左边随延时移动，宽度反向变化。
                Canvas.SetLeft(element, 8 + baseLeft + delayShiftPx);
                element.Width = Math.Max(minWidth, baseWidth - delayShiftPx);
                break;

            case TimelineDragMode.ResizeEnd:
                // 右沿：左端固定，只改宽度。
                Canvas.SetLeft(element, 8 + baseLeft);
                element.Width = durationPx;
                break;
        }
    }

    /// <summary>
    /// 应用内自检截图：用 RenderTargetBitmap 直接渲染当前视觉树。
    /// 外部 PrintWindow 对 WPF（DirectX 合成）会返回旧帧，本方法绕开该问题，用于核对主题是否真的生效。
    /// </summary>
    public void RunSelfCheckShot(string outputPath, string tab, string? language = null, int extraActions = 0, int windowWidth = 0)
    {
        // 指定宽度时先改窗口尺寸，用于验证窄窗口下顶部工具栏是否仍完整可见。
        if (windowWidth > 0)
        {
            Width = windowWidth;
        }

        // 指定语言时先切换并重建动态页签，用于核对英文界面。
        if (!string.IsNullOrWhiteSpace(language) && App.Loc.SupportedCultures.Contains(language))
        {
            App.Loc.CurrentCulture = language;
            RebuildLocalizedTabs();

            // 让顶部语言下拉也同步显示，否则自检截图里界面是英文、下拉还写着 zh-CN，容易被误判为 bug。
            if (_settings.Languages.Contains(language))
            {
                LanguageCombo.SelectedItem = language;
            }

            try
            {
                Language = System.Windows.Markup.XmlLanguage.GetLanguage(language);
            }
            catch (ArgumentException)
            {
                // 忽略非法区域码。
            }
        }

        // 截图前 App 已经直接切换了皮肤，但下拉还停在上次配置值，会让人误判皮肤。
        // 这里只同步显示，不写回配置。
        _suppressSettingsSync = true;
        try
        {
            var themeIndex = _settings.Themes.ToList().FindIndex(t => t.Id == App.Theme.CurrentId);
            if (themeIndex >= 0 && themeIndex < ThemeCombo.Items.Count)
            {
                ThemeCombo.SelectedIndex = themeIndex;
            }
        }
        finally
        {
            _suppressSettingsSync = false;
        }

        // 切到目标页并等布局完成，再渲染。
        var index = tab switch
        {
            "scripts" => 1,
            "hotkeys" => 2,
            "tools" => 3,
            _ => 0,
        };

        if (index < MainTabs.Items.Count)
        {
            MainTabs.SelectedIndex = index;
        }

        // 造两个动作，确保动作列表/编辑器/时间轴都有内容可看。
        _main.AddAction("Drag");
        _main.AddAction("Click");

        // 追加动作用于制造「时间轴内容超过可视宽度」的场景，验证横向滚动条。
        for (var i = 0; i < extraActions; i++)
        {
            _main.AddAction(i % 2 == 0 ? "Delay" : "Click");

            // 给每个追加动作加前置延时，把总时长撑到必然超出可视宽度。
            _main.Actions[^1].DelayBeforeMs = 300;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            UpdateLayout();

            var width = (int)Math.Max(1, ActualWidth);
            var height = (int)Math.Max(1, ActualHeight);

            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            bitmap.Render(this);

            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));

            using var stream = System.IO.File.Create(outputPath);
            encoder.Save(stream);

            // 附一份命中测试报告：定位"不跟随主题"的控件时，比肉眼猜更可靠。
            var hitReport = new System.Text.StringBuilder();
            foreach (var (px, py) in new[] { (400, 72), (516, 349), (200, 160), (900, 300) })
            {
                hitReport.AppendLine($"=== ({px},{py}) ===");
                var hit = System.Windows.Media.VisualTreeHelper.HitTest(this, new System.Windows.Point(px, py));
                var node = hit?.VisualHit;
                var depth = 0;
                while (node is not null && depth < 6)
                {
                    var name = node is FrameworkElement fe ? fe.Name : string.Empty;
                    var bg = node switch
                    {
                        System.Windows.Controls.Border b => b.BorderBrush?.ToString() ?? "null",
                        System.Windows.Controls.Control c => c.BorderBrush?.ToString() ?? "null",
                        _ => "-",
                    };
                    hitReport.AppendLine($"  {node.GetType().Name} name='{name}' border={bg}");
                    node = System.Windows.Media.VisualTreeHelper.GetParent(node);
                    depth++;
                }
            }

            System.IO.File.WriteAllText(outputPath + ".hit.txt", hitReport.ToString());

            // 时间轴滚动诊断：用数值证明「可滚」且「滚到底能露出最后一块」，
            // 比只看滚动条是否画出来更可靠。
            var lastBlock = _timeline.Blocks.LastOrDefault();
            var scrollReport = new System.Text.StringBuilder();
            scrollReport.AppendLine($"Viewport={TimelineScroll.ViewportWidth:F1}");
            scrollReport.AppendLine($"Extent={TimelineScroll.ExtentWidth:F1}");
            scrollReport.AppendLine($"Scrollable={TimelineScroll.ScrollableWidth:F1}");
            scrollReport.AppendLine($"Offset={TimelineScroll.HorizontalOffset:F1}");
            scrollReport.AppendLine(lastBlock is null
                ? "LastBlock=none"
                : $"LastBlockRight={8 + lastBlock.Left + lastBlock.Width:F1}");

            if (TimelineScroll.ScrollableWidth > 0)
            {
                // 再拍一张「滚到最右」的图，验证末端块确实可达。
                TimelineScroll.ScrollToRightEnd();
                UpdateLayout();

                var endBitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                endBitmap.Render(this);

                var endEncoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                endEncoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(endBitmap));
                using var endStream = System.IO.File.Create(outputPath + ".end.png");
                endEncoder.Save(endStream);

                scrollReport.AppendLine($"OffsetAfterScrollToEnd={TimelineScroll.HorizontalOffset:F1}");
            }

            System.IO.File.WriteAllText(outputPath + ".scroll.txt", scrollReport.ToString());

            // 渲染完成后自行退出，便于脚本化验证。
            Application.Current.Shutdown();
        }), System.Windows.Threading.DispatcherPriority.ContextIdle);
    }

    private WindowsEventSource? _pickSource;

    private void BeginCoordinateCapture()
    {
        // 用独立钩子监听一次左键点击，取到坐标后立即卸载，不干扰主事件源。
        _pickSource?.Dispose();
        _pickSource = new WindowsEventSource();
        void OnClick(object? sender, MouseAutomator.Core.Models.RawInputEvent raw)
        {
            if (raw.Kind != MouseAutomator.Core.Models.RawEventKind.MouseDown ||
                raw.Button != MouseAutomator.Core.Models.MouseButton.Left)
            {
                return;
            }

            _pickSource.InputOccurred -= OnClick;
            Dispatcher.Invoke(() => _main.CompletePickCoordinate(raw.Position));
            _pickSource.Dispose();
            _pickSource = null;
        }

        _pickSource.InputOccurred += OnClick;
        _pickSource.Start();
    }

    private void TimelineZoom_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_timeline is not null)
        {
            _timeline.Zoom = e.NewValue;
        }
    }

    private void TimelineRefresh_Click(object sender, RoutedEventArgs e) => _timeline.Rebuild();

    private void AddAction_Click(object sender, RoutedEventArgs e)
    {
        if (AddKindCombo.SelectedItem is LocalizedOption option)
        {
            _main.AddAction(option.Value);
        }
    }

    /// <summary>多选变化：以最后选中项作为编辑器当前动作。</summary>
    private void ActionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ActionList.SelectedItems.Count > 1)
        {
            // 多选时以最后一项驱动属性编辑器。
            var last = ActionList.SelectedItems[^1] as MouseAutomator.Core.Models.ActionBase;
            if (last is not null)
            {
                _main.SelectedAction = last;
            }
        }
    }

    /// <summary>Delete 键删除全部选中动作。</summary>
    private void ActionList_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Delete)
        {
            return;
        }

        e.Handled = true;
        RemoveSelectedActions();
    }

    /// <summary>删除按钮：支持多选批量删除，未选中则无操作。</summary>
    private void RemoveSelected_Click(object sender, RoutedEventArgs e) => RemoveSelectedActions();

    private void RemoveSelectedActions()
    {
        var targets = ActionList.SelectedItems
            .OfType<MouseAutomator.Core.Models.ActionBase>()
            .ToList();

        if (targets.Count == 0)
        {
            return;
        }

        if (targets.Count == 1)
        {
            _main.SelectedAction = targets[0];
            _main.RemoveAction();
        }
        else
        {
            _main.RemoveActions(targets);
        }

        _main.Status = string.Format(App.Loc["status.deleted"], targets.Count);
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageCombo.SelectedItem is string culture)
        {
            _settings.SelectedLanguage = culture;
        }

        // 这三页是 code-behind 动态生成的，切语言不会自动刷新，必须重建。
        RebuildLocalizedTabs();

        try
        {
            Language = System.Windows.Markup.XmlLanguage.GetLanguage(_settings.SelectedLanguage);
        }
        catch (ArgumentException)
        {
            // 非法区域码时忽略，界面仍按当前语言包显示。
        }
    }

    /// <summary>
    /// 语言切换后重建动态页签：脚本库 / 热键 / 屏幕工具的文案都是代码里生成的，
    /// 不重建就会一直停在旧语言。同时刷新热键行的功能名。
    /// </summary>
    private void RebuildLocalizedTabs()
    {
        RebuildKindOptions();
        RebuildThemeOptions();
        _settings.RebuildHotkeyRows();
        _main.RefreshUntitledScriptName();
        _tray.RefreshTexts();

        BuildScriptsTab();
        BuildHotkeysTab();
        BuildToolsTab();
    }

    /// <summary>按当前语言重建皮肤下拉项：中文语言显示中文名，其余显示英文名。</summary>
    private void RebuildThemeOptions()
    {
        var selectedId = _settings.SelectedTheme;
        var names = _settings.ThemeDisplayNames.ToList();

        ThemeCombo.ItemsSource = names;

        var index = _settings.Themes
            .Select((skin, i) => (skin, i))
            .FirstOrDefault(pair => pair.skin.Id == selectedId).i;

        ThemeCombo.SelectedIndex = index >= 0 && index < names.Count ? index : 0;
    }

    /// <summary>按当前语言重建「动作类型」下拉项：值仍是英文枚举名，显示为本地化文本。</summary>
    private void RebuildKindOptions()
    {
        var current = (AddKindCombo.SelectedItem as LocalizedOption)?.Value;

        var options = Enum.GetValues<MouseAutomator.Core.Models.ActionKind>()
            .Select(k => new LocalizedOption(k.ToString(), App.Loc[$"kind.{k.ToString().ToLowerInvariant()}"]))
            .ToList();

        AddKindCombo.ItemsSource = options;
        AddKindCombo.SelectedItem = options.FirstOrDefault(o => o.Value == current) ?? options.FirstOrDefault();
    }

    private void ThemeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSettingsSync)
        {
            return;
        }

        if (ThemeCombo.SelectedItem is string name)
        {
            // 下拉里显示的是「当前语言名」，不能直接拿中文 Name 比对。
            var skin = _settings.Themes.FirstOrDefault(t => _settings.DisplayNameOfSkin(t) == name);
            if (skin is not null) _settings.SelectedTheme = skin.Id;
        }
    }

    private Button MakeButton(string key, System.Windows.Input.ICommand command) => new()
    {
        Content = App.Loc[key],
        Command = command,
        Style = (Style)FindResource("SecondaryButton"),
        Margin = new Thickness(4),
    };

    private void BuildScriptsTab()
    {
        // 先清空再建：语言切换时会重跑本方法，不清空会叠加出多份内容。
        ScriptsPanel.Children.Clear();

        var root = new StackPanel { Margin = new Thickness(12) };
        root.Children.Add(new TextBlock
        {
            Text = App.Loc["scripts.hint"],
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 8),
        });

        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(MakeButton("script.new", new RelayCommand(_main.CreateNewScriptPublic)));
        buttons.Children.Add(MakeButton("script.save", new RelayCommand(_ => { _main.SyncFromScript(); _scripts.Save(_main.CurrentScript); })));
        buttons.Children.Add(MakeButton("script.export", _scripts.ExportCommand));
        buttons.Children.Add(MakeButton("script.import", _scripts.ImportCommand));
        buttons.Children.Add(MakeButton("actions.remove", new RelayCommand(_ => _scripts.DeleteSelected())));
        root.Children.Add(buttons);

        var list = new ListBox { Height = 340, Margin = new Thickness(0, 12, 0, 0) };
        list.ItemsSource = _scripts.ScriptFiles;
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItem is string name) _scripts.LoadScriptByName(name);
        };
        root.Children.Add(list);

        ScriptsPanel.Children.Add(root);
    }

    private void BuildHotkeysTab()
    {
        // 语言切换会重建：先清空，且不能重复挂 PreviewKeyDown。
        HotkeysPanel.Children.Clear();

        var root = new DockPanel { Margin = new Thickness(12) };

        var hint = new TextBlock
        {
            Text = App.Loc["hotkeys.hint"],
            FontSize = 13,
            Margin = new Thickness(0, 0, 0, 10),
        };
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(hint);

        // 表格配色一律走 SetResourceReference（动态），换肤时才能跟着变；
        // FindResource 是取值快照，换肤后不会更新，会留下白底。
        var grid = new DataGrid
        {
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            RowHeight = 34,
            BorderThickness = new Thickness(1),
        };

        grid.SetResourceReference(Control.BackgroundProperty, "BgSurface");
        grid.SetResourceReference(DataGrid.RowBackgroundProperty, "BgRaised");
        grid.SetResourceReference(DataGrid.AlternatingRowBackgroundProperty, "BgSubtle");
        grid.SetResourceReference(Control.BorderBrushProperty, "BorderSubtle");
        grid.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "BorderSubtle");
        grid.SetResourceReference(Control.ForegroundProperty, "FgPrimary");

        grid.Columns.Add(new DataGridTextColumn
        {
            Header = App.Loc["hotkey.action"],
            Binding = new System.Windows.Data.Binding(nameof(HotkeyRowViewModel.DisplayName)),
            Width = new DataGridLength(220),
        });

        // 组合键列用 XAML 里定义的模板（含 DynamicResource 配色）。
        grid.Columns.Add(new DataGridTemplateColumn
        {
            Header = App.Loc["hotkey.combo"],
            CellTemplate = (DataTemplate)FindResource("HotkeyComboCell"),
            Width = new DataGridLength(1, DataGridLengthUnitType.Star),
        });

        grid.ItemsSource = _settings.HotkeyRows;

        // 注意：AddHandler 的 sender 是 DataGrid 本身，不是被点的单元格。
        // 之前的实现在 sender.DataContext 上取行，永远拿不到 HotkeyRowViewModel，
        // 于是点击单元格毫无反应——这就是「热键改不了」的直接原因。
        // 另外必须 handledEventsToo=true：DataGrid 会先把鼠标事件标记为已处理。
        grid.AddHandler(
            System.Windows.UIElement.MouseLeftButtonUpEvent,
            new System.Windows.Input.MouseButtonEventHandler(HotkeyCell_Click),
            handledEventsToo: true);

        root.Children.Add(grid);
        HotkeysPanel.Children.Add(root);
    }

    /// <summary>点击组合键单元格：进入捕获态，等待下一次按键。</summary>
    private void HotkeyCell_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        // 从实际命中的元素往上找第一个带 HotkeyRowViewModel 的节点，
        // 而不是拿 sender（那是 DataGrid）。
        var row = FindRow(e.OriginalSource as DependencyObject);
        if (row is null)
        {
            return;
        }

        CancelAllHotkeyCapture();
        row.IsCapturing = true;
        HotkeyCaptureFocus();
        e.Handled = true;
    }

    /// <summary>向上遍历可视树，找 DataContext 为热键行的节点。</summary>
    public static HotkeyRowViewModel? FindRow(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is FrameworkElement { DataContext: HotkeyRowViewModel row })
            {
                return row;
            }

            node = node switch
            {
                System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                    => System.Windows.Media.VisualTreeHelper.GetParent(node),
                FrameworkContentElement content => content.Parent,
                _ => null,
            };
        }

        return null;
    }

    private void CancelAllHotkeyCapture()
    {
        foreach (var row in _settings.HotkeyRows)
        {
            if (row.IsCapturing)
            {
                _settings.CancelCapture(row);
            }
        }
    }

    /// <summary>捕获态下聚焦窗口，确保能收到 PreviewKeyDown。</summary>
    private void HotkeyCaptureFocus()
    {
        Focus();
        System.Windows.Input.Keyboard.Focus(this);
    }

    private void HotkeyCapture_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        var row = _settings.HotkeyRows.FirstOrDefault(r => r.IsCapturing);
        if (row is null)
        {
            return;
        }

        e.Handled = true;

        if (e.Key == System.Windows.Input.Key.Escape)
        {
            _settings.CancelCapture(row);
            return;
        }

        var key = e.Key == System.Windows.Input.Key.System
            ? (e.SystemKey == System.Windows.Input.Key.None ? System.Windows.Input.Key.None : e.SystemKey)
            : e.Key;

        // 只按下修饰键时继续等待主键。
        if (key is System.Windows.Input.Key.LeftCtrl or System.Windows.Input.Key.RightCtrl
            or System.Windows.Input.Key.LeftShift or System.Windows.Input.Key.RightShift
            or System.Windows.Input.Key.LeftAlt or System.Windows.Input.Key.RightAlt
            or System.Windows.Input.Key.None)
        {
            return;
        }

        var vk = System.Windows.Input.KeyInterop.VirtualKeyFromKey(key);
        var mainKey = KeyNames.FromVirtualKey(vk);
        if (HotkeyCombo.IsModifier(mainKey))
        {
            return;
        }

        var mods = System.Windows.Input.Keyboard.Modifiers;
        var binding = HotkeyCombo.Create(
            row.Action,
            mods.HasFlag(System.Windows.Input.ModifierKeys.Control),
            mods.HasFlag(System.Windows.Input.ModifierKeys.Shift),
            mods.HasFlag(System.Windows.Input.ModifierKeys.Alt),
            mainKey);

        _settings.ApplyCaptured(row, binding);
    }

#if DEBUG
    /// <summary>
    /// 托盘探针（仅 Debug）：真实走一遍「收进托盘 → 还原」，把每一步的窗口/图标状态写出来。
    /// 单测证明不了 NotifyIcon 真的挂上了托盘，只能靠运行时观察。
    /// </summary>
    public void RunTrayProbe(string outputPath)
    {
        var report = new System.Text.StringBuilder();
        report.AppendLine($"before.visibility={Visibility}");
        report.AppendLine($"before.windowState={WindowState}");
        report.AppendLine($"before.trayVisible={_tray.IsVisible}");

        HideToTray(showHint: true);

        var check = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        check.Tick += (_, _) =>
        {
            check.Stop();

            report.AppendLine($"hidden.visibility={Visibility}");
            report.AppendLine($"hidden.windowState={WindowState}");
            report.AppendLine($"hidden.trayVisible={_tray.IsVisible}");
            report.AppendLine($"hidden.isWindowVisible={IsVisible}");

            RestoreFromTray();

            var after = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            after.Tick += (_, _) =>
            {
                after.Stop();

                report.AppendLine($"restored.visibility={Visibility}");
                report.AppendLine($"restored.windowState={WindowState}");
                report.AppendLine($"restored.trayVisible={_tray.IsVisible}");
                report.AppendLine($"restored.isWindowVisible={IsVisible}");

                System.IO.File.WriteAllText(outputPath, report.ToString());
                Application.Current.Shutdown();
            };
            after.Start();
        };
        check.Start();
    }

    /// <summary>
    /// 关闭对话框自渲染（仅 Debug）：Popup/独立窗口拍不到，但可以把窗口内容
    /// 单独 Measure/Arrange 后用 RenderTargetBitmap 渲染，用于核对版式与配色。
    /// </summary>
    public void RunDialogShot(string outputPath, bool showChecked = false)
    {
        var dialog = new CloseChoiceDialog();
        dialog.RememberBox.IsChecked = showChecked;

        // Margin 是父容器负责的：直接 Arrange 内容根会把 18px 外边距吃掉，
        // 于是按钮贴到画布边缘、看起来像被裁掉。这里套一层宿主，让布局和真实显示一致。
        var host = new System.Windows.Controls.Grid
        {
            Width = dialog.Width,
            Background = System.Windows.Media.Brushes.Transparent,

            // 内容脱离窗口后，隐式样式（Window.Resources 里的 CheckBox 等）会查不到，
            // 渲染出来就成了系统默认外观。把对话框的资源字典转挂到宿主上再测。
            Resources = dialog.Resources,
        };

        // 内容已经挂在窗口上，必须先从窗口摘下来才能转挂到宿主。
        var content = (UIElement)dialog.Content;
        dialog.Content = null;
        host.Children.Add(content);

        host.Measure(new Size(dialog.Width, 800));
        host.Arrange(new Rect(0, 0, dialog.Width, host.DesiredSize.Height));
        host.UpdateLayout();

        var width = (int)Math.Ceiling(dialog.Width);
        var height = (int)Math.Ceiling(host.ActualHeight);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(
            width, height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(host);

        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));

        using (var stream = System.IO.File.Create(outputPath))
        {
            encoder.Save(stream);
        }

        dialog.Close();
        Application.Current.Shutdown();
    }

    /// <summary>
    /// 全局热键端到端探针（仅 Debug）：用 SendInput 真实按键，
    /// 验证「低级键盘钩子 → HotkeyManager → 命令」整条链路，
    /// 单元测试只能证明映射逻辑，证明不了钩子真的收到了键。
    /// </summary>
    public void RunHotkeyProbe(string outputPath, string[] combo)
    {
        if (combo.Length == 0)
        {
            System.IO.File.WriteAllText(outputPath, "combo=empty\ntriggered=False\n");
            Application.Current.Shutdown();
            return;
        }

        var sink = new MouseAutomator.Platform.Windows.Input.WindowsInputSink();
        var beforeStatus = _main.Status;
        var beforeCanPlay = _main.CanPlay;

        // 启动后 900ms 再按键：等钩子线程与消息循环就绪。
        var press = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
        press.Tick += (_, _) =>
        {
            press.Stop();

            string? sendError = null;
            try
            {
                foreach (var key in combo)
                {
                    sink.KeyDown(key);
                }

                for (var i = combo.Length - 1; i >= 0; i--)
                {
                    sink.KeyUp(combo[i]);
                }
            }
            catch (Exception ex)
            {
                // 受限会话里 SendInput 会返回 ERROR_ACCESS_DENIED（5），
                // 这不是产品问题，把原因写进报告便于区分。
                sendError = ex.Message;
            }

            var settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            settle.Tick += (_, _) =>
            {
                settle.Stop();

                var afterStatus = _main.Status;
                var afterCanPlay = _main.CanPlay;
                var picking = _main.IsPickingCoordinate;

                var report = new System.Text.StringBuilder();
                report.AppendLine($"combo={string.Join("+", combo)}");
                report.AppendLine($"statusBefore={beforeStatus}");
                report.AppendLine($"statusAfter={afterStatus}");
                report.AppendLine($"canPlayBefore={beforeCanPlay}");
                report.AppendLine($"canPlayAfter={afterCanPlay}");
                report.AppendLine($"picking={picking}");
                report.AppendLine($"sendError={sendError ?? "none"}");
                report.AppendLine($"triggered={beforeStatus != afterStatus || beforeCanPlay != afterCanPlay}");

                System.IO.File.WriteAllText(outputPath, report.ToString());

                // 收尾：结束取点态，别把钩子留成悬挂状态。
                if (picking)
                {
                    _main.CancelPickCoordinateCommand.Execute(null);
                }

                Application.Current.Shutdown();
            };
            settle.Start();
        };
        press.Start();
    }
#endif

    private void BuildToolsTab()
    {
        // 语言切换会重建：先清空避免叠加。
        ToolsPanel.Children.Clear();

        var root = new StackPanel { Margin = new Thickness(12) };
        root.Children.Add(new TextBlock
        {
            Text = App.Loc["tools.pageHint"],
            FontSize = 14,
            Margin = new Thickness(0, 0, 0, 8),
        });

        root.Children.Add(BuildToolRow(App.Loc["tools.row.coordinate"], nameof(ScreenToolsViewModel.CoordinateText), ToolKind.Coordinate));
        root.Children.Add(BuildToolRow(App.Loc["tools.row.color"], nameof(ScreenToolsViewModel.ColorText), ToolKind.Color));
        root.Children.Add(BuildToolRow(App.Loc["tools.row.window"], nameof(ScreenToolsViewModel.WindowText), ToolKind.Window));

        var apply = MakeButton("tools.apply", new RelayCommand(_ => _tools.PushPicked()));
        apply.Margin = new Thickness(4, 16, 4, 4);
        root.Children.Add(apply);

        root.Children.Add(new TextBlock
        {
            Text = App.Loc["tools.afterHint"],
            Margin = new Thickness(0, 4, 0, 0),
        });

        ToolsPanel.Children.Add(root);
    }

    private enum ToolKind
    {
        Coordinate,
        Color,
        Window,
    }

    private FrameworkElement BuildToolRow(string label, string valueProperty, ToolKind kind)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 6) };
        row.Children.Add(new TextBlock { Text = label, Width = 60 });

        var value = new TextBlock { Width = 340, VerticalAlignment = VerticalAlignment.Center };
        value.SetBinding(TextBlock.TextProperty,
            new System.Windows.Data.Binding(valueProperty) { Source = _tools });
        row.Children.Add(value);

        var labelKey = kind switch
        {
            ToolKind.Color => "tools.color",
            ToolKind.Window => "tools.window",
            _ => "tools.pick",
        };
        var button = MakeButton(labelKey, new RelayCommand(_ => { }));
        var buttonText = App.Loc[labelKey];

        // 按下 → 十字光标 + 持续预览；松开 → 采集松开点。
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            _tools.BeginPress();
            button.CaptureMouse();
            System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Cross;
        };
        button.PreviewMouseMove += (_, _) =>
        {
            if (_tools.IsPressing)
            {
                _tools.UpdatePreview();
            }
        };
        button.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!_tools.IsPressing)
            {
                return;
            }

            e.Handled = true;

            // 先定格坐标再释放捕获：释放会触发 LostMouseCapture，
            // 顺序反了会让兜底逻辑误判为异常中止。
            var point = _tools.EndPressAndCapture();
            System.Windows.Input.Mouse.OverrideCursor = null;
            button.ReleaseMouseCapture();

            switch (kind)
            {
                case ToolKind.Color:
                    _tools.CaptureColorAt(point);
                    break;
                case ToolKind.Window:
                    _tools.CaptureWindowAt(point);
                    break;
                default:
                    // 坐标已在 EndPressAndCapture 内更新显示。
                    break;
            }
        };

        // 捕获被系统夺走（切窗口等）：中止按住并复位光标，避免十字卡死或坐标继续跟手。
        button.LostMouseCapture += (_, _) =>
        {
            if (_tools.IsPressing)
            {
                _tools.CancelPress();
                System.Windows.Input.Mouse.OverrideCursor = null;
            }
        };

        row.Children.Add(button);
        button.ToolTip = buttonText;
        return row;
    }
}
