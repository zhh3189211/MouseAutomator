using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Execution;

/// <summary>动作处理器接口。新增动作类型实现本接口并注册，无需改调度器。</summary>
public interface IActionHandler
{
    ActionKind Kind { get; }
    Task ExecuteAsync(ActionBase action, IInputSink sink, IClock clock, CancellationToken cancellationToken);
}

/// <summary>缓动计算。Linear 为默认，EaseInOut 用于仿真人操作。</summary>
public static class EasingMath
{
    public static double Apply(Easing easing, double t)
    {
        t = Math.Clamp(t, 0.0, 1.0);
        return easing switch
        {
            Easing.EaseInOut => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2,
            _ => t,
        };
    }
}

public sealed class MoveHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.Move;

    public async Task ExecuteAsync(ActionBase action, IInputSink sink, IClock clock, CancellationToken ct)
    {
        var a = (MoveAction)action;
        if (a.DurationMs <= 0)
        {
            // 零时长直接跳到目标，不插值。
            sink.MoveTo(a.Target);
            return;
        }

        // 从显式起点插值到终点；方向由 (Target - From) 决定，正负号自然保留。
        // 先落到起点再推进，保证轨迹完整且与 DragHandler 行为一致。
        const int stepMs = 16;
        var steps = Math.Max(1, a.DurationMs / stepMs);
        var from = a.From;
        sink.MoveTo(from);
        for (var i = 1; i <= steps; i++)
        {
            ct.ThrowIfCancellationRequested();
            var t = EasingMath.Apply(a.Easing, i / (double)steps);
            var x = from.X + (int)Math.Round((a.Target.X - from.X) * t);
            var y = from.Y + (int)Math.Round((a.Target.Y - from.Y) * t);
            sink.MoveTo(new ScreenPoint(x, y));
            await clock.DelayAsync(TimeSpan.FromMilliseconds(stepMs), ct).ConfigureAwait(false);
        }
    }
}

public sealed class DragHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.Drag;

    public async Task ExecuteAsync(ActionBase action, IInputSink sink, IClock clock, CancellationToken ct)
    {
        var a = (DragAction)action;
        sink.MoveTo(a.From);
        sink.MouseDown(a.Button);
        try
        {
            const int stepMs = 16;
            var steps = Math.Max(1, a.DurationMs / stepMs);
            for (var i = 1; i <= steps; i++)
            {
                ct.ThrowIfCancellationRequested();
                var t = EasingMath.Apply(a.Easing, i / (double)steps);
                var x = a.From.X + (int)Math.Round((a.To.X - a.From.X) * t);
                var y = a.From.Y + (int)Math.Round((a.To.Y - a.From.Y) * t);
                sink.MoveTo(new ScreenPoint(x, y));
                await clock.DelayAsync(TimeSpan.FromMilliseconds(stepMs), ct).ConfigureAwait(false);
            }
        }
        finally
        {
            // 急停时也必须松开按键，避免鼠标处于按下状态。
            sink.MouseUp(a.Button);
        }
    }
}

public sealed class ClickHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.Click;

    public async Task ExecuteAsync(ActionBase action, IInputSink sink, IClock clock, CancellationToken ct)
    {
        var a = (ClickAction)action;
        var repeats = Math.Max(1, a.RepeatCount);
        for (var i = 0; i < repeats; i++)
        {
            ct.ThrowIfCancellationRequested();
            sink.MoveTo(a.Position);

            if (a.Mode == ClickMode.Down)
            {
                sink.MouseDown(a.Button);
            }
            else if (a.Mode == ClickMode.Up)
            {
                sink.MouseUp(a.Button);
            }
            else
            {
                sink.MouseDown(a.Button);
                try
                {
                    await clock.DelayAsync(TimeSpan.FromMilliseconds(Math.Max(0, a.PressMs)), ct).ConfigureAwait(false);
                }
                finally
                {
                    sink.MouseUp(a.Button);
                }
            }

            if (i < repeats - 1 && a.RepeatIntervalMs > 0)
            {
                await clock.DelayAsync(TimeSpan.FromMilliseconds(a.RepeatIntervalMs), ct).ConfigureAwait(false);
            }
        }
    }
}

public sealed class KeyHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.Key;

    public async Task ExecuteAsync(ActionBase action, IInputSink sink, IClock clock, CancellationToken ct)
    {
        var a = (KeyAction)action;
        if (string.IsNullOrWhiteSpace(a.KeyCode))
        {
            return;
        }

        foreach (var modifier in a.Modifiers)
        {
            sink.KeyDown(modifier);
        }

        try
        {
            if (a.Mode == KeyMode.Down)
            {
                sink.KeyDown(a.KeyCode);
            }
            else if (a.Mode == KeyMode.Up)
            {
                sink.KeyUp(a.KeyCode);
            }
            else
            {
                sink.KeyDown(a.KeyCode);
                try
                {
                    await clock.DelayAsync(TimeSpan.FromMilliseconds(Math.Max(0, a.PressMs)), ct).ConfigureAwait(false);
                }
                finally
                {
                    sink.KeyUp(a.KeyCode);
                }
            }
        }
        finally
        {
            foreach (var modifier in a.Modifiers.Reverse())
            {
                sink.KeyUp(modifier);
            }
        }
    }
}

public sealed class WheelHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.Wheel;

    public async Task ExecuteAsync(ActionBase action, IInputSink sink, IClock clock, CancellationToken ct)
    {
        var a = (WheelAction)action;
        sink.MoveTo(a.Position);
        var steps = Math.Max(1, a.Steps);
        for (var i = 0; i < steps; i++)
        {
            ct.ThrowIfCancellationRequested();
            sink.Wheel(a.Delta);
            if (i < steps - 1 && a.IntervalMs > 0)
            {
                await clock.DelayAsync(TimeSpan.FromMilliseconds(a.IntervalMs), ct).ConfigureAwait(false);
            }
        }
    }
}

public sealed class DelayHandler : IActionHandler
{
    public ActionKind Kind => ActionKind.Delay;

    public async Task ExecuteAsync(ActionBase action, IInputSink sink, IClock clock, CancellationToken ct)
    {
        var a = (DelayAction)action;
        await clock.DelayAsync(TimeSpan.FromMilliseconds(Math.Max(0, a.DurationMs)), ct).ConfigureAwait(false);
    }
}
