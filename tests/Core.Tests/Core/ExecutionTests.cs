using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using MouseAutomator.Core.Storage;
using Xunit;

namespace MouseAutomator.Tests.Core;

public class ExecutionTests
{
    private static PlaybackEngine CreateEngine(IClock clock) =>
        new(HandlerRegistry.CreateDefault(), clock);

    [Fact]
    public async Task Click_PressMs_OnlyUsedInClickMode()
    {
        var script = new Script
        {
            Actions =
            [
                new ClickAction { Position = new(10, 20), Button = MouseButton.Left, Mode = ClickMode.Click, PressMs = 80 },
                new ClickAction { Position = new(30, 40), Button = MouseButton.Right, Mode = ClickMode.Down, PressMs = 500 },
                new ClickAction { Position = new(50, 60), Button = MouseButton.Right, Mode = ClickMode.Up, PressMs = 500 },
            ],
        };
        var sink = new RecordingSink();
        var clock = new FakeClock();

        await CreateEngine(clock).RunAsync(script, sink);

        Assert.Equal("M:10,20|D:Left|U:Left|M:30,40|D:Right|M:50,60|U:Right", sink.Trace);
        // 只有 Click 模式产生 80ms 等待；Down/Up 拆分模式的 PressMs 被忽略。
        Assert.Contains(TimeSpan.FromMilliseconds(80), clock.Delays);
        Assert.DoesNotContain(TimeSpan.FromMilliseconds(500), clock.Delays);
    }

    [Fact]
    public async Task Click_RepeatCount_ProducesMultiplePresses()
    {
        var script = new Script
        {
            Actions =
            [
                new ClickAction
                {
                    Position = new(100, 100),
                    RepeatCount = 3,
                    RepeatIntervalMs = 50,
                    PressMs = 0,
                },
            ],
        };
        var sink = new RecordingSink();

        await CreateEngine(new FakeClock()).RunAsync(script, sink);

        Assert.Equal(6, sink.Calls.Count(c => c.StartsWith('D')) + sink.Calls.Count(c => c.StartsWith('U')));
        Assert.Equal(3, sink.Calls.Count(c => c == "D:Left"));
        Assert.Equal(3, sink.Calls.Count(c => c == "U:Left"));
    }

    [Fact]
    public async Task Drag_InterpolatesFromStartToEnd_PreservesDirection()
    {
        // 从 (100,100) 拖到 (200,50)：X 增大、Y 减小，验证正负号方向正确。
        var script = new Script
        {
            Actions =
            [
                new DragAction
                {
                    From = new(100, 100),
                    To = new(200, 50),
                    DurationMs = 32,
                    Button = MouseButton.Left,
                },
            ],
        };
        var sink = new RecordingSink();

        await CreateEngine(new FakeClock()).RunAsync(script, sink);

        var lastMove = sink.Calls.Last(c => c.StartsWith("M:"));
        Assert.Equal("M:200,50", lastMove);
        Assert.Equal("D:Left", sink.Calls[1]);
        Assert.Equal("U:Left", sink.Calls[^1]);
    }

    [Fact]
    public async Task Move_WithExplicitStart_InterpolatesCorrectly()
    {
        var script = new Script
        {
            Actions =
            [
                new MoveAction { From = new(0, 0), Target = new(100, 50), DurationMs = 32 },
            ],
        };
        var sink = new RecordingSink();

        await CreateEngine(new FakeClock()).RunAsync(script, sink);

        Assert.Equal("M:100,50", sink.Calls[^1]);
        Assert.Equal(3, sink.Calls.Count); // 2 步（32/16）+ 起点不算
    }

    [Fact]
    public async Task LoopCount_RespectsSerialExecution()
    {
        var script = new Script
        {
            LoopCount = 3,
            LoopIntervalMs = 100,
            Actions = [new ClickAction { Position = new(1, 1), PressMs = 0 }],
        };
        var sink = new RecordingSink();
        var clock = new FakeClock();

        await CreateEngine(clock).RunAsync(script, sink);

        Assert.Equal(3, sink.Calls.Count(c => c == "D:Left"));
        Assert.Equal(2, clock.Delays.Count(d => d == TimeSpan.FromMilliseconds(100)));
    }

    [Fact]
    public async Task LoopCount_Zero_MeansInfinite_StoppedByCancellation()
    {
        var script = new Script
        {
            LoopCount = 0,
            Actions = [new ClickAction { Position = new(1, 1), PressMs = 0 }],
        };
        var engine = CreateEngine(new FakeClock());
        using var cts = new CancellationTokenSource();
        var sink = new RecordingSink();
        cts.CancelAfter(TimeSpan.FromMilliseconds(200));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => engine.RunAsync(script, sink, externalToken: cts.Token));
    }

    [Fact]
    public async Task EmergencyStop_CancelsRunningPlayback()
    {
        var script = new Script
        {
            LoopCount = 0,
            Actions = [new ClickAction { Position = new(1, 1), PressMs = 10 }],
        };
        var engine = CreateEngine(new FakeClock());
        var sink = new RecordingSink();

        var task = engine.RunAsync(script, sink);
        await Task.Delay(30);
        engine.EmergencyStop();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.Equal(PlaybackState.Stopped, engine.State);
    }

    [Fact]
    public async Task SpeedMultiplier_ScalesDelays()
    {
        var script = new Script
        {
            SpeedMultiplier = 2.0,
            Actions = [new ClickAction { Position = new(1, 1), PressMs = 100, DelayBeforeMs = 200 }],
        };
        var clock = new FakeClock();

        await CreateEngine(clock).RunAsync(script, new RecordingSink());

        Assert.Contains(TimeSpan.FromMilliseconds(100), clock.Delays); // DelayBeforeMs 200/2
        Assert.Contains(TimeSpan.FromMilliseconds(50), clock.Delays);  // PressMs 100/2
    }

    [Fact]
    public async Task DisabledAction_IsSkipped()
    {
        var script = new Script
        {
            Actions =
            [
                new ClickAction { Position = new(1, 1), Enabled = false },
                new ClickAction { Position = new(2, 2) },
            ],
        };
        var sink = new RecordingSink();

        await CreateEngine(new FakeClock()).RunAsync(script, sink);

        Assert.Single(sink.Calls.Where(c => c.StartsWith("D")));
        Assert.Contains("M:2,2", sink.Trace);
        Assert.DoesNotContain("M:1,1", sink.Trace);
    }

    [Fact]
    public async Task Key_WithModifiers_PressesAndReleasesInOrder()
    {
        var script = new Script
        {
            Actions =
            [
                new KeyAction { KeyCode = "A", Modifiers = ["Ctrl", "Shift"], PressMs = 0 },
            ],
        };
        var sink = new RecordingSink();

        await CreateEngine(new FakeClock()).RunAsync(script, sink);

        Assert.Equal("KD:Ctrl|KD:Shift|KD:A|KU:A|KU:Shift|KU:Ctrl", sink.Trace);
    }

    [Fact]
    public async Task InvalidSpeed_Throws()
    {
        var script = new Script { SpeedMultiplier = 0 };
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => CreateEngine(new FakeClock()).RunAsync(script, new RecordingSink()));
    }

    [Fact]
    public async Task BusyEngine_Throws()
    {
        var engine = CreateEngine(new FakeClock());
        var script = new Script { LoopCount = 0, Actions = [new DelayAction { DurationMs = 100 }] };
        var task = engine.RunAsync(script, new RecordingSink());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => engine.RunAsync(script, new RecordingSink()));
        engine.EmergencyStop();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }
}
