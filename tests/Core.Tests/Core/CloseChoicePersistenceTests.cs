using System.Text.Json;
using MouseAutomator.App.Services;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 关闭选择必须只在「本次运行」内有效：
/// 用户明确要求重启后仍要弹框，所以这条不能落盘，旧配置里残留的值也必须被忽略并清掉。
/// </summary>
public sealed class CloseChoicePersistenceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ma-close-" + Guid.NewGuid().ToString("N"));

    public CloseChoicePersistenceTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
            // 临时目录清理失败不影响结论。
        }
    }

    private SettingsStore NewStore() =>
        new(_dir, Path.Combine(_dir, "fallback", "config.json"));

    [Fact]
    public void ConfigJson_DoesNotContainCloseAction_SoRestartAlwaysAsks()
    {
        var store = NewStore();
        store.Save(store.Load());

        using var doc = JsonDocument.Parse(File.ReadAllText(store.Path));
        Assert.False(doc.RootElement.TryGetProperty("closeAction", out _),
            "closeAction 不应再写入配置：否则重启后不会重新弹框");
    }

    [Fact]
    public void LegacyCloseAction_InOldConfig_IsIgnoredAndDroppedOnNextSave()
    {
        // 上一版遗留的配置里有 closeAction，加载不能报错，下一次保存要把它清掉。
        var path = Path.Combine(_dir, "config.json");
        File.WriteAllText(path, """
            {
              "language": "zh-CN",
              "theme": "deepspace",
              "closeAction": "tray",
              "windowWidth": 1000,
              "windowHeight": 700
            }
            """);

        var store = NewStore();
        var loaded = store.Load();

        Assert.Equal("zh-CN", loaded.Language);
        Assert.True(store.Save(loaded));

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        Assert.False(doc.RootElement.TryGetProperty("closeAction", out _));
    }

    [Fact]
    public void MainWindow_KeepsCloseChoiceInMemoryOnly()
    {
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml.cs"));

        // 会话内字段必须存在（初值 Ask = 每次启动都问）
        Assert.Contains("_sessionCloseChoice = CloseDecision.Ask", code);

        // 不能把选择写回配置
        Assert.DoesNotContain("App.Config.CloseAction", code);

        // 勾选「不再询问」只改内存字段
        var remember = code.IndexOf("if (dialog.Remember)", StringComparison.Ordinal);
        Assert.True(remember > 0, "找不到 dialog.Remember 分支");
        var block = code.Substring(remember, 220);
        Assert.Contains("_sessionCloseChoice = dialog.Choice", block);
    }

    [Fact]
    public void TrayAndDialog_StillUseCloseDecisionEnum()
    {
        var root = RepoRoot();
        var main = File.ReadAllText(Path.Combine(root, "src", "App", "MainWindow.xaml.cs"));
        Assert.Contains("var decision = _sessionCloseChoice;", main);
        Assert.Contains("CloseDecision.Tray", main);
        Assert.Contains("CloseDecision.Exit", main);

        var dialog = File.ReadAllText(Path.Combine(root, "src", "App", "Views", "CloseChoiceDialog.xaml.cs"));
        Assert.Contains("public CloseDecision Choice", dialog);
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
