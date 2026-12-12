using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>录制时动作列表必须实时增长（用户反馈「录制中编辑区不显示操作」）。</summary>
public class RecordingLiveViewTests
{
    private static (MainViewModel Vm, FakeEventSource Source) Create()
    {
        var source = new FakeEventSource();
        var vm = new MainViewModel(source, HandlerRegistry.CreateDefault(), new FakeClock(), new RecordingSink());
        return (vm, source);
    }

    [Fact]
    public void StartRecording_ClearsExistingActions()
    {
        var (vm, _) = Create();
        using var _d = vm;
        vm.AddAction("Click");
        Assert.Single(vm.Actions);

        vm.StartRecordingCommand.Execute(null);

        Assert.Empty(vm.Actions); // 新一次录制不叠加旧内容
        Assert.True(vm.IsRecording);
    }

    [Fact]
    public void Recording_AppendsActionsToUi_InRealTime()
    {
        var (vm, source) = Create();
        using var _d = vm;
        vm.StartRecordingCommand.Execute(null);

        var t = DateTimeOffset.UnixEpoch;

        // 一次按键应立刻出现在列表里，而不必等停止录制
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "A"));
        Assert.Single(vm.Actions);
        Assert.IsType<KeyAction>(vm.Actions[0]);

        source.Push(new RawInputEvent(RawEventKind.Wheel, t, new(3, 4), WheelDelta: 120));
        Assert.Equal(2, vm.Actions.Count);
        Assert.IsType<WheelAction>(vm.Actions[1]);

        source.Push(new RawInputEvent(RawEventKind.MouseDown, t, new(9, 9), MouseButton.Left));
        source.Push(new RawInputEvent(RawEventKind.MouseUp, t.AddMilliseconds(20), new(9, 9), MouseButton.Left));
        Assert.Equal(3, vm.Actions.Count);
        Assert.IsType<ClickAction>(vm.Actions[2]);
    }

    [Fact]
    public void StopRecording_DoesNotDuplicateActions()
    {
        var (vm, source) = Create();
        using var _d = vm;
        vm.StartRecordingCommand.Execute(null);

        source.Push(new RawInputEvent(RawEventKind.KeyDown, DateTimeOffset.UnixEpoch, new(0, 0), KeyCode: "A"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, DateTimeOffset.UnixEpoch, new(0, 0), KeyCode: "B"));
        Assert.Equal(2, vm.Actions.Count);

        vm.StopRecordingCommand.Execute(null);

        // 停止后必须还是 2 条，不能因为重新载入脚本而翻倍
        Assert.Equal(2, vm.Actions.Count);
        Assert.False(vm.IsRecording);
    }

    [Fact]
    public void Recording_ThenStop_ThenRecordAgain_StartsFresh()
    {
        var (vm, source) = Create();
        using var _d = vm;

        vm.StartRecordingCommand.Execute(null);
        source.Push(new RawInputEvent(RawEventKind.KeyDown, DateTimeOffset.UnixEpoch, new(0, 0), KeyCode: "A"));
        vm.StopRecordingCommand.Execute(null);
        Assert.Single(vm.Actions);

        vm.StartRecordingCommand.Execute(null);
        Assert.Empty(vm.Actions); // 第二轮从空白开始

        source.Push(new RawInputEvent(RawEventKind.KeyDown, DateTimeOffset.UnixEpoch, new(0, 0), KeyCode: "B"));
        Assert.Single(vm.Actions);
        Assert.Equal("B", Assert.IsType<KeyAction>(vm.Actions[0]).KeyCode);
    }

    [Fact]
    public void Recorder_IgnoresHotkeyCombinations_NotPollutingActions()
    {
        var (vm, source) = Create();
        using var _d = vm;
        vm.StartRecordingCommand.Execute(null);

        var t = DateTimeOffset.UnixEpoch;
        // Ctrl+Shift+C 是取点热键，不应被录成动作
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Ctrl"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Shift"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "C"));

        Assert.Empty(vm.Actions);
    }
}
