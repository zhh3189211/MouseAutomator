using MouseAutomator.App;
using MouseAutomator.App.ViewModels;
using MouseAutomator.Platform.Windows.Hotkeys;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 热键单元格点击回归：AddHandler 的 sender 是 DataGrid，不是被点的单元格，
/// 必须在点击处沿可视树找到带 HotkeyRowViewModel 的节点，否则点了没反应。
/// </summary>
public class HotkeyCellClickTests
{
    [Fact]
    public void FindRow_WalksUpToCellWithRowDataContext()
    {
        HotkeyRowViewModel? found = null;
        string? error = null;

        // WPF 元素必须在 STA 线程上创建。
        var thread = new Thread(() =>
        {
            try
            {
                var row = new HotkeyRowViewModel(HotkeyAction.StartRecording, "Start recording", "Ctrl+Shift+R");

                var cell = new System.Windows.Controls.Border { DataContext = row };
                var text = new System.Windows.Controls.TextBlock();
                cell.Child = text;

                // 模拟 e.OriginalSource：命中的是单元格里的 TextBlock。
                found = MainWindow.FindRow(text);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(10));

        Assert.Null(error);
        Assert.NotNull(found);
        Assert.Equal(HotkeyAction.StartRecording, found!.Action);
    }

    [Fact]
    public void ClickHandler_MustUseOriginalSource_AndHandledEventsToo()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml.cs"));

        // 必须从 OriginalSource 找行；用 sender 的 DataContext 永远拿不到行。
        Assert.Contains("FindRow(e.OriginalSource", code);
        Assert.DoesNotContain("sender is not FrameworkElement element", code);

        // DataGrid 会先把鼠标事件标记为已处理，必须 handledEventsToo: true 才收得到。
        Assert.Contains("handledEventsToo: true", code);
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
