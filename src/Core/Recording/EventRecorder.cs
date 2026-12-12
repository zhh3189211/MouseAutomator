using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Recording;

/// <summary>
/// 把平台钩子产生的原始事件归一化为动作序列。
/// 压缩规则：连续移动合并为一条 Drag（若期间按键按下）或 Move；点击按下/松开配对为 Click。
/// </summary>
public sealed class EventRecorder
{
    private readonly List<ActionBase> _actions = [];
    private RawInputEvent? _pendingDown;
    private ScreenPoint _lastMovePoint;
    private bool _hasLastMove;

    public bool IsRecording { get; private set; }

    /// <summary>每产生一个动作就抛出一次，供界面实时追加到动作列表。</summary>
    public event EventHandler<ActionBase>? ActionRecorded;

    public void Start()
    {
        _actions.Clear();
        _pendingDown = null;
        _hasLastMove = false;
        _hasTimestamp = false;
        IsRecording = true;
    }

    public void Push(RawInputEvent raw)
    {
        if (!IsRecording)
        {
            return;
        }

        switch (raw.Kind)
        {
            case RawEventKind.MouseDown:
                if (_pendingDown is null)
                {
                    _pendingDown = raw;
                }
                break;

            case RawEventKind.MouseUp when _pendingDown is not null:
                EmitClickOrDrag(_pendingDown, raw);
                _pendingDown = null;
                break;

            case RawEventKind.MouseMove:
                // 松开状态下的移动仅记录最终落点，避免高频钩子淹没时间轴。
                _lastMovePoint = raw.Position;
                _hasLastMove = true;
                break;

            case RawEventKind.KeyDown or RawEventKind.KeyUp:
                Emit(new KeyAction
                {
                    KeyCode = raw.KeyCode ?? string.Empty,
                    Mode = raw.Kind == RawEventKind.KeyDown ? KeyMode.Down : KeyMode.Up,
                    DelayBeforeMs = DelaySinceLastEvent(raw.Timestamp),
                });
                _lastTimestamp = raw.Timestamp;
                _hasTimestamp = true;
                break;

            case RawEventKind.Wheel:
                Emit(new WheelAction
                {
                    Position = raw.Position,
                    Delta = raw.WheelDelta,
                    DelayBeforeMs = DelaySinceLastEvent(raw.Timestamp),
                });
                _lastTimestamp = raw.Timestamp;
                _hasTimestamp = true;
                break;
        }
    }

    private DateTimeOffset _lastTimestamp;
    private bool _hasTimestamp;

    private int DelaySinceLastEvent(DateTimeOffset now)
    {
        if (!_hasTimestamp)
        {
            return 0;
        }

        var ms = (now - _lastTimestamp).TotalMilliseconds;
        return ms < 0 ? 0 : (int)Math.Min(int.MaxValue, ms);
    }

    private void EmitClickOrDrag(RawInputEvent down, RawInputEvent up)
    {
        var delay = DelaySinceLastEvent(down.Timestamp);
        var pressMs = (int)Math.Max(0, (up.Timestamp - down.Timestamp).TotalMilliseconds);

        if (_hasLastMove && (_lastMovePoint.X != down.Position.X || _lastMovePoint.Y != down.Position.Y))
        {
            Emit(new DragAction
            {
                From = down.Position,
                To = _lastMovePoint,
                Button = down.Button,
                DurationMs = pressMs,
                DelayBeforeMs = delay,
            });
        }
        else
        {
            Emit(new ClickAction
            {
                Position = down.Position,
                Button = down.Button,
                Mode = ClickMode.Click,
                PressMs = pressMs,
                DelayBeforeMs = delay,
            });
        }

        _lastTimestamp = up.Timestamp;
        _hasTimestamp = true;
        _hasLastMove = false;
    }

    /// <summary>登记动作并实时通知订阅者（界面据此逐条追加显示）。</summary>
    private void Emit(ActionBase action)
    {
        _actions.Add(action);
        ActionRecorded?.Invoke(this, action);
    }

    public Script Stop(string? name = null)
    {
        IsRecording = false;
        var script = new Script
        {
            Name = string.IsNullOrWhiteSpace(name) ? $"录制 {DateTime.Now:yyyy-MM-dd HH:mm:ss}" : name,
            Actions = [.. _actions],
        };
        _actions.Clear();
        _pendingDown = null;
        _hasTimestamp = false;
        return script;
    }
}
