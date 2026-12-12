using MouseAutomator.App.Services;

namespace MouseAutomator.Tests.Core;

/// <summary>图标、托盘、单实例的静态结构检查与少量可安全调用的运行时检查。</summary>
public sealed class AppIconAndTrayWiringTests
{
    [Fact]
    public void ClosingHandler_MustNotCallCloseReentrantly()
    {
        // 真机验证时抓到的 bug：在 Closing 事件里调 Close() 会抛
        // InvalidOperationException（窗口正在关闭中），退出时进程带着 CLR 异常码结束。
        // 正确做法是「放行这次关闭」：ExitFromClosing 里 e.Cancel = false。
        var code = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml.cs"));

        var start = code.IndexOf("private void OnWindowClosing", StringComparison.Ordinal);
        Assert.True(start > 0, "找不到 OnWindowClosing");

        var end = code.IndexOf("private void ExitFromClosing", start, StringComparison.Ordinal);
        Assert.True(end > start, "找不到 ExitFromClosing");

        var body = code[start..end];
        Assert.DoesNotContain("ExitApplication()", body);
        Assert.Contains("ExitFromClosing(e)", body);
    }

    [Fact]
    public void AppIcon_IsMultiResolutionIco()
    {
        var path = Path.Combine(RepoRoot(), "src", "App", "Resources", "AppIcon.ico");
        Assert.True(File.Exists(path), "缺少 Resources/AppIcon.ico");

        var bytes = File.ReadAllBytes(path);
        Assert.True(bytes.Length > 1024, "ico 太小，可能只含单帧");

        // ICONDIR: reserved(2B)=0, type(2B)=1(图标), count(2B)
        Assert.Equal(0, bytes[0]);
        Assert.Equal(1, bytes[2]);

        var count = BitConverter.ToUInt16(bytes, 4);
        Assert.True(count >= 6, $"ico 只有 {count} 帧，托盘/任务栏/大图标会模糊");

        var sizes = new List<int>();
        for (var i = 0; i < count; i++)
        {
            var width = bytes[6 + i * 16];
            sizes.Add(width == 0 ? 256 : width);
        }

        Assert.Contains(16, sizes);
        Assert.Contains(32, sizes);
        Assert.Contains(256, sizes);
    }

    [Fact]
    public void Project_EmbedsIconAsExeIconAndResource()
    {
        var csproj = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MouseAutomator.App.csproj"));

        Assert.Contains("<ApplicationIcon>Resources\\AppIcon.ico</ApplicationIcon>", csproj);
        Assert.Contains("<Resource Include=\"Resources\\AppIcon.ico\"", csproj);
        Assert.Contains("<UseWindowsForms>true</UseWindowsForms>", csproj);
    }

    [Fact]
    public void MainWindow_UsesTheSameIcon()
    {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml"));
        Assert.Contains("Icon=\"/Resources/AppIcon.ico\"", xaml);
    }

    [Fact]
    public void TrayAndCloseDialog_UseLocalizationKeys()
    {
        var root = RepoRoot();

        var tray = File.ReadAllText(Path.Combine(root, "src", "App", "Services", "TrayIconService.cs"));
        foreach (var key in new[] { "app.title", "tray.open", "tray.exit", "tray.minimizedTip" })
        {
            Assert.Contains($"\"{key}\"", tray);
        }

        var dialog = File.ReadAllText(Path.Combine(root, "src", "App", "Views", "CloseChoiceDialog.xaml"));
        foreach (var key in new[]
                 {
                     "dialog.close.title", "dialog.close.message", "dialog.close.exit",
                     "dialog.close.tray", "dialog.close.remember", "dialog.close.cancel",
                 })
        {
            Assert.Contains($"Path=[{key}]", dialog);
        }
    }

    [Fact]
    public void SingleInstance_IsWired_OnStartupAndInWindow()
    {
        var root = RepoRoot();
        var app = File.ReadAllText(Path.Combine(root, "src", "App", "App.xaml.cs"));
        var main = File.ReadAllText(Path.Combine(root, "src", "App", "MainWindow.xaml.cs"));
        var impl = File.ReadAllText(Path.Combine(root, "src", "App", "Services", "SingleInstance.cs"));

        // 第二个实例：拿到互斥量失败 → 通知已有实例 → 自己退出
        Assert.Contains("SingleInstance.TryAcquire()", app);
        Assert.Contains("SingleInstance.SignalRestore()", app);
        Assert.Contains("Shutdown();", app);

        // 已有实例：监听唤醒消息并恢复窗口
        Assert.Contains("SingleInstance.RestoreMessage", main);
        Assert.Contains("OnSingleInstanceMessage", main);
        Assert.Contains("BringToFront()", main);

        Assert.Contains(@"Local\MouseAutomator.SingleInstance", impl);
    }

    [Fact]
    public void SingleInstance_RegistersABroadcastMessage()
    {
        // RegisterWindowMessage 失败才返回 0；这一步能真跑，不需要窗口。
        Assert.NotEqual(0u, SingleInstance.RestoreMessage);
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
