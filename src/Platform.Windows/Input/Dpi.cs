using System.Runtime.InteropServices;
using MouseAutomator.Core.Models;

namespace MouseAutomator.Platform.Windows.Input;

/// <summary>虚拟屏幕范围（物理像素）。多显示器时原点可为负。</summary>
public readonly record struct VirtualScreen(int X, int Y, int Width, int Height);

/// <summary>DPI 与坐标换算。模型统一使用物理像素，UI 逻辑像素在此换算。</summary>
public static class Dpi
{
    /// <summary>PER_MONITOR_AWARE_V2，进程启动早期调用一次。</summary>
    public static void EnablePerMonitorAwareness()
    {
        // -4 = DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2
        NativeMethods.SetProcessDpiAwarenessContext(new IntPtr(-4));
    }

    public static VirtualScreen GetVirtualScreen()
    {
        return new VirtualScreen(
            NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN),
            NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN),
            NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN),
            NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));
    }

    /// <summary>逻辑像素 → 物理像素。缩放倍数 1.5 时 100 逻辑 = 150 物理。</summary>
    public static ScreenPoint LogicalToPhysical(ScreenPoint point, double scale)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "缩放倍数必须大于 0");
        }

        return new ScreenPoint(
            (int)Math.Round(point.X * scale),
            (int)Math.Round(point.Y * scale));
    }

    /// <summary>物理像素 → 逻辑像素。与 LogicalToPhysical 互逆（误差 ≤1 像素）。</summary>
    public static ScreenPoint PhysicalToLogical(ScreenPoint point, double scale)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "缩放倍数必须大于 0");
        }

        return new ScreenPoint(
            (int)Math.Round(point.X / scale),
            (int)Math.Round(point.Y / scale));
    }

    /// <summary>物理坐标 → SendInput 归一化坐标（0..65535），基于虚拟屏幕。</summary>
    public static (int NormalizedX, int NormalizedY) ToNormalized(ScreenPoint physical, VirtualScreen screen)
    {
        if (screen.Width <= 0 || screen.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(screen), "虚拟屏幕尺寸必须为正");
        }

        var x = (physical.X - screen.X) * 65535.0 / Math.Max(1, screen.Width - 1);
        var y = (physical.Y - screen.Y) * 65535.0 / Math.Max(1, screen.Height - 1);
        return (
            Math.Clamp((int)Math.Round(x), 0, 65535),
            Math.Clamp((int)Math.Round(y), 0, 65535));
    }

    /// <summary>归一化坐标 → 物理坐标，用于验证换算方向正确性。</summary>
    public static ScreenPoint FromNormalized(int normalizedX, int normalizedY, VirtualScreen screen)
    {
        if (screen.Width <= 0 || screen.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(screen), "虚拟屏幕尺寸必须为正");
        }

        return new ScreenPoint(
            screen.X + (int)Math.Round(normalizedX * (screen.Width - 1) / 65535.0),
            screen.Y + (int)Math.Round(normalizedY * (screen.Height - 1) / 65535.0));
    }

    public static ScreenPoint GetCursorPosition()
    {
        return NativeMethods.GetCursorPos(out var point)
            ? new ScreenPoint(point.X, point.Y)
            : throw new InvalidOperationException("无法获取光标位置");
    }
}
