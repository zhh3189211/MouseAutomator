using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace MouseAutomator.Core.Models;

/// <summary>绝对屏幕坐标（物理像素）。跨平台差异由平台适配层吸收。</summary>
public readonly record struct ScreenPoint(int X, int Y);

/// <summary>所有动作的基类。新增动作类型 = 继承本类 + 注册 Handler，不改主干。</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(MoveAction), "move")]
[JsonDerivedType(typeof(DragAction), "drag")]
[JsonDerivedType(typeof(ClickAction), "click")]
[JsonDerivedType(typeof(KeyAction), "key")]
[JsonDerivedType(typeof(WheelAction), "wheel")]
[JsonDerivedType(typeof(DelayAction), "delay")]
public abstract class ActionBase : INotifyPropertyChanged
{
    [field: JsonIgnore]
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Notify([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>
    /// 坐标结构属性（Position / Target / From / To）变更时调用。
    /// 编辑器与时间轴绑定的是扁平属性 XxxX / XxxY（ScreenPoint 是值类型，
    /// WPF 不能回写子属性），所以除了通知结构属性本身，必须一并通知这两个名字，
    /// 否则界面拿不到变更、输入框会一直显示旧坐标。
    /// </summary>
    protected void NotifyCoordinates(string name)
    {
        Notify(name);
        Notify(name + "X");
        Notify(name + "Y");
    }

    private Guid _id = Guid.NewGuid();
    public Guid Id
    {
        get => _id;
        set { _id = value; Notify(); }
    }

    public abstract ActionKind Kind { get; }

    private bool _enabled = true;
    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; Notify(); }
    }

    private int _delayBeforeMs;
    public int DelayBeforeMs
    {
        get => _delayBeforeMs;
        set { _delayBeforeMs = value; Notify(); }
    }

    private string? _comment;
    public string? Comment
    {
        get => _comment;
        set { _comment = value; Notify(); }
    }

    /// <summary>
    /// 本动作自身的执行时长（毫秒），不含前置延时。
    /// 时间轴拖拽与推导共用此定义，避免两处口径不一致。
    /// </summary>
    public abstract int GetDurationMs();

    /// <summary>设置执行时长；时间轴拖拽右边缘时调用。</summary>
    public abstract void SetDurationMs(int ms);
}

/// <summary>移动：DurationMs=0 时直接瞬移到 Target，否则从 From 插值到 Target。</summary>
public sealed class MoveAction : ActionBase
{
    public override ActionKind Kind => ActionKind.Move;

    private ScreenPoint _from;
    public ScreenPoint From
    {
        get => _from;
        set
        {
            if (_from == value)
            {
                return;
            }

            _from = value;
            NotifyCoordinates(nameof(From));
        }
    }

    private ScreenPoint _target;
    public ScreenPoint Target
    {
        get => _target;
        set
        {
            if (_target == value)
            {
                return;
            }

            _target = value;
            NotifyCoordinates(nameof(Target));
        }
    }

    private int _durationMs;
    public int DurationMs
    {
        get => _durationMs;
        set { _durationMs = value; Notify(); }
    }

    public Easing Easing { get; set; } = Easing.Linear;

    // XAML 双向绑定用：ScreenPoint 是值类型，WPF 无法回写 Position.X 这类子属性，
    // 必须暴露扁平 int 属性。序列化时忽略，避免 JSON 冗余。
    [JsonIgnore]
    public int FromX { get => From.X; set => From = new ScreenPoint(value, From.Y); }

    [JsonIgnore]
    public int FromY { get => From.Y; set => From = new ScreenPoint(From.X, value); }

    [JsonIgnore]
    public int TargetX { get => Target.X; set => Target = new ScreenPoint(value, Target.Y); }

    [JsonIgnore]
    public int TargetY { get => Target.Y; set => Target = new ScreenPoint(Target.X, value); }

    public override int GetDurationMs() => Math.Max(0, DurationMs);

    public override void SetDurationMs(int ms) => DurationMs = Math.Max(0, ms);
}

/// <summary>拖拽：按下 → 插值移动 → 松开，一条动作表达滑动。</summary>
public sealed class DragAction : ActionBase
{
    public override ActionKind Kind => ActionKind.Drag;

    private ScreenPoint _from;
    public ScreenPoint From
    {
        get => _from;
        set
        {
            if (_from == value)
            {
                return;
            }

            _from = value;
            NotifyCoordinates(nameof(From));
        }
    }

    private ScreenPoint _to;
    public ScreenPoint To
    {
        get => _to;
        set
        {
            if (_to == value)
            {
                return;
            }

            _to = value;
            NotifyCoordinates(nameof(To));
        }
    }

    private int _durationMs;
    public int DurationMs
    {
        get => _durationMs;
        set { _durationMs = value; Notify(); }
    }

    public MouseButton Button { get; set; } = MouseButton.Left;
    public Easing Easing { get; set; } = Easing.Linear;

    [JsonIgnore]
    public int FromX { get => From.X; set => From = new ScreenPoint(value, From.Y); }

    [JsonIgnore]
    public int FromY { get => From.Y; set => From = new ScreenPoint(From.X, value); }

