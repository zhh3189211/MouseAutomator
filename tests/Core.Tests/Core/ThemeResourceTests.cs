using System.Text.Json;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 换肤/换语言的静态扫描测试：
/// 静态 FindResource 取主题色会在换肤后残留旧配色（白块），必须用动态资源引用。
/// </summary>
public class ThemeResourceTests
{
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

    [Fact]
    public void CodeBehind_DoesNotUseStaticFindResourceForThemeBrushes()
    {
        var path = Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml.cs");
        var code = File.ReadAllText(path);

        // 允许 FindResource("SecondaryButton") 这类样式查找；
        // 禁止 (Brush)FindResource("Bg...") 这种取色快照。
        var bad = System.Text.RegularExpressions.Regex.Matches(
            code,
            @"\(System\.Windows\.Media\.Brush\)FindResource\(");

        Assert.True(bad.Count == 0,
            $"仍存在 {bad.Count} 处静态取色，换肤后会残留旧配色，应改用 SetResourceReference");
    }

    [Fact]
    public void Xaml_UsesDynamicResourceForThemeColors()
    {
        var path = Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml");
        var xaml = File.ReadAllText(path);

        // 关键主题键不应以 StaticResource 引用，否则换肤不刷新
        foreach (var key in new[] { "BgRaised", "FgPrimary", "BorderDefault", "BgInset" })
        {
            Assert.DoesNotContain($"StaticResource {key}", xaml);
        }
    }

    [Fact]
    public void Xaml_DefinesThemedStylesForListBoxAndDataGrid()
    {
        var path = Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml");
        var xaml = File.ReadAllText(path);

        // 脚本库列表曾整块白底：必须有 ListBox / ListBoxItem 样式且走动态资源
        Assert.Contains("TargetType=\"ListBox\"", xaml);
        Assert.Contains("TargetType=\"ListBoxItem\"", xaml);
        Assert.Contains("TargetType=\"DataGridColumnHeader\"", xaml);

        // 容器样式必须引用主题键，否则仍是系统白
        Assert.Contains("DynamicResource BgSurface", xaml);
        Assert.Contains("DynamicResource BgHover", xaml);
        Assert.Contains("DynamicResource BgSelected", xaml);
    }

    [Fact]
    public void Xaml_ThemesContainersThatDefaultToSystemChrome()
    {
        // 这些控件默认模板内部使用系统白/浅灰，只设 Background 无效，必须重写模板。
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml"));

        foreach (var type in new[] { "TabControl", "TabItem", "GroupBox", "ScrollBar", "Slider" })
        {
            Assert.Contains($"TargetType=\"{type}\"", xaml);
        }

        // GroupBox 默认模板的白色内框、滑块/滚动条的浅灰轨道都要走主题键
        Assert.Contains("ContentSource=\"Header\"", xaml);
        Assert.Contains("ThemedThumb", xaml);
        Assert.Contains("ThemedSliderThumb", xaml);
    }

    [Fact]
    public void StatusBar_UsesConverterSoKeysAreTranslated()
    {
        var path = Path.Combine(RepoRoot(), "src", "App", "MainWindow.xaml");
        var xaml = File.ReadAllText(path);

        // 曾直接绑 {Binding Status}，导致界面显示 status.ready 这种原始键
        Assert.DoesNotContain("Text=\"{Binding Status}\"", xaml);
        Assert.Contains("Binding Status, Converter={StaticResource StatusText}", xaml);
    }

    [Fact]
    public void StatusToTextConverter_TranslatesKeys_LeavesPlainText()
    {
        var converter = new MouseAutomator.App.ViewModels.StatusToTextConverter();
        var culture = System.Globalization.CultureInfo.InvariantCulture;

        // App.Loc 未初始化时降级返回键名，不应抛异常
        var fromKey = converter.Convert("status.ready", typeof(string), null, culture);
        Assert.IsType<string>(fromKey);

        // 普通中文提示原样返回
        var plain = converter.Convert("已删除 2 个动作", typeof(string), null, culture);
        Assert.Equal("已删除 2 个动作", plain);

        // 空值安全
        Assert.Equal(string.Empty, converter.Convert(null, typeof(string), null, culture));
    }

    [Fact]
    public void CodeBehind_HasNoHardcodedChineseLiterals()
    {
        // 这些文件承载用户可见文案，原先写死中文导致切语言不生效。
        var files = new[]
        {
            Path.Combine("src", "App", "MainWindow.xaml.cs"),
            Path.Combine("src", "App", "ViewModels", "SettingsViewModel.cs"),
            Path.Combine("src", "App", "ViewModels", "MainViewModel.cs"),
            Path.Combine("src", "App", "ViewModels", "TimelineViewModel.cs"),
            Path.Combine("src", "App", "Services", "TrayIconService.cs"),
            Path.Combine("src", "App", "Views", "CloseChoiceDialog.xaml.cs"),
        };

        // 开发者可见的异常文案不算 UI 文本，允许保留中文。
        var allowlist = new[] { "动作类型显示为只读，无需反向转换。" };

        foreach (var relative in files)
        {
            var code = File.ReadAllText(Path.Combine(RepoRoot(), relative));

            // 先去掉注释，注释里的中文是允许的。
            code = System.Text.RegularExpressions.Regex.Replace(code, @"/\*.*?\*/", string.Empty,
                System.Text.RegularExpressions.RegexOptions.Singleline);
            code = System.Text.RegularExpressions.Regex.Replace(code, @"//[^\n]*", string.Empty);

            var hits = System.Text.RegularExpressions.Regex.Matches(code, "\"[^\"\\n]*[\\u4e00-\\u9fff][^\"\\n]*\"")
                .Select(m => m.Value)
                .Where(v => !allowlist.Any(a => v.Contains(a)))
                .ToList();

            Assert.True(hits.Count == 0,
                $"{relative} 仍有 {hits.Count} 处中文字面量，应改为语言包键：{string.Join(" / ", hits)}");
        }
    }

