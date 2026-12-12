using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Hotkeys;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>热键表格捕获与重绑的回归测试。</summary>
public class HotkeyCaptureTests
{
    [Fact]
    public void Format_OrdersModifiersConsistently()
    {
        Assert.Equal("Ctrl+Shift+R", HotkeyCombo.Format(["Shift", "Ctrl"], "R"));
        Assert.Equal("Ctrl+Shift+R", HotkeyCombo.Format(["Ctrl", "Shift"], "R"));
    }

    [Fact]
    public void Format_AllModifiers_CtrlShiftAlt()
    {
        Assert.Equal("Ctrl+Shift+Alt+Q", HotkeyCombo.Format(["Alt", "Shift", "Ctrl"], "Q"));
    }

    [Fact]
    public void Format_NoModifier_ReturnsMainKeyOnly()
    {
        Assert.Equal("F8", HotkeyCombo.Format([], "F8"));
    }

    [Fact]
    public void Format_IgnoresNonModifierNoise()
    {
        Assert.Equal("Ctrl+X", HotkeyCombo.Format(["Ctrl", "R"], "X"));
    }

    [Fact]
    public void Create_FromBooleans_ProducesOrderedBinding()
    {
        var binding = HotkeyCombo.Create(HotkeyAction.EmergencyStop, ctrl: true, shift: false, alt: true, "X");

        Assert.Equal(HotkeyAction.EmergencyStop, binding.Action);
        Assert.Equal(["Ctrl", "Alt"], binding.Modifiers);
        Assert.Equal("X", binding.Key);
        Assert.Equal("Ctrl+Alt+X", HotkeyCombo.Format(binding.Modifiers, binding.Key));
    }

    [Fact]
    public void IsUsable_RejectsModifierOnlyAndEmpty()
    {
        Assert.False(HotkeyCombo.IsUsable(new HotkeyBinding(HotkeyAction.PickCoordinate, ["Ctrl"], "Ctrl")));
        Assert.False(HotkeyCombo.IsUsable(new HotkeyBinding(HotkeyAction.PickCoordinate, ["Ctrl"], "  ")));
        Assert.True(HotkeyCombo.IsUsable(new HotkeyBinding(HotkeyAction.PickCoordinate, ["Ctrl"], "C")));
    }

    [Fact]
    public void Register_RebindRemovesOldCombo_NoDuplicateTriggers()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        var fired = new List<HotkeyAction>();
        manager.HotkeyPressed += (_, a) => fired.Add(a);
        manager.Start();

        manager.Register(new HotkeyBinding(HotkeyAction.StartRecording, ["Ctrl"], "R"));
        manager.Register(new HotkeyBinding(HotkeyAction.StartRecording, ["Alt"], "Q")); // 重绑

        var t = DateTimeOffset.UnixEpoch;

        // 旧组合键应失效
        fired.Clear();
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Ctrl"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "R"));
        Assert.Empty(fired);

        // 新组合键应生效
        source.Push(new RawInputEvent(RawEventKind.KeyUp, t, new(0, 0), KeyCode: "Ctrl"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Alt"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Q"));
        Assert.Equal([HotkeyAction.StartRecording], fired);
    }

    [Fact]
    public void Unregister_OnlyRemovesTargetAction()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        manager.Register(new HotkeyBinding(HotkeyAction.StartRecording, ["Ctrl"], "R"));
        manager.Register(new HotkeyBinding(HotkeyAction.StartPlayback, ["Ctrl"], "P"));

        manager.Unregister(HotkeyAction.StartRecording);

        Assert.Equal(string.Empty, manager.Describe(HotkeyAction.StartRecording));
        Assert.Equal("Ctrl+P", manager.Describe(HotkeyAction.StartPlayback));
    }

    [Fact]
    public void Describe_ReturnsFormattedCombo()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        manager.Register(new HotkeyBinding(HotkeyAction.EmergencyStop, ["Shift", "Ctrl"], "X"));

        Assert.Equal("Ctrl+Shift+X", manager.Describe(HotkeyAction.EmergencyStop));
    }

    [Fact]
    public void Rebind_ThroughViewModel_ClearsOldAndApplies()
    {
        var source = new FakeEventSource();
        var vm = new MainViewModel(source, HandlerRegistry.CreateDefault(), new FakeClock(), new RecordingSink());
        using var _ = vm;

        Assert.Equal("Ctrl+Shift+R", vm.DescribeHotkey(HotkeyAction.StartRecording));

        vm.RegisterHotkey(new HotkeyBinding(HotkeyAction.StartRecording, ["Alt"], "F1"));

        Assert.Equal("Alt+F1", vm.DescribeHotkey(HotkeyAction.StartRecording));
    }
}
