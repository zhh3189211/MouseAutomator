using System.Collections.ObjectModel;
using System.Collections.Specialized;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;

namespace MouseAutomator.App.ViewModels;

/// <summary>时间轴上的单个动作块：起始时刻、时长、显示宽度、语义色键。</summary>
public sealed class TimelineBlock : ViewModelBase
{
    public required ActionBase Action { get; init; }

    /// <summary>槽位起点（含延时的开始时刻），用于刻度文案。</summary>
    public double StartMs { get; init; }

    /// <summary>前置延时。</summary>
    public double DelayMs { get; init; }

    /// <summary>真实执行开始时刻 = StartMs + DelayMs。块的左边界按这个定位。</summary>
    public double ExecutionStartMs { get; init; }

    public double DurationMs { get; init; }
    public double Left { get; set; }
    public double Width { get; set; }
    public required string Label { get; init; }
    public required string ColorKey { get; init; }
    public bool IsSelected { get; set; }
}

/// <summary>
/// 可视化时间轴：把动作序列按累计时长排布成块。
/// 单一事实来源 = MainViewModel.Actions，本类只做推导，不存独立副本。
/// </summary>
public sealed class TimelineViewModel : IDisposable
{
    private readonly MainViewModel _main;
    private double _zoom = 1.0;
    private double _totalMs;

    /// <summary>
    /// 拖拽进行中时挂起重建设置。
    /// 拖拽会改 DelayBeforeMs → 触发 ActionsChanged → 重画会销毁正在拖的元素导致中断，
    /// 所以拖拽期间只改模型，松手后才真正重建。
    /// </summary>
    private bool _suspendRebuild;
    private bool _rebuildPending;

    public ObservableCollection<TimelineBlock> Blocks { get; } = [];

    public double Zoom
    {
        get => _zoom;
        set
        {
            if (value <= 0) return;
            _zoom = value;
            OnPropertyChanged();
            Rebuild();
        }
    }

    public double TotalMs
    {
        get => _totalMs;
        private set { _totalMs = value; OnPropertyChanged(); }
    }

    public string TotalText => $"{TotalMs / 1000.0:F2} s";

    public event EventHandler? ModelChanged;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public TimelineViewModel(MainViewModel main)
    {
        _main = main;
        _main.Actions.CollectionChanged += OnActionsChanged;

        // 动作自身的属性（时长/延时）变化也要驱动重算；
        // 否则「改时长后时间轴自动更新」完全依赖外部订阅，容易漏。
        foreach (var action in _main.Actions)
        {
            action.PropertyChanged += OnActionPropertyChanged;
        }

        _main.PropertyChanged += OnMainPropertyChanged;
        Rebuild();
    }

