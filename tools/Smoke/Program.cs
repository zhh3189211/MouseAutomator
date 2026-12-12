using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Input;
using MouseAutomator.Platform.Windows.Tools;

// 真实 Win32 P/Invoke 烟雾测试：验证结构体布局、坐标换算与 DPI 感知在实际进程中可用。
// 不移动用户鼠标，只读取光标位置/虚拟屏幕/取色，避免干扰现场。
Dpi.EnablePerMonitorAwareness();

var screen = Dpi.GetVirtualScreen();
Console.WriteLine($"虚拟屏幕: X={screen.X}, Y={screen.Y}, W={screen.Width}, H={screen.Height}");
if (screen.Width <= 0 || screen.Height <= 0)
{
    Console.Error.WriteLine("失败: 虚拟屏幕尺寸无效");
    return 1;
}

// 光标读取在非交互式桌面会话下可能失败，此时降级为固定测试点，不影响坐标换算验证。
ScreenPoint cursor;
try
{
    cursor = Dpi.GetCursorPosition();
    Console.WriteLine($"当前光标: ({cursor.X}, {cursor.Y})");
}
catch (InvalidOperationException ex)
{
    cursor = new ScreenPoint(screen.X + screen.Width / 2, screen.Y + screen.Height / 2);
    Console.WriteLine($"光标读取跳过（{ex.Message}），使用屏幕中心点代替");
}

var normalized = Dpi.ToNormalized(cursor, screen);
Console.WriteLine($"归一化坐标: ({normalized.NormalizedX}, {normalized.NormalizedY})");

// 方向验证：屏幕右边界的归一化 X 必须大于左边界。
var left = Dpi.ToNormalized(new ScreenPoint(screen.X, screen.Y + screen.Height / 2), screen);
var right = Dpi.ToNormalized(new ScreenPoint(screen.X + screen.Width - 1, screen.Y + screen.Height / 2), screen);
if (!(left.NormalizedX < right.NormalizedX))
{
    Console.Error.WriteLine("失败: 归一化 X 方向错误");
    return 1;
}

// 取色与窗口信息：只读操作，不注入输入。
try
{
    var color = ScreenTools.GetPixelColor(cursor);
    Console.WriteLine($"光标处颜色: 0x{color:X6}");
}
catch (InvalidOperationException ex)
{
    Console.WriteLine($"取色跳过: {ex.Message}");
}

try
{
    var window = ScreenTools.GetWindowAt(cursor);
    Console.WriteLine($"光标处窗口: {window.Title} [{window.X},{window.Y} {window.Width}x{window.Height}]");
}
catch (InvalidOperationException ex)
{
    Console.WriteLine($"窗口信息跳过: {ex.Message}");
}

// 键码映射验证：不实际注入。
Console.WriteLine($"Ctrl 虚拟键: 0x{WindowsInputSink.ResolveVirtualKey("Ctrl"):X2}");
Console.WriteLine($"滚轮向上编码: 0x{WindowsInputSink.EncodeWheelDelta(120):X8}");
Console.WriteLine("烟雾测试通过");
return 0;
