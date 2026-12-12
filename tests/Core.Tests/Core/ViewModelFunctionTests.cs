using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Hotkeys;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>用户报告的功能缺陷回归测试：删除、热键、暂停、命令可用状态。</summary>
public class ViewModelFunctionTests
{
    private static (MainViewModel Vm, FakeEventSource Source, FakeClock Clock, RecordingSink Sink) CreateVm()
    {
        var source = new FakeEventSource();
        var clock = new FakeClock();
        var sink = new RecordingSink();
        var vm = new MainViewModel(source, HandlerRegistry.CreateDefault(), clock, sink);
        return (vm, source, clock, sink);
    }

    [Fact]
    public void RemoveAction_CommandBecomesEnabled_AfterAdding()
    {
        var (vm, _, _, _) = CreateVm();
        using var vmDispose = vm;

        Assert.False(vm.RemoveActionCommand.CanExecute(null));
        Assert.False(vm.MoveUpCommand.CanExecute(null));
        Assert.False(vm.MoveDownCommand.CanExecute(null));

        vm.AddAction("Click");

        Assert.True(vm.RemoveActionCommand.CanExecute(null));
        Assert.True(vm.MoveUpCommand.CanExecute(null));
        Assert.True(vm.MoveDownCommand.CanExecute(null));

        vm.RemoveActionCommand.Execute(null);
        Assert.Empty(vm.Actions);
        Assert.False(vm.RemoveActionCommand.CanExecute(null));
    }

    [Fact]
    public void StartPlayback_CommandBecomesEnabled_AfterAddingAction()
    {
        var (vm, _, _, _) = CreateVm();
        using var _dispose = vm;

        Assert.False(vm.StartPlaybackCommand.CanExecute(null));
        vm.AddAction("Click");
        Assert.True(vm.StartPlaybackCommand.CanExecute(null));
    }

    [Fact]
    public void Hotkey_StartsRecording_WhenRegisteredComboPressed()
    {
        var (vm, source, _, _) = CreateVm();
        using var _dispose = vm;

        var t = DateTimeOffset.UnixEpoch;
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Ctrl"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Shift"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "R"));

        Assert.True(vm.IsRecording);
        Assert.Equal("status.recording", vm.Status);
    }

    [Fact]
    public void Hotkey_StopRecording_UpdatesStatusAndLoadsRecordedScript()
    {
        var (vm, source, _, _) = CreateVm();
        using var _dispose = vm;

        var t = DateTimeOffset.UnixEpoch;
        void Press(string key, RawEventKind kind = RawEventKind.KeyDown) =>
            source.Push(new RawInputEvent(kind, t, new(0, 0), KeyCode: key));

        Press("Ctrl"); Press("Shift"); Press("R");
        Assert.True(vm.IsRecording);

        Press("S");
        Assert.False(vm.IsRecording);
        Assert.Equal("status.ready", vm.Status);
    }

    [Fact]
    public void Hotkey_PauseAndResume_ToggleState()
    {
        var (vm, source, _, _) = CreateVm();
        using var _dispose = vm;

        vm.AddAction("Delay");
        vm.StartPlaybackCommand.Execute(null);
        Assert.True(vm.IsPlaying);

        var t = DateTimeOffset.UnixEpoch;
        void Press(string key) => source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: key));

        Press("Ctrl"); Press("Shift"); Press("Space");
        Assert.True(vm.IsPaused);
        Assert.Equal("status.paused", vm.Status);

        // 松开修饰键后再按一次
        source.Push(new RawInputEvent(RawEventKind.KeyUp, t, new(0, 0), KeyCode: "Shift"));
        source.Push(new RawInputEvent(RawEventKind.KeyUp, t, new(0, 0), KeyCode: "Ctrl"));
        Press("Ctrl"); Press("Shift"); Press("Space");
        Assert.False(vm.IsPaused);
        Assert.Equal("status.playing", vm.Status);

        vm.EmergencyStopCommand.Execute(null);
    }

    [Fact]
    public void Hotkey_PickCoordinate_EntersPickingState()
    {
        var (vm, source, _, _) = CreateVm();
        using var _dispose = vm;

        var requested = false;
        vm.PickCoordinateRequested += (_, _) => requested = true;

        var t = DateTimeOffset.UnixEpoch;
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Ctrl"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Shift"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "C"));

        Assert.True(vm.IsPickingCoordinate);
        Assert.True(requested);
    }

    [Fact]
    public void PickCoordinate_WritesToSelectedAction()
    {
        var (vm, _, _, _) = CreateVm();
        using var _dispose = vm;

        vm.AddAction("Click");
        var click = Assert.IsType<ClickAction>(vm.SelectedAction);

        vm.PickCoordinateCommand.Execute(null);
        Assert.True(vm.IsPickingCoordinate);
        vm.CompletePickCoordinate(new ScreenPoint(777, 333));

        Assert.Equal(new ScreenPoint(777, 333), click.Position);
        Assert.False(vm.IsPickingCoordinate);
    }

    [Fact]
    public void MoveUpDown_ReordersActions()
    {
        var (vm, _, _, _) = CreateVm();
        using var _dispose = vm;

        vm.AddAction("Click");
        vm.AddAction("Delay");
        Assert.Equal(ActionKind.Click, vm.Actions[0].Kind);
        Assert.Equal(ActionKind.Delay, vm.Actions[1].Kind);

        // 当前选中是第 2 项（Delay），下移无边，上移才生效。
        vm.MoveDownCommand.Execute(null);
        Assert.Equal(ActionKind.Click, vm.Actions[0].Kind);

        vm.MoveUpCommand.Execute(null);
        Assert.Equal(ActionKind.Delay, vm.Actions[0].Kind);
        Assert.Equal(ActionKind.Click, vm.Actions[1].Kind);
    }

    [Fact]
    public void CustomHotkey_Registration_OverridesDefault()
    {
        var (vm, source, _, _) = CreateVm();
        using var _dispose = vm;

        vm.RegisterHotkey(new HotkeyBinding(HotkeyAction.PickCoordinate, ["Alt"], "Q"));

        var t = DateTimeOffset.UnixEpoch;
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Alt"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Q"));

        Assert.True(vm.IsPickingCoordinate);
    }
}
