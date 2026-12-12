using System.Text;
using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Input;
using static MouseAutomator.Platform.Windows.Input.NativeMethods;

namespace MouseAutomator.Platform.Windows.Tools;

/// <summary>屏幕位置获取小工具：坐标、取色、窗口矩形。</summary>
public static class ScreenTools
{
    public static ScreenPoint GetCursorPosition()
    {
        return NativeMethods.GetCursorPos(out var point)
            ? new ScreenPoint(point.X, point.Y)
            : throw new InvalidOperationException("无法获取光标位置");
    }

    /// <summary>取指定物理像素点的 RGB 颜色，返回 0xRRGGBB。</summary>
    public static int GetPixelColor(ScreenPoint point)
    {
        var hdc = GetDC(IntPtr.Zero);
        try
        {
            var color = GetPixel(hdc, point.X, point.Y);
            if (color == 0xFFFFFFFF)
            {
                throw new InvalidOperationException("取色失败：坐标可能超出屏幕范围");
            }

            var b = (int)(color & 0xFF);
            var g = (int)((color >> 8) & 0xFF);
            var r = (int)((color >> 16) & 0xFF);
            return (r << 16) | (g << 8) | b;
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, hdc);
        }
    }

    /// <summary>获取指定点所在窗口的标题与矩形。</summary>
    public static WindowInfo GetWindowAt(ScreenPoint point)
    {
        var hwnd = WindowFromPoint(new POINT { X = point.X, Y = point.Y });
        if (hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException("该点没有窗口");
        }

        GetWindowRect(hwnd, out var rect);
        var text = new StringBuilder(512);
        GetWindowText(hwnd, text, text.Capacity);

        return new WindowInfo(
            text.ToString(),
            rect.Left,
            rect.Top,
            rect.Right - rect.Left,
            rect.Bottom - rect.Top);
    }
}

/// <summary>窗口信息：标题与物理像素矩形。</summary>
public sealed record WindowInfo(string Title, int X, int Y, int Width, int Height);
