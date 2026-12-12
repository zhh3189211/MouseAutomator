using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Input;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 鼠标落点回归：归一化是以「虚拟桌面」为基准算的，
/// 发送时若少了 MOUSEEVENTF_VIRTUALDESK，系统会按「主显示器」解释同一组数值，
/// 多显示器下整体右移 + 上移（用户反馈的「执行位置在采集位置右上方」）。
/// </summary>
public class MouseInjectionTargetTests
{
    [Fact]
    public void AbsoluteMoveFlags_MustIncludeVirtualDesk()
    {
        // Win32 常量（NativeMethods 是 internal，测试里直接用数值并注明含义）
        const uint move = 0x0001;
        const uint absolute = 0x8000;
        const uint virtualDesk = 0x4000;

        var flags = WindowsInputSink.AbsoluteMoveFlags;

        Assert.True((flags & move) != 0, "缺少 MOUSEEVENTF_MOVE");
        Assert.True((flags & absolute) != 0, "缺少 MOUSEEVENTF_ABSOLUTE");
        Assert.True((flags & virtualDesk) != 0,
            "缺少 MOUSEEVENTF_VIRTUALDESK：多显示器下坐标会按主屏解释，落点右移 + 上移");
    }

    [Fact]
    public void LegacyFlags_WouldLandFarRightAndUp_ProvingTheBug()
    {
        // 复现用户机器形态：物理虚拟屏 4000x2560、原点 X=-1440；主屏物理 2560x1440。
        var screen = new VirtualScreen(-1440, 0, 4000, 2560);
        const int primaryWidth = 2560;
        const int primaryHeight = 1440;

        var target = new ScreenPoint(1000, 500);
        var (nx, ny) = Dpi.ToNormalized(target, screen);

        // 正确解释（VIRTUALDESK）：0..65535 映射到整个虚拟桌面
        var correct = Dpi.FromNormalized(nx, ny, screen);
        Assert.InRange(Math.Abs(correct.X - target.X), 0, 1);
        Assert.InRange(Math.Abs(correct.Y - target.Y), 0, 1);

        // 错误解释（缺 VIRTUALDESK）：0..65535 映射到主显示器
        var wrongX = (int)Math.Round(nx * (primaryWidth - 1) / 65535.0);
        var wrongY = (int)Math.Round(ny * (primaryHeight - 1) / 65535.0);

        Assert.True(wrongX > target.X + 300, $"缺标志时 X 应显著右移，实际 {wrongX} vs {target.X}");
        Assert.True(wrongY < target.Y - 150, $"缺标志时 Y 应显著上移，实际 {wrongY} vs {target.Y}");
    }

    [Theory]
    [InlineData(1000, 500)]     // 主屏
    [InlineData(2500, 1300)]    // 主屏右下角附近
    [InlineData(-600, 900)]     // 左副屏（负坐标）
    [InlineData(-1400, 2000)]   // 副屏左下角
    public void Normalize_RoundTrip_AcrossBothMonitors_WithinOnePixel(int x, int y)
    {
        var screen = new VirtualScreen(-1440, 0, 4000, 2560);

        var (nx, ny) = Dpi.ToNormalized(new ScreenPoint(x, y), screen);
        var back = Dpi.FromNormalized(nx, ny, screen);

        Assert.InRange(Math.Abs(back.X - x), 0, 1);
        Assert.InRange(Math.Abs(back.Y - y), 0, 1);
    }
}
