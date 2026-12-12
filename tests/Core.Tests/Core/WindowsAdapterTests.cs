using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Hotkeys;
using MouseAutomator.Platform.Windows.Input;
using Xunit;

namespace MouseAutomator.Tests.Core;

public class WindowsAdapterTests
{
    [Fact]
    public void WheelDelta_EncodedInHigh16Bits_WithCorrectSign()
    {
        var up = WindowsInputSink.EncodeWheelDelta(120);
        var down = WindowsInputSink.EncodeWheelDelta(-120);

        // 高 16 位为有符号增量：向上 0x0078，向下 0xFF88。
        Assert.Equal(0x00780000u, up);
        Assert.Equal(0xFF880000u, down);
        Assert.Equal(120, (short)(up >> 16));
        Assert.Equal(-120, (short)(down >> 16));
    }

    [Fact]
    public void VirtualKey_Resolve_HandlesModifiersAndLetters()
    {
        Assert.Equal((ushort)0x11, WindowsInputSink.ResolveVirtualKey("Ctrl"));
        Assert.Equal((ushort)0x10, WindowsInputSink.ResolveVirtualKey("shift"));
        Assert.Equal((ushort)'A', WindowsInputSink.ResolveVirtualKey("a"));
        Assert.Equal((ushort)'7', WindowsInputSink.ResolveVirtualKey("7"));
        Assert.Throws<ArgumentException>(() => WindowsInputSink.ResolveVirtualKey("不存在的键"));
    }

    [Fact]
    public void KeyNames_RoundTrip_MatchesVirtualKeyMapping()
    {
        Assert.Equal("Ctrl", KeyNames.FromVirtualKey(0x11));
        Assert.Equal("A", KeyNames.FromVirtualKey('A'));
        Assert.Equal("5", KeyNames.FromVirtualKey('5'));
        Assert.Equal("VK_999", KeyNames.FromVirtualKey(999));
    }

    [Fact]
    public void Hotkey_ComboKeys_AreCaseInsensitive()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        var fired = new List<HotkeyAction>();
        manager.HotkeyPressed += (_, action) => fired.Add(action);
        manager.Register(new HotkeyBinding(HotkeyAction.EmergencyStop, ["Ctrl", "Shift"], "Q"));
        manager.Start();

        var t = DateTimeOffset.UnixEpoch;
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Ctrl"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Shift"));
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "Q"));

        Assert.Equal([HotkeyAction.EmergencyStop], fired);
    }

    [Fact]
    public void Hotkey_WrongCombo_DoesNotFire()
    {
        var source = new FakeEventSource();
        using var manager = new HotkeyManager(source);
        var fired = new List<HotkeyAction>();
        manager.HotkeyPressed += (_, action) => fired.Add(action);
        manager.Register(new HotkeyBinding(HotkeyAction.PickCoordinate, ["Ctrl"], "P"));
        manager.Start();

        var t = DateTimeOffset.UnixEpoch;
        source.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "P"));

        Assert.Empty(fired);
    }
}