    private void OnActionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null)
        {
            foreach (ActionBase action in e.OldItems)
            {
                action.PropertyChanged -= OnActionPropertyChanged;
            }
        }

        if (e.NewItems is not null)
        {
            foreach (ActionBase action in e.NewItems)
            {
                action.PropertyChanged += OnActionPropertyChanged;
            }
        }

        Rebuild();
    }

    /// <summary>动作参数变化 → 重算时间轴（拖拽期间由挂起机制推迟）。</summary>
    private void OnActionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => Rebuild();

    private void OnMainPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedAction))
        {
            foreach (var block in Blocks)
            {
                block.IsSelected = ReferenceEquals(block.Action, _main.SelectedAction);
            }

            // 拖拽期间不能重绘：重绘会销毁正在拖拽的元素，导致鼠标捕获丢失、拖拽中断。
            if (_suspendRebuild)
            {
                return;
            }

            // 选中变化后通知 UI 重绘，否则时间轴高亮会滞后。
            ModelChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name!));

    public void Select(TimelineBlock block) => _main.SelectedAction = block.Action;

    /// <summary>当前缩放下的像素→毫秒换算比例。</summary>
    public double PxPerMs => 0.12 * _zoom;

    /// <summary>把像素位移换算成毫秒增量，供拖拽使用。</summary>
    public int PxToMs(double pixels) => (int)Math.Round(pixels / PxPerMs);

    /// <summary>时间轴左边留白（块从 8px 处画起）。</summary>
    public const double ContentLeftPad = 8;

    /// <summary>末端余量：给最后一块的刻度文字留位置，避免文字被裁。</summary>
    public const double ContentTailPad = 48;

    /// <summary>
    /// 时间轴内容宽度（决定横向滚动条是否需要出现）。
    /// 必须按「最后一块的右边界」算，而不是只按总时长：
    /// 窄块有最小宽度（约 26px），多个窄块并排时视觉右边界会超出总时长对应的宽度，
    /// 只按时长算会导致最后一块被裁掉、却又不出现滚动条。
    /// </summary>
    public static double ContentWidth(IEnumerable<TimelineBlock> blocks, double totalMs, double pxPerMs)
    {
        var rightEdge = ContentLeftPad;
        foreach (var block in blocks)
        {
            rightEdge = Math.Max(rightEdge, ContentLeftPad + block.Left + block.Width);
        }

        var timeWidth = ContentLeftPad + (totalMs * pxPerMs);
        return Math.Max(rightEdge, timeWidth) + ContentTailPad;
    }

    /// <summary>
    /// 对某个块应用一次拖拽增量，但**不重建**时间轴。
    /// 拖拽过程中重建会销毁正在拖的元素，因此中途只改模型、由调用方就地更新视觉；
    /// 松开时再调用 <see cref="Rebuild"/> 统一归位。
    /// </summary>
    public bool ApplyDrag(TimelineBlock block, TimelineDragMode mode, int deltaMs)
        => TimelineEditing.Apply(block.Action, mode, deltaMs);

    /// <summary>进入拖拽：期间一切重建请求只登记，不执行。</summary>
    public void BeginDrag()
    {
        _suspendRebuild = true;
        _rebuildPending = false;
    }

    /// <summary>结束拖拽：若期间有积压的重建请求，此时补一次。</summary>
    public void EndDrag()
    {
        _suspendRebuild = false;
        if (_rebuildPending)
        {
            _rebuildPending = false;
            Rebuild();
        }
    }

    public void Rebuild()
    {
        // 拖拽期间重建会销毁正在拖拽的元素并丢失鼠标捕获，必须推迟。
        if (_suspendRebuild)
        {
            _rebuildPending = true;
            return;
        }

        Blocks.Clear();
        var pxPerMs = 0.12 * _zoom; // 1000ms 约 120px（zoom=1）
        const double minWidth = 26;

        // 时长与累计时刻由 Core 的纯函数推导，UI 层只负责映射成视觉块。
        foreach (var segment in TimelineMath.Build(_main.Actions))
        {
            var action = segment.Action;
            Blocks.Add(new TimelineBlock
            {
                Action = action,
                StartMs = segment.StartMs,
                DelayMs = segment.DelayMs,
                ExecutionStartMs = segment.ExecutionStartMs,
                DurationMs = segment.DurationMs,
                // 关键：块从「执行开始」画起，而不是槽位起点，否则延时那段会被吞掉，
                // 拖整块改延时时块自己不动、只推后面的块，表现就是反的。
                Left = segment.ExecutionStartMs * pxPerMs,
                Width = Math.Max(minWidth, segment.DurationMs * pxPerMs),
                Label = GetLabel(action),
                ColorKey = GetColorKey(action),
                IsSelected = ReferenceEquals(action, _main.SelectedAction),
            });
        }

        TotalMs = TimelineMath.TotalDuration(_main.Actions);
        OnPropertyChanged(nameof(TotalText));
        ModelChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>时间轴块文案跟随语言；按钮名也从语言包取，避免英文界面出现中文。</summary>
    private static string GetLabel(ActionBase action) => action switch
    {
        MoveAction => App.Text("timeline.label.move", "Move"),
        DragAction => App.Text("timeline.label.drag", "Drag"),
        ClickAction c => string.Format(
            App.Text("timeline.label.click", "Click {0}"),
            App.Text($"mouse.{c.Button.ToString().ToLowerInvariant()}", c.Button.ToString())),
        KeyAction k => string.Format(App.Text("timeline.label.key", "Key {0}"), k.KeyCode),
        WheelAction => App.Text("timeline.label.wheel", "Wheel"),
        DelayAction => App.Text("timeline.label.delay", "Delay"),
        _ => action.Kind.ToString(),
    };

    private static string GetColorKey(ActionBase action) => action.Kind switch
    {
        ActionKind.Move => "AccentSoft",
        ActionKind.Drag => "StatusInfo",
        ActionKind.Click => "AccentDefault",
        ActionKind.Key => "StatusSuccess",
        ActionKind.Wheel => "StatusWarning",
        ActionKind.Delay => "BgSubtle",
        _ => "BorderStrong",
    };

    public void Dispose()
    {
        _main.Actions.CollectionChanged -= OnActionsChanged;
        _main.PropertyChanged -= OnMainPropertyChanged;

        foreach (var action in _main.Actions)
        {
            action.PropertyChanged -= OnActionPropertyChanged;
        }
    }
}
