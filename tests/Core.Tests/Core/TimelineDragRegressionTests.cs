using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 拖拽回归：块必须从「执行开始时刻」画起（含前置延时），
/// 否则拖整块改延时时块自身不动、只推后面的块，视觉方向就是反的。
/// </summary>
public class TimelineDragRegressionTests
{
    [Fact]
    public void Segment_ExecutionStart_IncludesDelay()
    {
        var actions = new ActionBase[]
        {
            new DelayAction { DurationMs = 100, DelayBeforeMs = 50 },
        };

        var segment = TimelineMath.Build(actions)[0];

        Assert.Equal(0, segment.StartMs);          // 槽位起点
        Assert.Equal(50, segment.DelayMs);         // 延时
        Assert.Equal(50, segment.ExecutionStartMs); // 真正开始执行
        Assert.Equal(150, segment.EndMs);
    }

    [Fact]
    public void BlockLeft_MustTrackExecutionStart_NotSlotStart()
    {
        // 第二段：前面 100ms 结束，自己有 200ms 延时 + 50ms 时长
        var actions = new ActionBase[]
        {
            new DelayAction { DurationMs = 100, DelayBeforeMs = 0 },
            new DelayAction { DurationMs = 50, DelayBeforeMs = 200 },
        };

        var second = TimelineMath.Build(actions)[1];

        Assert.Equal(100, second.StartMs);           // 槽位起点 = 前一段结束
        Assert.Equal(300, second.ExecutionStartMs);  // 100 + 200 延时
        Assert.NotEqual(second.StartMs, second.ExecutionStartMs);
    }

    [Fact]
    public void IncreasingDelay_MovesBlockRight_NotLeft()
    {
        var action = new DelayAction { DurationMs = 100, DelayBeforeMs = 100 };
        var before = TimelineMath.Build([action])[0];

        // 拖整块向右：延时 +80
        TimelineEditing.Apply(action, TimelineDragMode.Move, 80);
        var after = TimelineMath.Build([action])[0];

        Assert.True(after.ExecutionStartMs > before.ExecutionStartMs,
            "延时增加时，块的位置必须右移，否则拖拽方向就是反的");
        Assert.Equal(before.DurationMs, after.DurationMs); // 时长不变
    }

    [Fact]
    public void DecreasingDelay_MovesBlockLeft()
    {
        var action = new DelayAction { DurationMs = 100, DelayBeforeMs = 200 };
        var before = TimelineMath.Build([action])[0];

        TimelineEditing.Apply(action, TimelineDragMode.Move, -120);
        var after = TimelineMath.Build([action])[0];

        Assert.True(after.ExecutionStartMs < before.ExecutionStartMs);
    }

    [Fact]
    public void ResizeStart_KeepsExecutionEndFixed()
    {
        var action = new DelayAction { DurationMs = 100, DelayBeforeMs = 50 };
        var before = TimelineMath.Build([action])[0];

        // 左沿左拖 20ms：执行开始前移，结束不变
        TimelineEditing.Apply(action, TimelineDragMode.ResizeStart, -20);
        var after = TimelineMath.Build([action])[0];

        Assert.Equal(before.EndMs, after.EndMs);
        Assert.True(after.ExecutionStartMs < before.ExecutionStartMs);
        Assert.True(after.DurationMs > before.DurationMs);
    }

    [Fact]
    public void ResizeEnd_KeepsExecutionStartFixed()
    {
        var action = new DelayAction { DurationMs = 100, DelayBeforeMs = 50 };
        var before = TimelineMath.Build([action])[0];

        TimelineEditing.Apply(action, TimelineDragMode.ResizeEnd, 60);
        var after = TimelineMath.Build([action])[0];

        Assert.Equal(before.ExecutionStartMs, after.ExecutionStartMs);
        Assert.True(after.DurationMs > before.DurationMs);
    }

    [Fact]
    public void Move_DoesNotShiftSubsequentBlockRelativeGap()
    {
        // 整块平移只改自身延时，后续块顺延，但两者之间的相对间隔不变。
        var first = new DelayAction { DurationMs = 100, DelayBeforeMs = 0 };
        var second = new DelayAction { DurationMs = 100, DelayBeforeMs = 0 };
        var before = TimelineMath.Build([first, second]);
        var gapBefore = before[1].ExecutionStartMs - before[0].EndMs;

        TimelineEditing.Apply(first, TimelineDragMode.Move, 150);
        var after = TimelineMath.Build([first, second]);
        var gapAfter = after[1].ExecutionStartMs - after[0].EndMs;

        Assert.Equal(gapBefore, gapAfter);
        Assert.Equal(150, after[0].ExecutionStartMs); // 第一块确实右移了
    }
}
