using System.Runtime.InteropServices;
using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Models;
using static MouseAutomator.Platform.Windows.Input.NativeMethods;

namespace MouseAutomator.Platform.Windows.Input;

/// <summary>基于 SendInput 的输入注入。struct size 用运行时计算，兼容 x86/x64。</summary>
public sealed class WindowsInputSink : IInputSink
{
    private static readonly int InputSize = Marshal.SizeOf<INPUT>();
    private readonly VirtualScreen _screen;

    public WindowsInputSink()
    {
        _screen = Dpi.GetVirtualScreen();
    }

    /// <summary>注入时重新取样虚拟屏幕，支持运行中分辨率变化。</summary>
    public WindowsInputSink(VirtualScreen screen)
    {
        _screen = screen;
    }

    public void MoveTo(ScreenPoint point)
    {
        var (nx, ny) = Dpi.ToNormalized(point, _screen);
        Send(CreateMouseInput(nx, ny, AbsoluteMoveFlags));
    }

    /// <summary>
    /// 绝对移动的标志组合。必须带 MOUSEEVENTF_VIRTUALDESK：
    /// 归一化用的是虚拟屏幕，若按默认「主显示器」解释，多显示器下会整体偏移
    /// （主屏上的点表现为右移 + 上移）。
    /// </summary>
    public const uint AbsoluteMoveFlags =
        MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK;

    public void MouseDown(MouseButton button)
    {
        var flag = button switch
        {
            MouseButton.Left => MOUSEEVENTF_LEFTDOWN,
            MouseButton.Right => MOUSEEVENTF_RIGHTDOWN,
            MouseButton.Middle => MOUSEEVENTF_MIDDLEDOWN,
            _ => throw new ArgumentOutOfRangeException(nameof(button), "不支持的鼠标按键"),
        };
        Send(CreateMouseInput(0, 0, flag));
    }

    public void MouseUp(MouseButton button)
    {
        var flag = button switch
        {
            MouseButton.Left => MOUSEEVENTF_LEFTUP,
            MouseButton.Right => MOUSEEVENTF_RIGHTUP,
            MouseButton.Middle => MOUSEEVENTF_MIDDLEUP,
            _ => throw new ArgumentOutOfRangeException(nameof(button), "不支持的鼠标按键"),
        };
        Send(CreateMouseInput(0, 0, flag));
    }

    public void KeyDown(string keyCode) => SendKey(keyCode, keyUp: false);

    public void KeyUp(string keyCode) => SendKey(keyCode, keyUp: true);

    public void Wheel(int delta)
    {
        // MOUSEEVENTF_WHEEL 要求增量放在 mouseData 高 16 位；>0 向上、<0 向下。
        Send(CreateMouseInput(0, 0, MOUSEEVENTF_WHEEL, EncodeWheelDelta(delta)));
    }

    /// <summary>将滚轮增量编码到 mouseData 高 16 位，供测试直接验证方向。</summary>
    public static uint EncodeWheelDelta(int delta) => unchecked((uint)delta << 16);

    private static INPUT CreateMouseInput(int dx, int dy, uint flags, uint mouseData = 0)
    {
        return new INPUT
        {
            Type = INPUT_MOUSE,
            U = new InputUnion
            {
                Mi = new MOUSEINPUT
                {
                    Dx = dx,
                    Dy = dy,
                    MouseData = mouseData,
                    DwFlags = flags,
                    Time = 0,
                    DwExtraInfo = IntPtr.Zero,
                },
            },
        };
    }

    private static void SendKey(string keyCode, bool keyUp)
    {
        if (string.IsNullOrWhiteSpace(keyCode))
        {
            throw new ArgumentException("键码不能为空", nameof(keyCode));
        }

        // 支持 "Ctrl" / "Shift" / "Alt" 等修饰键名，其余按单字符虚拟键处理。
        var vk = ResolveVirtualKey(keyCode);
        Send(new INPUT
        {
            Type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                Ki = new KEYBDINPUT
                {
                    WVk = vk,
                    WScan = 0,
                    DwFlags = keyUp ? KEYEVENTF_KEYUP : 0,
                    Time = 0,
                    DwExtraInfo = IntPtr.Zero,
                },
            },
        });
    }

    /// <summary>常见键名映射；单字符自动取大写 ASCII 作为虚拟键。</summary>
    public static ushort ResolveVirtualKey(string keyCode)
    {
        var text = keyCode.Trim().ToUpperInvariant();

        // F1–F24
        if (text.Length >= 2 && text[0] == 'F' && int.TryParse(text[1..], out var fn)
            && fn >= 1 && fn <= 24)
        {
            return (ushort)(0x70 + fn - 1);
        }

        // 兼容旧录制数据：那时未映射的键会存成 "VK_116" 这种形式，直接还原数字即可。
        if (text.StartsWith("VK_", StringComparison.Ordinal) && int.TryParse(text[3..], out var vkNumber)
            && vkNumber > 0 && vkNumber <= 0xFF)
        {
            return (ushort)vkNumber;
        }

        return text switch
        {
            "CTRL" or "CONTROL" => (ushort)0x11,
            "SHIFT" => (ushort)0x10,
            "ALT" => (ushort)0x12,
            "WIN" => (ushort)0x5B,
            "ENTER" => (ushort)0x0D,
            "ESC" or "ESCAPE" => (ushort)0x1B,
            "SPACE" => (ushort)0x20,
            "TAB" => (ushort)0x09,
            "BACKSPACE" => (ushort)0x08,
            "DELETE" => (ushort)0x2E,
            "INSERT" => (ushort)0x2D,
            "HOME" => (ushort)0x24,
            "END" => (ushort)0x23,
            "PAGEUP" or "PGUP" => (ushort)0x21,
            "PAGEDOWN" or "PGDN" => (ushort)0x22,
            "UP" => (ushort)0x26,
            "DOWN" => (ushort)0x28,
            "LEFT" => (ushort)0x25,
            "RIGHT" => (ushort)0x27,
            var s when s.Length == 1 && s[0] >= 'A' && s[0] <= 'Z' => (ushort)s[0],
            var s when s.Length == 1 && s[0] >= '0' && s[0] <= '9' => (ushort)s[0],
            _ => throw new ArgumentException($"不支持的键码：{keyCode}", nameof(keyCode)),
        };
    }

    private static void Send(INPUT input)
    {
        var sent = SendInput(1, [input], InputSize);
        if (sent == 0)
        {
            throw new InvalidOperationException($"SendInput 失败，Win32 错误码 {Marshal.GetLastWin32Error()}");
        }
    }
}