    [JsonIgnore]
    public int ToX { get => To.X; set => To = new ScreenPoint(value, To.Y); }

    [JsonIgnore]
    public int ToY { get => To.Y; set => To = new ScreenPoint(To.X, value); }

    public override int GetDurationMs() => Math.Max(0, DurationMs);

    public override void SetDurationMs(int ms) => DurationMs = Math.Max(0, ms);
}

/// <summary>点击：Mode=Click 时 PressMs 生效；Down/Up 为拆分模式，PressMs 忽略。</summary>
public sealed class ClickAction : ActionBase
{
    public override ActionKind Kind => ActionKind.Click;

    private ScreenPoint _position;
    public ScreenPoint Position
    {
        get => _position;
        set
        {
            if (_position == value)
            {
                return;
            }

            _position = value;
            NotifyCoordinates(nameof(Position));
        }
    }
    public MouseButton Button { get; set; } = MouseButton.Left;
    public ClickMode Mode { get; set; } = ClickMode.Click;

    private int _pressMs = 80;
    public int PressMs
    {
        get => _pressMs;
        set { _pressMs = value; Notify(); }
    }

    private int _repeatCount = 1;
    public int RepeatCount
    {
        get => _repeatCount;
        set { _repeatCount = value; Notify(); }
    }

    private int _repeatIntervalMs;
    public int RepeatIntervalMs
    {
        get => _repeatIntervalMs;
        set { _repeatIntervalMs = value; Notify(); }
    }

    [JsonIgnore]
    public int PositionX { get => Position.X; set => Position = new ScreenPoint(value, Position.Y); }

    [JsonIgnore]
    public int PositionY { get => Position.Y; set => Position = new ScreenPoint(Position.X, value); }

    /// <summary>Click 模式下含重复次数；拆分模式只取按下时长。</summary>
    public override int GetDurationMs() => Mode == ClickMode.Click
        ? Math.Max(0, PressMs + Math.Max(0, RepeatCount - 1) * (Math.Max(0, PressMs) + Math.Max(0, RepeatIntervalMs)))
        : Math.Max(0, PressMs);

    /// <summary>按总时长反推单次按下时长，保持重复次数与间隔不变。</summary>
    public override void SetDurationMs(int ms)
    {
        var total = Math.Max(0, ms);
        if (Mode != ClickMode.Click || RepeatCount <= 1)
        {
            PressMs = total;
            return;
        }

        var intervals = Math.Max(0, RepeatCount - 1) * Math.Max(0, RepeatIntervalMs);
        PressMs = Math.Max(0, (total - intervals) / RepeatCount);
    }
}

/// <summary>键盘动作：支持修饰键与按下/松开拆分。</summary>
public sealed class KeyAction : ActionBase
{
    public override ActionKind Kind => ActionKind.Key;
    public string KeyCode { get; set; } = string.Empty;
    public string[] Modifiers { get; set; } = [];

    /// <summary>XAML 绑定用：修饰键的逗号分隔文本。序列化时忽略。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string ModifiersText
    {
        get => string.Join(", ", Modifiers);
        set => Modifiers = value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    }

    public KeyMode Mode { get; set; } = KeyMode.Press;

    private int _pressMs = 80;
    public int PressMs
    {
        get => _pressMs;
        set { _pressMs = value; Notify(); }
    }

    public override int GetDurationMs() => Math.Max(0, PressMs);

    public override void SetDurationMs(int ms) => PressMs = Math.Max(0, ms);
}

/// <summary>滚轮：Delta 正为向上、负为向下。</summary>
public sealed class WheelAction : ActionBase
{
    public override ActionKind Kind => ActionKind.Wheel;

    private ScreenPoint _position;
    public ScreenPoint Position
    {
        get => _position;
        set
        {
            if (_position == value)
            {
                return;
            }

            _position = value;
            NotifyCoordinates(nameof(Position));
        }
    }

    public int Delta { get; set; } = 120;
    public int Steps { get; set; } = 1;
    public int IntervalMs { get; set; }

    [JsonIgnore]
    public int PositionX { get => Position.X; set => Position = new ScreenPoint(value, Position.Y); }

    [JsonIgnore]
    public int PositionY { get => Position.Y; set => Position = new ScreenPoint(Position.X, value); }

    /// <summary>滚轮时长为步数间隔之和。</summary>
    public override int GetDurationMs() => Math.Max(0, IntervalMs * Math.Max(0, Steps - 1));

    public override void SetDurationMs(int ms)
    {
        var steps = Math.Max(1, Steps);
        IntervalMs = steps <= 1 ? 0 : Math.Max(0, ms / (steps - 1));
    }
}

/// <summary>纯等待。</summary>
public sealed class DelayAction : ActionBase
{
    public override ActionKind Kind => ActionKind.Delay;

    private int _durationMs;
    public int DurationMs
    {
        get => _durationMs;
        set { _durationMs = value; Notify(); }
    }

    public override int GetDurationMs() => Math.Max(0, DurationMs);

    public override void SetDurationMs(int ms) => DurationMs = Math.Max(0, ms);
}
