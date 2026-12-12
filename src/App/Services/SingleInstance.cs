using System.Runtime.InteropServices;

namespace MouseAutomator.App.Services;

/// <summary>
/// 单实例控制：只允许一个进程在跑；第二次启动时把已有实例（哪怕正缩在托盘里）唤到前台，然后自己退出。
/// 用命名互斥量判断是否已有实例，用广播的自定义窗口消息通知它「有人想再打开一次」。
/// </summary>
public static class SingleInstance
{
    /// <summary>Local\ 表示仅当前登录会话生效，多用户同时登录时互不影响。</summary>
    private const string MutexName = @"Local\MouseAutomator.SingleInstance";

    private static Mutex? _mutex;

    /// <summary>唤醒消息 id：同名消息在同一会话内是同一个值，两个进程各自注册也能对上。</summary>
    public static uint RestoreMessage { get; } = RegisterWindowMessageW("MouseAutomator.RestoreWindow");

    /// <summary>广播到所有顶层窗口（含隐藏窗口）。</summary>
    private static readonly IntPtr HwndBroadcast = new(0xFFFF);

    // 只用两个 API，放在这里避免把 Platform.Windows 的原生表整个暴露成 public。
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    /// <summary>
    /// 尝试成为唯一实例。返回 false 表示已有实例在运行（此时应通知它恢复窗口并退出本进程）。
    /// </summary>
    public static bool TryAcquire()
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
            if (createdNew)
            {
                return true;
            }

            // 已存在时没有拿到所有权，及时释放句柄，避免占着不放。
            _mutex.Dispose();
            _mutex = null;
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            // 互斥量被别的用户会话占着等异常情况：宁可允许启动，也不要打不开程序。
            _mutex = null;
            return true;
        }
    }

    /// <summary>广播唤醒消息。隐藏的顶层窗口同样能收到 HWND_BROADCAST。</summary>
    public static void SignalRestore()
    {
        if (RestoreMessage != 0)
        {
            PostMessageW(HwndBroadcast, RestoreMessage, IntPtr.Zero, IntPtr.Zero);
        }
    }

    /// <summary>进程退出时释放互斥量（进程结束也会自动释放，这里只是及时一些）。</summary>
    public static void Release()
    {
        try
        {
            _mutex?.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // 不是持有者（例如并未成功获取）时忽略。
        }

        _mutex?.Dispose();
        _mutex = null;
    }
}
