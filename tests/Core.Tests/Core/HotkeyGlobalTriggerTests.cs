using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Hotkeys;
using MouseAutomator.Platform.Windows.Input;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 全局热键回归：必须用「钩子上报的真实虚拟键码」走一遍，
/// 而不是直接塞 "Ctrl" 字符串——之前的测试就是这么绕过根因的，
/// 导致 Ctrl/Shift 实际变成 VK_162/VK_160、所有组合键全哑。
/// </summary>
public class HotkeyGlobalTriggerTests
{
    private static RawInputEvent Key(RawEventKind kind, int vk) =>
        new(kind, DateTimeOffset.UnixEpoch, new(0, 0), KeyCode: KeyNames.FromVirtualKey(vk));

    [Fact]
    public void KeyNames_MapsLeftAndRightModifierVkCodes()
    {
        // 低级键盘钩子上报的是左右分开的码，不是 0x10/0x11/0x12
        Assert.Equal("Shift", KeyNames.FromVirtualKey(0xA0)); // VK_LSHIFT
        Assert.Equal("Shift", KeyNames.FromVirtualKey(0xA1)); // VK_RSHIFT
        Assert.Equal("Ctrl", KeyNames.FromVirtualKey(0xA2));  // VK_LCONTROL
        Assert.Equal("Ctrl", KeyNames.FromVirtualKey(0xA3));  // VK_RCONTROL
        Assert.Equal("Alt", KeyNames.FromVirtualKey(0xA4));   // VK_LMENU
        Assert.Equal("Alt", KeyNames.FromVirtualKey(0xA5));   // VK_RMENU
        Assert.Equal("Win", KeyNames.FromVirtualKey(0x5B));   // VK_LWIN

        // 通用码仍然可用
        Assert.Equal("Ctrl", KeyNames.FromVirtualKey(0x11));
    }

    [Fact]
    public void GlobalHotkey_Fires_WhenModifiersComeFromRealHookVkCodes()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        var fired = new List<HotkeyAction>();
        manager.HotkeyPressed += (_, action) => fired.Add(action);
        manager.Start();

        manager.Register(new HotkeyBinding(HotkeyAction.StartRecording, ["Ctrl", "Shift"], "R"));

        // 真实顺序：先按住左 Ctrl、左 Shift，再按 R
        source.Push(Key(RawEventKind.KeyDown, 0xA2));
        source.Push(Key(RawEventKind.KeyDown, 0xA0));
        source.Push(Key(RawEventKind.KeyDown, 0x52)); // 'R'

        Assert.Equal([HotkeyAction.StartRecording], fired);
    }

    [Fact]
    public void GlobalHotkey_DoesNotFire_WhenOnlyMainKeyPressed()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        var fired = new List<HotkeyAction>();
        manager.HotkeyPressed += (_, action) => fired.Add(action);
        manager.Start();

        manager.Register(new HotkeyBinding(HotkeyAction.EmergencyStop, ["Ctrl", "Shift"], "X"));

        source.Push(Key(RawEventKind.KeyDown, 0x58)); // 'X' 单独按下
        Assert.Empty(fired);
    }

    [Fact]
    public void GlobalHotkey_ReleasesCorrectly_WhenRightCtrlUsed()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        var fired = new List<HotkeyAction>();
        manager.HotkeyPressed += (_, action) => fired.Add(action);
        manager.Start();

        manager.Register(new HotkeyBinding(HotkeyAction.StartPlayback, ["Ctrl"], "P"));

        // 右 Ctrl 也要能触发
        source.Push(Key(RawEventKind.KeyDown, 0xA3));
        source.Push(Key(RawEventKind.KeyDown, 0x50)); // 'P'
        Assert.Equal([HotkeyAction.StartPlayback], fired);

        // 松开后不应再触发
        fired.Clear();
        source.Push(Key(RawEventKind.KeyUp, 0xA3));
        source.Push(Key(RawEventKind.KeyDown, 0x50));
        Assert.Empty(fired);
    }



    [Fact]
    public void FunctionKeys_RoundTrip_BetweenHookNameAndInjection()
    {
        // 钩子把 F5(0x74) 报成 "F5"，注入侧必须能还原回 0x74，否则回放会抛「不支持的键码」。
        Assert.Equal("F5", KeyNames.FromVirtualKey(0x74));
        Assert.Equal(0x74, MouseAutomator.Platform.Windows.Input.WindowsInputSink.ResolveVirtualKey("F5"));

        // 旧录制数据里存的是 "VK_116"，仍要能回放。
        Assert.Equal(0x74, MouseAutomator.Platform.Windows.Input.WindowsInputSink.ResolveVirtualKey("VK_116"));
    }

    [Fact]
    public void FullChain_HookEvent_ReachesMainViewModelCommand()
    {
        // 端到端（除原生钩子本身）：钩子事件 → HotkeyManager → MainViewModel 命令。
        // 用真实虚拟键码走 KeyNames，才会暴露「修饰键映射缺失」这类问题。
        var source = new FakeEventSource();
        var vm = new MainViewModel(source, HandlerRegistry.CreateDefault(), new FakeClock(), new RecordingSink());

        try
        {
            Assert.False(vm.IsPickingCoordinate);

            source.Push(Key(RawEventKind.KeyDown, 0xA2)); // 左 Ctrl
            source.Push(Key(RawEventKind.KeyDown, 0xA0)); // 左 Shift
            source.Push(Key(RawEventKind.KeyDown, 0x43)); // 'C' → 默认绑定取点

            Assert.True(vm.IsPickingCoordinate);
        }
        finally
        {
            vm.CancelPickCoordinateCommand.Execute(null);
            vm.Dispose();
        }
    }

    [Fact]
    public void ModifierKey_IsRecognizedAsHotkeyEvent_ForRecordingFilter()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        manager.Start();
        manager.Register(new HotkeyBinding(HotkeyAction.StartRecording, ["Ctrl"], "R"));

        // 录制时按 Ctrl 不该被录成 KeyAction（否则回放会送来一个 Ctrl 按键动作）
        Assert.True(manager.IsHotkeyEvent(Key(RawEventKind.KeyDown, 0xA2)));
        Assert.True(manager.IsHotkeyEvent(Key(RawEventKind.KeyDown, 0xA0)));
        Assert.False(manager.IsHotkeyEvent(Key(RawEventKind.KeyDown, 0x41))); // 'A'
    }
}
