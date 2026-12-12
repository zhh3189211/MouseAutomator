using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>时间轴三种拖拽手法的语义验证。</summary>
public class TimelineEditingTests
{
    [Fact]
    public void Move_ShiftsDelayOnly_DurationUnchanged()
    {
        var delay = new DelayAction { DurationMs = 100, DelayBeforeMs = 50 };

        Assert.True(TimelineEditing.Apply(delay, TimelineDragMode.Move, 30));

        Assert.Equal(80, delay.DelayBeforeMs);
        Assert.Equal(100, delay.GetDurationMs()); // 时长不变
    }

    [Fact]
    public void Move_ClampsDelayAtZero_NotNegative()
    {
        var delay = new DelayAction { DurationMs = 100, DelayBeforeMs = 10 };

        Assert.True(TimelineEditing.Apply(delay, TimelineDragMode.Move, -999));

        Assert.Equal(0, delay.DelayBeforeMs);
        Assert.Equal(100, delay.GetDurationMs());
    }

    [Fact]
    public void ResizeStart_KeepsEndFixed_LengthensDuration()
    {
        // 起点 50，时长 100 → 结束 150
        var delay = new DelayAction { DurationMs = 100, DelayBeforeMs = 50 };

        // 左沿左移 20ms：起点 -20，时长 +20，结束仍 150
        Assert.True(TimelineEditing.Apply(delay, TimelineDragMode.ResizeStart, -20));

        Assert.Equal(30, delay.DelayBeforeMs);
        Assert.Equal(120, delay.GetDurationMs());
        Assert.Equal(150, delay.DelayBeforeMs + delay.GetDurationMs());
    }

    [Fact]
    public void ResizeStart_KeepsEndFixed_ShortensDuration()
    {
        var delay = new DelayAction { DurationMs = 100, DelayBeforeMs = 50 };

        Assert.True(TimelineEditing.Apply(delay, TimelineDragMode.ResizeStart, 40));

        Assert.Equal(90, delay.DelayBeforeMs);
        Assert.Equal(60, delay.GetDurationMs());
        Assert.Equal(150, delay.DelayBeforeMs + delay.GetDurationMs());
    }

    [Fact]
    public void ResizeStart_RespectsMinDuration()
    {
        var delay = new DelayAction { DurationMs = 20, DelayBeforeMs = 0 };

        // 往右拖超过时长，时长必须被下限拦住
        TimelineEditing.Apply(delay, TimelineDragMode.ResizeStart, 100);

        Assert.True(delay.GetDurationMs() >= TimelineEditing.MinDurationMs);
        Assert.True(delay.DelayBeforeMs >= 0);
    }

    [Fact]
    public void ResizeEnd_ChangesDurationOnly_StartFixed()
    {
        var delay = new DelayAction { DurationMs = 100, DelayBeforeMs = 50 };

        Assert.True(TimelineEditing.Apply(delay, TimelineDragMode.ResizeEnd, 60));

        Assert.Equal(50, delay.DelayBeforeMs); // 开始不变
        Assert.Equal(160, delay.GetDurationMs());
    }

    [Fact]
    public void ResizeEnd_ClampsToMinDuration()
    {
        var delay = new DelayAction { DurationMs = 100, DelayBeforeMs = 0 };

        TimelineEditing.Apply(delay, TimelineDragMode.ResizeEnd, -999);

        Assert.Equal(TimelineEditing.MinDurationMs, delay.GetDurationMs());
    }

    [Fact]
    public void ZeroDelta_ReportsNoChange()
    {
        var delay = new DelayAction { DurationMs = 100, DelayBeforeMs = 50 };
        Assert.False(TimelineEditing.Apply(delay, TimelineDragMode.Move, 0));
    }

    [Fact]
    public void MoveAction_DurationEditing_Works()
    {
        var move = new MoveAction { DurationMs = 200, DelayBeforeMs = 0 };

        TimelineEditing.Apply(move, TimelineDragMode.ResizeEnd, 100);

        Assert.Equal(300, move.GetDurationMs());
    }

    [Fact]
    public void ClickAction_DurationEditing_ScalesPressTime()
    {
        var click = new ClickAction { PressMs = 100, RepeatCount = 1, DelayBeforeMs = 0 };

        TimelineEditing.Apply(click, TimelineDragMode.ResizeEnd, 50);

        Assert.Equal(150, click.GetDurationMs());
        Assert.Equal(150, click.PressMs);
    }

    [Fact]
    public void ClickAction_WithRepeat_SetsTotalDurationApproximate()
    {
        // 重复 3 次，间隔 50：总时长 = 3*P + 2*50
        var click = new ClickAction { PressMs = 100, RepeatIntervalMs = 50, RepeatCount = 3 };
        Assert.Equal(400, click.GetDurationMs());

        click.SetDurationMs(700); // 目标总时长 700 → P = (700-100)/3 = 200
        Assert.Equal(200, click.PressMs);
        Assert.Equal(700, click.GetDurationMs());
    }

    [Fact]
    public void KeyAction_DurationEditing_Works()
    {
        var key = new KeyAction { PressMs = 80 };
        key.SetDurationMs(200);
        Assert.Equal(200, key.GetDurationMs());
    }

    [Fact]
    public void WheelAction_Duration_ScalesInterval()
    {
        var wheel = new WheelAction { Steps = 3, IntervalMs = 100 };
        Assert.Equal(200, wheel.GetDurationMs());

        wheel.SetDurationMs(400);
        Assert.Equal(200, wheel.IntervalMs);
        Assert.Equal(400, wheel.GetDurationMs());
    }

    [Fact]
    public void DurationEditing_IsNotSerializedAsExtraField()
    {
        var json = System.Text.Json.JsonSerializer.Serialize<ActionBase>(new DelayAction { DurationMs = 10 });
        Assert.DoesNotContain("GetDurationMs", json);
        Assert.DoesNotContain("SetDurationMs", json);
    }
}
