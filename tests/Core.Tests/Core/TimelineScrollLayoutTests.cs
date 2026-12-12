using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 时间轴横向滚动回归：
/// 1) 内容宽度必须覆盖最后一块的右边界，否则末块被裁却不出现滚动条；
/// 2) XAML 里必须有横向 ScrollViewer 包住时间轴；
/// 3) 右侧不得再保留「只露背景不放控件」的空白带。
/// </summary>
public class TimelineScrollLayoutTests
{
    private static TimelineBlock Block(double left, double width) => new()
    {
        Action = new DelayAction(),
        StartMs = left / 0.12,
        DelayMs = 0,
        ExecutionStartMs = left / 0.12,
        DurationMs = width / 0.12,
        Left = left,
        Width = width,
        Label = "Delay",
        ColorKey = "BgSubtle",
    };

    [Fact]
    public void ContentWidth_CoversLastBlockRightEdge_WhenBlocksAreMinimumWidth()
    {
        // 20 个窄块（每块 26px 最小宽度）贴着时间排布：
        // 总时长对应的宽度远小于视觉右边界，内容宽度必须取右边界。
        var blocks = new List<TimelineBlock>();
        for (var i = 0; i < 20; i++)
        {
            blocks.Add(Block(left: i * 26, width: 26));
        }

        var pxPerMs = 0.12;
        var totalMs = 20 * 26 / pxPerMs;   // 视觉上刚好铺满 520px

        var width = TimelineViewModel.ContentWidth(blocks, totalMs, pxPerMs);

        var lastRight = 8 + blocks[^1].Left + blocks[^1].Width;
        Assert.True(width >= lastRight,
            $"内容宽度 {width:F1} 必须覆盖最后一块右边界 {lastRight:F1}，否则末块被裁且无滚动条");
    }

    [Fact]
    public void ContentWidth_NeverSmallerThanTimeWidth()
    {
        // 没有块时也要按总时长留出可滚范围，避免「有时长但滚不动」。
        var width = TimelineViewModel.ContentWidth([], totalMs: 5000, pxPerMs: 0.12);

        Assert.Equal(8 + 5000 * 0.12 + 48, width, 3);
    }

    [Fact]
    public void Xaml_WrapsTimelineInHorizontalScrollViewer()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml"));

        Assert.Contains("x:Name=\"TimelineScroll\"", xaml);
        Assert.Contains("HorizontalScrollBarVisibility=\"Auto\"", xaml);

        // 时间轴宿主必须在这个 ScrollViewer 里面，否则滚动的不是时间轴。
        var scrollIndex = xaml.IndexOf("x:Name=\"TimelineScroll\"", StringComparison.Ordinal);
        var hostIndex = xaml.IndexOf("x:Name=\"TimelineHost\"", StringComparison.Ordinal);
        var scrollEnd = xaml.IndexOf("</ScrollViewer>", scrollIndex, StringComparison.Ordinal);

        Assert.True(scrollIndex >= 0 && hostIndex > scrollIndex && hostIndex < scrollEnd,
            "TimelineHost 必须位于 TimelineScroll 内部");
    }

    [Fact]
    public void Xaml_HasNoEmptyRightBackdropBand()
    {
        // 曾经为「母题露出带」在右侧留 150px 空白，用户反馈像没铺满的空背景。
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml"));

        Assert.DoesNotContain("Margin=\"0,0,150,0\"", xaml);
        Assert.DoesNotContain("Margin=\"12,12,162,12\"", xaml);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MouseAutomator.sln")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
