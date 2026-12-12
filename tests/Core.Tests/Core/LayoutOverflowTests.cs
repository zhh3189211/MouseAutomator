using MouseAutomator.App.Services;
using MouseAutomator.App.ViewModels;
using MouseAutomator.Platform.Windows.Hotkeys;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 窄窗口布局回归：顶部工具栏的按钮必须可换行、语言/皮肤下拉必须固定在右侧独立列；
/// 皮肤显示名必须跟随当前语言（英文界面里不能再出现「石墨 / 深空」）。
/// </summary>
public class LayoutOverflowTests
{
    private static SettingsViewModel CreateSettings()
    {
        return new SettingsViewModel(new ThemeService(), new LocalizationService(), _ => "Ctrl+Shift+R", _ => { });
    }

    [Fact]
    public void ThemeDisplayNames_FollowCurrentLanguage()
    {
        var settings = CreateSettings();
        var deepSpace = settings.Themes.First(t => t.Id == "deepspace");

        settings.SelectedLanguage = "zh-CN";
        Assert.Equal("深空", settings.DisplayNameOfSkin(deepSpace));

        settings.SelectedLanguage = "en-US";
        Assert.Equal("Deep Space", settings.DisplayNameOfSkin(deepSpace));

        // 英文界面里不允许再有中文皮肤名混进下拉列表。
        Assert.All(settings.ThemeDisplayNames, name =>
            Assert.DoesNotContain(name, c => c >= 0x4e00 && c <= 0x9fff));
    }

    [Fact]
    public void Xaml_TopBarButtonsWrap_AndRightGroupKeepsItsOwnColumn()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml"));

        // 按钮区在星号列里用 WrapPanel：宽度不够时换行，而不是把右侧下拉顶出窗口。
        Assert.Contains("<WrapPanel Orientation=\"Horizontal\" Grid.Column=\"0\" VerticalAlignment=\"Center\">", xaml);

        // 语言/皮肤所在列必须是 Auto，且在同一行内，不参与压缩。
        var topBar = xaml[xaml.IndexOf("顶部控制条", StringComparison.Ordinal)..];
        topBar = topBar[..topBar.IndexOf("脚本参数行", StringComparison.Ordinal)];

        Assert.Contains("<ColumnDefinition Width=\"*\"/>", topBar);
        Assert.Contains("<ColumnDefinition Width=\"Auto\"/>", topBar);
        Assert.Contains("x:Name=\"LanguageCombo\"", topBar);
        Assert.Contains("x:Name=\"ThemeCombo\"", topBar);

        // 禁止再回到 Auto+Auto 的写法：那是按钮把右侧顶出窗口的根因。
        Assert.DoesNotContain("<ColumnDefinition Width=\"Auto\"/>\n                <ColumnDefinition Width=\"*\"/>", topBar);
    }

    [Fact]
    public void Xaml_EditorFields_AreGroupedWithTheirLabels()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml"));

        // 字段必须「标签 + 输入框」成组，否则窄窗口换行时标签和输入框会被拆到两行。
        foreach (var template in new[] { "CommonFields", "ClickEditor", "MoveEditor", "DragEditor", "KeyEditor", "WheelEditor" })
        {
            var start = xaml.IndexOf($"x:Key=\"{template}\"", StringComparison.Ordinal);
            Assert.True(start >= 0, $"找不到模板 {template}");

            var body = xaml[start..];
            body = body[..body.IndexOf("</DataTemplate>", StringComparison.Ordinal)];

            Assert.Contains("<StackPanel Orientation=\"Horizontal\"", body);
            Assert.DoesNotContain("<WrapPanel Margin=\"0,8\">\n                    <TextBlock", body);
        }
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
