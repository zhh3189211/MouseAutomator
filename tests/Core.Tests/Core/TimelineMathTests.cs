using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

public class TimelineMathTests
{
    [Fact]
    public void Build_CumulativeTimes_CoverDelayAndDuration()
    {
        var actions = new ActionBase[]
        {
            new ClickAction { PressMs = 80, DelayBeforeMs = 0 },
            new DelayAction { DurationMs = 200, DelayBeforeMs = 100 },
            new DragAction { DurationMs = 300, DelayBeforeMs = 50 },
        };

        var segments = TimelineMath.Build(actions);

        Assert.Equal(3, segments.Count);
        Assert.Equal(0, segments[0].StartMs);
        Assert.Equal(80, segments[0].EndMs);
        Assert.Equal(80, segments[1].StartMs);
        Assert.Equal(80 + 100 + 200, segments[1].EndMs);
        Assert.Equal(380, segments[2].StartMs);
        Assert.Equal(730, segments[2].EndMs);
        Assert.Equal(730, TimelineMath.TotalDuration(actions));
    }

    [Fact]
    public void Click_RepeatCount_ExtendsDuration()
    {
        var click = new ClickAction { PressMs = 100, RepeatIntervalMs = 50, RepeatCount = 3 };
        // 3 次点击 + 2 段间隔 = 3*100 + 2*50 = 400
        Assert.Equal(400, TimelineMath.GetDuration(click));
    }

    [Fact]
    public void SplitClick_DownMode_IgnoresRepeatAndPressBlock()
    {
        var down = new ClickAction { Mode = ClickMode.Down, PressMs = 999, RepeatCount = 5 };
        Assert.Equal(999, TimelineMath.GetDuration(down));
    }

    [Fact]
    public void NegativeValues_AreClampedToZero()
    {
        var actions = new ActionBase[]
        {
            new DelayAction { DurationMs = -100, DelayBeforeMs = -50 },
            new WheelAction { Delta = 120, Steps = -3, IntervalMs = -10 },
        };
        var segments = TimelineMath.Build(actions);
        Assert.All(segments, s => Assert.True(s.DurationMs >= 0));
        Assert.All(segments, s => Assert.True(s.EndMs >= s.StartMs));
    }

    [Fact]
    public void EmptySequence_ReturnsZero()
    {
        Assert.Empty(TimelineMath.Build([]));
        Assert.Equal(0, TimelineMath.TotalDuration([]));
    }

    [Fact]
    public void DisabledActions_AreStillSegments_UIUsesEnabledFlag()
    {
        // 时间轴展示全部动作；是否执行由引擎按 Enabled 判断。
        var actions = new ActionBase[] { new ClickAction { PressMs = 50, Enabled = false } };
        Assert.Single(TimelineMath.Build(actions));
    }
}
