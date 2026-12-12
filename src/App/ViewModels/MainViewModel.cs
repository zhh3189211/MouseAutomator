using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using MouseAutomator.App.Services;
using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using MouseAutomator.Core.Recording;
using MouseAutomator.Platform.Windows.Hotkeys;
using MouseAutomator.Platform.Windows.Input;
using DragAction = MouseAutomator.Core.Models.DragAction;

namespace MouseAutomator.App.ViewModels;

public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private readonly HandlerRegistry _registry;
    private readonly EventRecorder _recorder = new();
    private readonly IEventSource _eventSource;
    private readonly bool _ownsEventSource;
    private readonly HotkeyManager _hotkeys;
    private readonly IClock _clock;
    private readonly IInputSink? _injectedSink;
    private PlaybackEngine? _engine;
    private CancellationTokenSource? _playbackCts;
    // 初始脚本名同样走语言包，避免英文界面里冒出中文默认名。
    private Script _script = new() { Name = App.Text("script.untitled", Script.DefaultName) };
    private ActionBase? _selectedAction;
    private string _status = "status.ready";
    private bool _isRecording;
    private bool _isPlaying;
    private bool _isPaused;
    private bool _isPickingCoordinate;

    public ObservableCollection<ActionBase> Actions { get; } = [];

    public event EventHandler? ActionsChanged;
    public event EventHandler? PickCoordinateRequested;

    public Script CurrentScript
    {
        get => _script;
        private set
        {
            _script = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ScriptName));
            OnPropertyChanged(nameof(LoopCount));
            OnPropertyChanged(nameof(LoopIntervalMs));
            OnPropertyChanged(nameof(SpeedMultiplier));
            OnPropertyChanged(nameof(TagsText));
        }
    }

    public string ScriptName
    {
        get => _script.Name;
        set { _script.Name = value; OnPropertyChanged(); }
    }

    public int LoopCount
    {
        get => _script.LoopCount;
        set { _script.LoopCount = Math.Max(0, value); OnPropertyChanged(); }
    }

    public int LoopIntervalMs
    {
        get => _script.LoopIntervalMs;
        set { _script.LoopIntervalMs = Math.Max(0, value); OnPropertyChanged(); }
    }

    public double SpeedMultiplier
    {
        get => _script.SpeedMultiplier;
        set { _script.SpeedMultiplier = Math.Max(0.1, value); OnPropertyChanged(); }
    }

    public string TagsText
    {
        get => string.Join(", ", _script.Tags);
        set
        {
            _script.Tags = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            OnPropertyChanged();
        }
    }

    public ActionBase? SelectedAction
    {
        get => _selectedAction;
        set
        {
            if (SetProperty(ref _selectedAction, value))
            {
                OnPropertyChanged(nameof(HasSelection));
                RefreshCommands();
            }
        }
    }

    public bool HasSelection => _selectedAction is not null;

    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public bool IsRecording
    {
        get => _isRecording;
        set
        {
            SetProperty(ref _isRecording, value);
            OnPropertyChanged(nameof(CanPlay));
            RefreshCommands();
        }
    }

    public bool IsPlaying
    {
        get => _isPlaying;
        set
        {
            SetProperty(ref _isPlaying, value);
            OnPropertyChanged(nameof(CanPlay));
            RefreshCommands();
        }
    }

    public bool IsPaused
    {
        get => _isPaused;
        set
        {
            SetProperty(ref _isPaused, value);
            RefreshCommands();
        }
    }

    public bool IsPickingCoordinate
    {
        get => _isPickingCoordinate;
        set
        {
            SetProperty(ref _isPickingCoordinate, value);
            OnPropertyChanged(nameof(CanPlay));
            RefreshCommands();
        }
    }

    private void RefreshCommands()
    {
        StartRecordingCommand?.RaiseCanExecuteChanged();
        StopRecordingCommand?.RaiseCanExecuteChanged();
        StartPlaybackCommand?.RaiseCanExecuteChanged();
        StopPlaybackCommand?.RaiseCanExecuteChanged();
        PausePlaybackCommand?.RaiseCanExecuteChanged();
        ResumePlaybackCommand?.RaiseCanExecuteChanged();
        RemoveActionCommand?.RaiseCanExecuteChanged();
        MoveUpCommand?.RaiseCanExecuteChanged();
        MoveDownCommand?.RaiseCanExecuteChanged();
        PickCoordinateCommand?.RaiseCanExecuteChanged();
    }

    public bool CanPlay => !_isRecording && !_isPlaying && !_isPickingCoordinate;

    public IReadOnlyList<string> AvailableKinds { get; } =
        Enum.GetNames(typeof(ActionKind)).ToList();

    public RelayCommand AddActionCommand { get; }
    public RelayCommand RemoveActionCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand StartRecordingCommand { get; }
    public RelayCommand StopRecordingCommand { get; }
    public RelayCommand StartPlaybackCommand { get; }
    public RelayCommand StopPlaybackCommand { get; }
    public RelayCommand PausePlaybackCommand { get; }
    public RelayCommand ResumePlaybackCommand { get; }
    public RelayCommand EmergencyStopCommand { get; }
    public RelayCommand NewScriptCommand { get; }
    public RelayCommand PickCoordinateCommand { get; }
    public RelayCommand CancelPickCoordinateCommand { get; }

    public MainViewModel()
        : this(new WindowsEventSource(), HandlerRegistry.CreateDefault(), new SystemClock(), null, ownsEventSource: true)
    {
    }

    /// <summary>可注入构造函数：测试时传入假事件源/时钟/注入器，无需真实钩子。</summary>
    public MainViewModel(
        IEventSource eventSource,
        HandlerRegistry registry,
        IClock clock,
        IInputSink? sink = null,
        bool ownsEventSource = false)
    {
        _eventSource = eventSource;
        _ownsEventSource = ownsEventSource;
        _registry = registry;
        _clock = clock;
        _injectedSink = sink;
        _hotkeys = new HotkeyManager(_eventSource);
        _hotkeys.HotkeyPressed += OnHotkeyPressed;

        AddActionCommand = new RelayCommand(p => AddAction(p as string ?? "Click"));
        RemoveActionCommand = new RelayCommand(RemoveAction, () => SelectedAction is not null);
        MoveUpCommand = new RelayCommand(() => MoveSelected(-1), () => SelectedAction is not null);
        MoveDownCommand = new RelayCommand(() => MoveSelected(1), () => SelectedAction is not null);
        StartRecordingCommand = new RelayCommand(() => StartRecording(null), () => CanPlay);
        StopRecordingCommand = new RelayCommand(() => StopRecording(null), () => _isRecording);
        StartPlaybackCommand = new RelayCommand(() => StartPlayback(null), () => CanPlay && Actions.Count > 0);
        StopPlaybackCommand = new RelayCommand(() => StopPlayback(null), () => _isPlaying);
        PausePlaybackCommand = new RelayCommand(() => PausePlayback(null), () => _isPlaying && !_isPaused);
        ResumePlaybackCommand = new RelayCommand(() => ResumePlayback(null), () => _isPlaying && _isPaused);
        // 急停按钮始终可点击：紧急情况下不能被 CanExecute 缓存状态挡住。
        EmergencyStopCommand = new RelayCommand(() => EmergencyStop(null));
        NewScriptCommand = new RelayCommand(() => CreateNewScript(null));
        PickCoordinateCommand = new RelayCommand(() => BeginPickCoordinate(null), () => CanPlay);
        CancelPickCoordinateCommand = new RelayCommand(() => CancelPickCoordinate(null), () => _isPickingCoordinate);

        // 关键修复：热键管理器必须 Start 才会订阅事件源，否则所有热键都是死的。
        _hotkeys.Start();

        Actions.CollectionChanged += OnActionsCollectionChanged;
        ConfigureDefaultHotkeys();
        _eventSource.Start();
        RefreshCommands();
    }

    private void OnActionsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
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

        ActionsChanged?.Invoke(this, EventArgs.Empty);
        RefreshCommands();
    }

    private void OnActionPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
        ActionsChanged?.Invoke(this, EventArgs.Empty);

    private void ConfigureDefaultHotkeys()
    {
        _hotkeys.Clear();
        _hotkeys.Register(new HotkeyBinding(HotkeyAction.StartRecording, ["Ctrl", "Shift"], "R"));
        _hotkeys.Register(new HotkeyBinding(HotkeyAction.StopRecording, ["Ctrl", "Shift"], "S"));
        _hotkeys.Register(new HotkeyBinding(HotkeyAction.StartPlayback, ["Ctrl", "Shift"], "P"));
        _hotkeys.Register(new HotkeyBinding(HotkeyAction.PausePlayback, ["Ctrl", "Shift"], "Space"));
        _hotkeys.Register(new HotkeyBinding(HotkeyAction.EmergencyStop, ["Ctrl", "Shift"], "X"));
        _hotkeys.Register(new HotkeyBinding(HotkeyAction.PickCoordinate, ["Ctrl", "Shift"], "C"));
    }

    private void OnHotkeyPressed(object? sender, HotkeyAction action)
    {
        void Dispatch()
        {
            switch (action)
            {
                case HotkeyAction.StartRecording: StartRecording(null); break;
                case HotkeyAction.StopRecording: StopRecording(null); break;
                case HotkeyAction.StartPlayback: StartPlayback(null); break;
                case HotkeyAction.PausePlayback: TogglePause(); break;
                case HotkeyAction.EmergencyStop: EmergencyStop(null); break;
                case HotkeyAction.PickCoordinate: BeginPickCoordinate(null); break;
            }
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(Dispatch);
        }
        else
        {
            Dispatch();
        }
    }

    public void AddAction(string kindName)
    {
        if (!Enum.TryParse<ActionKind>(kindName, true, out var kind))
        {
            return;
        }

        ActionBase action = kind switch
        {
            ActionKind.Move => new MoveAction { Target = new ScreenPoint(100, 100) },
            ActionKind.Drag => new DragAction { From = new(100, 100), To = new(200, 200), DurationMs = 300 },
            ActionKind.Click => new ClickAction { Position = new(100, 100) },
            ActionKind.Key => new KeyAction { KeyCode = "A" },
            ActionKind.Wheel => new WheelAction { Position = new(100, 100) },
            ActionKind.Delay => new DelayAction { DurationMs = 100 },
            _ => throw new ArgumentOutOfRangeException(nameof(kindName)),
        };

        Actions.Add(action);
        SelectedAction = action;
    }

    public void RemoveAction()
    {
        if (SelectedAction is null)
        {
            return;
        }

        var index = Actions.IndexOf(SelectedAction);
        Actions.RemoveAt(index);
        SelectedAction = Actions.Count > 0 ? Actions[Math.Min(index, Actions.Count - 1)] : null;
    }

    /// <summary>批量删除多个动作；删除逻辑在 Core 中，UI 只负责承接结果。</summary>
    public int RemoveActions(IEnumerable<ActionBase> targets)
    {
        var (removed, next) = TimelineMath.RemoveAll(Actions, targets);
        SelectedAction = next;
        return removed;
    }

    private void MoveSelected(int delta)
    {
        if (SelectedAction is null)
        {
            return;
        }

        var index = Actions.IndexOf(SelectedAction);
        var target = index + delta;
        if (target < 0 || target >= Actions.Count)
        {
            return;
        }

        Actions.Move(index, target);
    }

    private void StartRecording(object? _)
    {
        if (_isRecording || _isPlaying)
        {
            return;
        }

        _recorder.Start();

        // 录制实时回显：每产生一个动作就追加到列表，时间轴也随之刷新。
        _recorder.ActionRecorded -= OnActionRecorded;
        _recorder.ActionRecorded += OnActionRecorded;

        // 录制时过滤热键事件：修饰键 + 功能键组合不进录制，避免停止键被录进去。
        _eventSource.InputOccurred -= OnRecordedInput;
        _eventSource.InputOccurred += OnRecordedInput;
        IsRecording = true;
        Status = "status.recording";

        // 开始录制时清空旧动作，避免与上一次录制混在一起。
        Actions.Clear();
        SelectedAction = null;
    }

    private void OnActionRecorded(object? sender, ActionBase action)
    {
        DispatchToUi(() =>
        {
            Actions.Add(action);
            SelectedAction = action;
        });
    }

    private void OnRecordedInput(object? sender, RawInputEvent raw)
    {
        if (raw.Kind is RawEventKind.KeyDown or RawEventKind.KeyUp)
        {
            // Ctrl/Shift/Alt 与 R/S/P/X/Space/C 的组合是热键，不录制。
            if (_hotkeys.IsHotkeyEvent(raw))
            {
                return;
            }
        }

        _recorder.Push(raw);
    }

    private void StopRecording(object? _)
    {
        if (!_isRecording)
        {
            return;
        }

        _eventSource.InputOccurred -= OnRecordedInput;
        _recorder.ActionRecorded -= OnActionRecorded;
        var recorded = _recorder.Stop();

        // 动作已实时追加到 Actions，这里只更新脚本元信息，不能再用 LoadScript 重建（会重复）。
        IsRecording = false;
        CurrentScript = recorded;
        CurrentScript.Actions = [.. Actions];
        Status = "status.ready";
    }

    private void StartPlayback(object? _)
    {
        if (!CanPlay || Actions.Count == 0)
        {
            return;
        }

        _script.Actions = [.. Actions];
        _engine = new PlaybackEngine(_registry, _clock);
        _playbackCts = new CancellationTokenSource();

        IsPlaying = true;
        IsPaused = false;
        Status = "status.playing";
        var sink = _injectedSink ?? new WindowsInputSink();

        _ = Task.Run(async () =>
        {
            try
            {
                await _engine.RunAsync(_script, sink, externalToken: _playbackCts.Token);
            }
            catch (OperationCanceledException)
            {
                // 急停是预期路径
            }
            catch (Exception ex)
            {
                DispatchToUi(() => Status = $"error: {ex.Message}");
            }
            finally
            {
                DispatchToUi(() =>
                {
                    IsPlaying = false;
                    IsPaused = false;
                    Status = "status.ready";
                });
            }
        });
    }

    private void TogglePause()
    {
        if (!_isPlaying)
        {
            return;
        }

        if (_isPaused)
        {
            ResumePlayback(null);
        }
        else
        {
            PausePlayback(null);
        }
    }

    private void PausePlayback(object? _)
    {
        if (!_isPlaying || _isPaused)
        {
            return;
        }

        _engine?.Pause();
        IsPaused = true;
        Status = "status.paused";
    }

    private void ResumePlayback(object? _)
    {
        if (!_isPlaying || !_isPaused)
        {
            return;
        }

        _engine?.Resume();
        IsPaused = false;
        Status = "status.playing";
    }

    private void StopPlayback(object? _)
    {
        _playbackCts?.Cancel();
    }

    private void EmergencyStop(object? _)
    {
        _engine?.EmergencyStop();
        _playbackCts?.Cancel();
    }

    private void BeginPickCoordinate(object? _)
    {
        if (!CanPlay)
        {
            return;
        }

        IsPickingCoordinate = true;
        Status = "status.picking";
        PickCoordinateRequested?.Invoke(this, EventArgs.Empty);
    }

    private void CancelPickCoordinate(object? _)
    {
        IsPickingCoordinate = false;
        Status = "status.ready";
    }

    public void CompletePickCoordinate(ScreenPoint point)
    {
        if (!_isPickingCoordinate)
        {
            return;
        }

        // 写入失败（未选中动作）时保留 ApplyPickedCoordinate 设好的提示文案。
        var applied = ApplyPickedCoordinate(point);
        IsPickingCoordinate = false;
        if (applied)
        {
            Status = "status.ready";
        }
    }

    private static void DispatchToUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(action);
        }
        else
        {
            action();
        }
    }

    private void CreateNewScript(object? _)
    {
        var script = new Script { Name = App.Text("script.untitled", Script.DefaultName) };
        LoadScript(script);
    }

    public void LoadScript(Script script)
    {
        CurrentScript = script;
        Actions.Clear();
        foreach (var action in script.Actions)
        {
            Actions.Add(action);
        }

        SelectedAction = null;
        Status = "status.ready";
    }

    public void SyncFromScript() => _script.Actions = [.. Actions];

    public Script BuildScript()
    {
        _script.Actions = [.. Actions];
        return _script;
    }

    public void ReplaceScript(Script script) => LoadScript(script);

    public void CreateNewScriptPublic() => CreateNewScript(null);

    /// <summary>
    /// 语言切换后重译默认脚本名。只处理「未命名」占位名，
    /// 用户自己起的脚本名属于数据，不能擅自改。
    /// </summary>
    public void RefreshUntitledScriptName()
    {
        var loc = App.Loc;
        if (loc is null || !loc.IsUntitledName(_script.Name))
        {
            return;
        }

        ScriptName = loc["script.untitled"];
    }

    /// <summary>注册/覆盖一个全局热键绑定。重绑时先清掉该功能的旧组合键。</summary>
    public void RegisterHotkey(HotkeyBinding binding)
    {
        _hotkeys.Unregister(binding.Action);
        _hotkeys.Register(binding);
    }

    /// <summary>查询某功能当前的组合键文本，供热键表格显示。</summary>
    public string DescribeHotkey(HotkeyAction action) => _hotkeys.Describe(action);

    /// <summary>
    /// 把屏幕工具拾取到的坐标写入当前选中动作。
    /// 返回是否真正写入：未选中动作时返回 false，由调用方给出提示，
    /// 避免「点了拾取却什么都没发生」的静默失败。
    /// </summary>
    public bool ApplyPickedCoordinate(ScreenPoint point)
    {
        switch (SelectedAction)
        {
            case ClickAction click:
                click.Position = point;
                break;
            case MoveAction move:
                move.Target = point;
                break;
            case DragAction drag:
                drag.To = point;
                break;
            case WheelAction wheel:
                wheel.Position = point;
                break;
            default:
                Status = "status.pickNoTarget";
                return false;
        }

        return true;
    }

    public void Dispose()
    {
        _hotkeys.Dispose();
        if (_ownsEventSource)
        {
            _eventSource.Dispose();
        }

        _playbackCts?.Cancel();
        _playbackCts?.Dispose();
    }
}