    [Fact]
    public void EveryReferencedLocalizationKey_ExistsInAllPacks()
    {
        // 引用不存在的键时界面会直接显示键名（如 field.delayBefore），必须拦住。
        var root = RepoRoot();
        var packs = Directory.GetFiles(Path.Combine(root, "src", "App", "Resources", "Localization"), "*.json");

        var referenced = new HashSet<string>(StringComparer.Ordinal);

        var xamlFiles = Directory.GetFiles(Path.Combine(root, "src", "App"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

        foreach (var xamlFile in xamlFiles)
        {
            var xaml = File.ReadAllText(xamlFile);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                         xaml, @"Path=\[([a-zA-Z0-9_.]+)\]"))
            {
                referenced.Add(m.Groups[1].Value);
            }
        }

        foreach (var file in Directory.GetFiles(Path.Combine(root, "src", "App"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") ||
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            {
                continue;
            }

            var code = File.ReadAllText(file);

            // 注释里的示例键不算引用
            code = System.Text.RegularExpressions.Regex.Replace(code, @"/\*.*?\*/", string.Empty,
                System.Text.RegularExpressions.RegexOptions.Singleline);
            code = System.Text.RegularExpressions.Regex.Replace(code, @"//[^\n]*", string.Empty);

            // 带点号的字面量才像语言键，且要排除文件名（script.json 之类）。
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
                         code, "\"((?:kind|mouse|easing|clickMode|hotkeyfn|field|timeline|status|script|tools|scripts|hotkeys|actions|nav|app|tray|dialog)\\.[a-zA-Z0-9_.]+)\""))
            {
                var key = m.Groups[1].Value;
                if (key.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                referenced.Add(key);
            }
        }

        Assert.NotEmpty(referenced);

        foreach (var pack in packs)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(pack));
            var missing = referenced.Where(k => !doc.RootElement.TryGetProperty(k, out _)).OrderBy(k => k).ToList();

            Assert.True(missing.Count == 0,
                $"{Path.GetFileName(pack)} 缺少被引用的键：{string.Join(", ", missing)}");
        }
    }

    [Fact]
    public void Xaml_HasNoHardcodedChineseText()
    {
        // XAML 里写死的中文同样不随语言切换。
        var root = RepoRoot();
        var files = Directory.GetFiles(Path.Combine(root, "src", "App"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .ToList();

        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            var xaml = File.ReadAllText(file);

            xaml = System.Text.RegularExpressions.Regex.Replace(xaml, @"<!--.*?-->", string.Empty,
                System.Text.RegularExpressions.RegexOptions.Singleline);

            var hits = System.Text.RegularExpressions.Regex.Matches(xaml, "Text=\"[^\"\\n]*[\\u4e00-\\u9fff][^\"\\n]*\"");
            Assert.True(hits.Count == 0,
                $"{Path.GetFileName(file)} 仍有 {hits.Count} 处写死中文：{string.Join(" / ", hits.Select(m => m.Value))}");
        }
    }

    [Fact]
    public void AllLanguagePacks_HaveCompleteKindAndEnumKeys()
    {
        var dir = Path.Combine(RepoRoot(), "src", "App", "Resources", "Localization");
        var required = new[]
        {
            "kind.move", "kind.drag", "kind.click", "kind.key", "kind.wheel", "kind.delay",
            "mouse.left", "mouse.right", "mouse.middle",
            "easing.linear", "easing.easeInOut",
            "clickMode.click", "clickMode.down", "clickMode.up",
            // 三页动态文案与热键功能名（原先硬编码中文）
            "scripts.hint", "hotkeys.hint", "tools.pageHint", "tools.afterHint",
            "tools.row.coordinate", "tools.row.color", "tools.row.window",
            "status.label", "status.hotkeysHint", "status.deleted", "script.untitled",
            "hotkeys.capturing",
            "hotkeyfn.StartRecording", "hotkeyfn.StopRecording", "hotkeyfn.StartPlayback",
            "hotkeyfn.PausePlayback", "hotkeyfn.EmergencyStop", "hotkeyfn.PickCoordinate",
        };

        var files = Directory.GetFiles(dir, "*.json");
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;

            foreach (var key in required)
            {
                Assert.True(root.TryGetProperty(key, out var val),
                    $"{Path.GetFileName(file)} 缺少语言键 {key}");
                Assert.False(string.IsNullOrWhiteSpace(val.GetString()),
                    $"{Path.GetFileName(file)} 的 {key} 为空");
            }
        }
    }
}
