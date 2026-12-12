using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 拖拽期间必须挂起重绘：否则每次改延时都会重建时间轴、
/// 销毁正在拖的元素，鼠标捕获丢失，拖拽被中途打断。
/// </summary>
public class TimelineSuspendRebuildTests
{
    private static (MainViewModel Vm, TimelineViewModel Timeline, List<int> Renders) Create()
    {
        var source = new FakeEventSource();
        var vm = new MainViewModel(source, HandlerRegistry.CreateDefault(), new FakeClock(), new RecordingSink());
        var timeline = new TimelineViewModel(vm);

        var renders = new List<int>();
        timeline.ModelChanged += (_, _) => renders.Add(timeline.Blocks.Count);

        return (vm, timeline, renders);
    }

    [Fact]
    public void DuringDrag_ActionChange_DoesNotRaiseRender()
    {
        var (vm, timeline, renders) = Create();
        using var _ = vm;
        using var __ = timeline;

        vm.AddAction("Delay");
        renders.Clear();

        timeline.BeginDrag();

        // 模拟拖拽：直接改模型，会触发 ActionsChanged
        vm.Actions[0].DelayBeforeMs = 500;

        Assert.Empty(renders); // 拖拽期间一次都不能重绘
    }

    [Fact]
    public void DuringDrag_SelectionChange_DoesNotRaiseRender()
    {
        var (vm, timeline, renders) = Create();
        using var _ = vm;
        using var __ = timeline;

        vm.AddAction("Delay");
        vm.AddAction("Click");
        renders.Clear();

        timeline.BeginDrag();
        timeline.Select(timeline.Blocks[1]);

        Assert.Empty(renders); // MouseDown 里的 Select 不能触发重绘
    }

    [Fact]
    public void AfterEndDrag_PendingRebuildHappensOnce()
    {
        var (vm, timeline, renders) = Create();
        using var _ = vm;
        using var __ = timeline;

        vm.AddAction("Delay");
        renders.Clear();

        timeline.BeginDrag();
        vm.Actions[0].DelayBeforeMs = 100;
        vm.Actions[0].DelayBeforeMs = 200;
        vm.Actions[0].DelayBeforeMs = 300; // 多次变更只应补一次
        Assert.Empty(renders);

        timeline.EndDrag();

        Assert.Single(renders); // 松开后补一次重绘
    }

    [Fact]
    public void WithoutDrag_RebuildWorksNormally()
    {
        var (vm, timeline, renders) = Create();
        using var _ = vm;
        using var __ = timeline;

        renders.Clear();
        vm.AddAction("Click");

        Assert.NotEmpty(renders); // 非拖拽状态下增删动作照常重绘
    }

    [Fact]
    public void EndDrag_WithoutPending_DoesNotRenderExtra()
    {
        var (vm, timeline, renders) = Create();
        using var _ = vm;
        using var __ = timeline;

        renders.Clear();
        timeline.BeginDrag();
        timeline.EndDrag();

        Assert.Empty(renders); // 没有积压就不额外重绘
    }

    [Fact]
    public void PropertyChange_RendersExactlyOnce_NotTwice()
    {
        var (vm, timeline, renders) = Create();
        using var _ = vm;
        using var __ = timeline;

        vm.AddAction("Delay");
        renders.Clear();

        vm.Actions[0].DelayBeforeMs = 123;

        // 只能有一次重绘：TimelineViewModel 自身监听属性变化，
        // 外部（MainWindow）不得再重复订阅 ActionsChanged→Rebuild。
        Assert.Single(renders);
    }

    [Fact]
    public void RemovingAction_UnsubscribesPropertyListener()
    {
        var (vm, timeline, renders) = Create();
        using var _ = vm;
        using var __ = timeline;

        vm.AddAction("Delay");
        var action = vm.Actions[0];
        vm.RemoveActions([action]);
        renders.Clear();

        // 已移除的动作再改属性，不应再触发时间轴重绘（防止监听泄漏）
        action.DelayBeforeMs = 999;

        Assert.Empty(renders);
    }

    [Fact]
    public void BlockLeft_MatchesExecutionStart_TimesPxPerMs()
    {
        var (vm, timeline, _) = Create();
        using var _d = vm;
        using var __ = timeline;

        vm.AddAction("Delay");
        vm.Actions[0].DelayBeforeMs = 250;
        vm.Actions[0].SetDurationMs(100);
        timeline.Rebuild();

        var block = timeline.Blocks[0];
        Assert.Equal(250, block.ExecutionStartMs);

        // 左边界必须按「执行开始时刻」定位（含延时），这是拖拽方向正确的关键。
        Assert.Equal(250 * timeline.PxPerMs, block.Left, 3);

        // 宽度有 26px 下限保护，100ms 对应 12px 会被抬到 26px。
        Assert.Equal(Math.Max(26, 100 * timeline.PxPerMs), block.Width, 3);
    }
}
