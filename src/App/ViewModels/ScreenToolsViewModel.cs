using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Tools;

namespace MouseAutomator.App.ViewModels;

/// <summary>
/// 屏幕工具：坐标不实时跳动。
/// 仅当按下并按住按钮期间才跟随鼠标更新；松开后定格为松开点。
/// </summary>
public sealed class ScreenToolsViewModel : ViewModelBase, IDisposable
{
    private readonly Func<ScreenPoint> _cursor;
    private readonly System.Windows.Threading.DispatcherTimer _timer;
    private string _coordinateText = "—";
    private string _colorText = "—";
    private string _windowText = "—";
    private bool _isPressing;
    private ScreenPoint _lastPicked;
    private bool _hasPicked;

    public string CoordinateText
    {
        get => _coordinateText;
        private set => SetProperty(ref _coordinateText, value);
    }

    public string ColorText
    {
        get => _colorText;
        private set => SetProperty(ref _colorText, value);
    }

    public string WindowText
    {
        get => _windowText;
        private set => SetProperty(ref _windowText, value);
    }

    /// <summary>是否按住中（界面据此切换十字光标并允许刷新坐标）。</summary>
    public bool IsPressing
    {
        get => _isPressing;
        private set => SetProperty(ref _isPressing, value);
    }

    public event EventHandler<ScreenPoint>? CoordinatePicked;

    /// <param name="cursorProvider">光标位置来源，默认取系统光标；测试可注入固定值。</param>
    public ScreenToolsViewModel(Func<ScreenPoint>? cursorProvider = null)
    {
        _cursor = cursorProvider ?? ScreenTools.GetCursorPosition;

        // 按住期间低频兜底刷新，避免鼠标移动事件被节流时坐标不跟手。
        _timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(60),
        };
        _timer.Tick += (_, _) => RefreshWhilePressing();
        _timer.Start();
    }

    /// <summary>按下按钮：进入按住态，并立即显示当前光标位置。</summary>
    public void BeginPress()
    {
        IsPressing = true;
        RefreshWhilePressing();
    }

    /// <summary>按住期间调用：只有按住时才更新，空闲调用无效果。</summary>
    public void UpdatePreview() => RefreshWhilePressing();

    /// <summary>按住期间刷新坐标；非按住态直接返回，保证空闲时数值冻结。</summary>
    private void RefreshWhilePressing()
    {
        if (!IsPressing)
        {
            return;
        }

        try
        {
            var p = _cursor();
            CoordinateText = $"{p.X}, {p.Y}";
        }
        catch (InvalidOperationException)
        {
            // 辅助功能失败不影响主流程。
        }
    }

    /// <summary>中止按住（如捕获被系统夺走），不改变已显示的坐标。</summary>
    public void CancelPress() => IsPressing = false;

    /// <summary>
    /// 松开按钮：定格为松开时刻的位置。
    /// 取光标可能失败（锁屏、服务会话），此时保留上一次位置，不向上抛异常。
    /// </summary>
    public ScreenPoint EndPressAndCapture()
    {
        IsPressing = false;

        ScreenPoint point;
        try
        {
            point = _cursor();
        }
        catch (InvalidOperationException)
        {
            return _lastPicked;
        }

        _lastPicked = point;
        _hasPicked = true;
        CoordinateText = $"{point.X}, {point.Y}";
        return point;
    }

    /// <summary>松开后采集颜色（基于松开点）。</summary>
    public void CaptureColorAt(ScreenPoint point)
    {
        try
        {
            var color = ScreenTools.GetPixelColor(point);
            ColorText = $"#{color:X6}";
        }
        catch (InvalidOperationException ex)
        {
            ColorText = ex.Message;
        }
    }

    /// <summary>松开后采集窗口矩形（基于松开点）。</summary>
    public void CaptureWindowAt(ScreenPoint point)
    {
        try
        {
            var info = ScreenTools.GetWindowAt(point);
            WindowText = $"{info.Title} [{info.X},{info.Y} {info.Width}x{info.Height}]";
        }
        catch (InvalidOperationException ex)
        {
            WindowText = ex.Message;
        }
    }

    /// <summary>把最近一次采集的坐标推送给编辑器。</summary>
    public void PushPicked()
    {
        if (!_hasPicked)
        {
            return;
        }

        CoordinatePicked?.Invoke(this, _lastPicked);
    }

    public void Dispose() => _timer.Stop();
}
