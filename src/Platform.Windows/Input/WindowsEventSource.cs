using System.Runtime.InteropServices;
using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Models;
using static MouseAutomator.Platform.Windows.Input.NativeMethods;

namespace MouseAutomator.Platform.Windows.Input;

/// <summary>
/// 全局低级钩子事件源。钩子回调必须在有消息循环的线程上安装，
/// 因此 Start 启动专用线程并运行 GetMessage 循环。
/// </summary>
public sealed class WindowsEventSource : IEventSource
{
    private LowLevelHookProc? _mouseProc;
    private LowLevelHookProc? _keyboardProc;
    private IntPtr _mouseHook;
    private IntPtr _keyboardHook;
    private Thread? _thread;

    /// <summary>钩子线程的操作系统线程 id，用于投递 WM_QUIT。</summary>
    private volatile uint _threadId;
    private volatile bool _running;

    /// <summary>是否过滤掉本进程自身产生的输入，避免回放事件被再次录制。</summary>
    public bool FilterSelfInput { get; set; } = true;

    public event EventHandler<RawInputEvent>? InputOccurred;

    public void Start()
    {
        if (_running)
        {
            return;
        }

        _running = true;
        _thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "MouseAutomator.HookThread",
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;

        // 必须投递到**钩子线程自己**的队列：PostQuitMessage 只会给调用者线程发 WM_QUIT，
        // 从 UI 线程调用时钩子线程永远收不到，Join 只能干等超时（实测正好 2s 卡顿）。
        if (_threadId != 0)
        {
            PostThreadMessageW(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        }

        // 正常情况下几毫秒就退出；超时也不再挡着调用方，线程是后台线程，不会拖住进程。
        _thread?.Join(TimeSpan.FromMilliseconds(500));
        _thread = null;
        _threadId = 0;
    }

    private void MessageLoop()
    {
        // 线程自己的消息队列要等第一次 GetMessage 才建立，先记下线程 id 供 Stop 投递 WM_QUIT。
        _threadId = GetCurrentThreadId();

        var module = GetModuleHandle(null);
        _mouseProc = OnMouseEvent;
        _keyboardProc = OnKeyboardEvent;

        _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, module, 0);
        _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProc, module, 0);

        try
        {
            while (_running && GetMessageW(out var msg, IntPtr.Zero, 0, 0))
            {
                TranslateMessage(ref msg);
                DispatchMessageW(ref msg);
            }
        }
        finally
        {
            if (_mouseHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHook);
                _mouseHook = IntPtr.Zero;
            }

            if (_keyboardHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = IntPtr.Zero;
            }
        }
    }

    private IntPtr OnMouseEvent(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            var now = DateTimeOffset.UtcNow;
            var point = new ScreenPoint(data.Pt.X, data.Pt.Y);
            var kind = (int)wParam;

            var raw = kind switch
            {
                WM_MOUSEMOVE => new RawInputEvent(RawEventKind.MouseMove, now, point),
                WM_LBUTTONDOWN => new RawInputEvent(RawEventKind.MouseDown, now, point, MouseButton.Left),
                WM_LBUTTONUP => new RawInputEvent(RawEventKind.MouseUp, now, point, MouseButton.Left),
                WM_RBUTTONDOWN => new RawInputEvent(RawEventKind.MouseDown, now, point, MouseButton.Right),
                WM_RBUTTONUP => new RawInputEvent(RawEventKind.MouseUp, now, point, MouseButton.Right),
                WM_MBUTTONDOWN => new RawInputEvent(RawEventKind.MouseDown, now, point, MouseButton.Middle),
                WM_MBUTTONUP => new RawInputEvent(RawEventKind.MouseUp, now, point, MouseButton.Middle),
                WM_MOUSEWHEEL => new RawInputEvent(
                    RawEventKind.Wheel, now, point, WheelDelta: (short)((data.MouseData >> 16) & 0xFFFF)),
                _ => (RawInputEvent?)null,
            };

            if (raw is not null && (!FilterSelfInput || data.Flags == 0))
            {
                InputOccurred?.Invoke(this, raw);
            }
        }

        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr OnKeyboardEvent(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            var now = DateTimeOffset.UtcNow;
            var kind = (int)wParam;
            var key = KeyNames.FromVirtualKey((int)data.VkCode);

            var raw = kind switch
            {
                WM_KEYDOWN or WM_SYSKEYDOWN => new RawInputEvent(RawEventKind.KeyDown, now, Dpi.GetCursorPosition(), KeyCode: key),
                WM_KEYUP or WM_SYSKEYUP => new RawInputEvent(RawEventKind.KeyUp, now, Dpi.GetCursorPosition(), KeyCode: key),
                _ => (RawInputEvent?)null,
            };

            if (raw is not null)
            {
                InputOccurred?.Invoke(this, raw);
            }
        }

        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        Stop();
    }
}
