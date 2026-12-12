using MouseAutomator.App.Services;
using MouseAutomator.App.ViewModels;
using MouseAutomator.Platform.Windows.Hotkeys;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 配置持久化回归：程序状态（语言/皮肤/窗口/热键）必须落到程序目录的 config.json，
/// 重启后能读回；文件缺失或损坏时按默认值启动而不是崩。
/// </summary>
public class SettingsPersistenceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ma-config-" + Guid.NewGuid().ToString("N"));

    public SettingsPersistenceTests() => Directory.CreateDirectory(_dir);

    /// <summary>
    /// 主路径与回退路径都放在临时目录：否则「主路径没有文件」会读到真实的
    /// %LocalAppData%\MouseAutomator\config.json，测试之间互相污染，也会动到用户配置。
    /// </summary>
    private SettingsStore NewStore() =>
        new(_dir, Path.Combine(_dir, "fallback", "config.json"));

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

    [Fact]
    public void Defaults_AreEnglishAndBamboo_WithSixHotkeys()
    {
        var settings = NewStore().Load();

        Assert.Equal("en-US", settings.Language);
        Assert.Equal("bamboo", settings.Theme);
        Assert.Equal(6, settings.Hotkeys.Count);

        var record = settings.ResolveHotkey(HotkeyAction.StartRecording);
        Assert.Equal(["Ctrl", "Shift"], record.Modifiers);
        Assert.Equal("R", record.Key);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsEveryField()
    {
        var store = NewStore();
        var settings = store.Load();

        settings.Language = "de-DE";
        settings.Theme = "deepspace";
        settings.WindowWidth = 1400;
        settings.WindowHeight = 900;
        settings.Hotkeys[nameof(HotkeyAction.EmergencyStop)] = new HotkeySetting
        {
            Modifiers = ["Ctrl", "Alt"],
            Key = "F12",
        };

        Assert.True(store.Save(settings), "保存应成功");
        Assert.Equal(Path.Combine(_dir, "config.json"), store.Path);

        // 模拟重启：全新 store 读同一个目录
        var reloaded = NewStore().Load();
        Assert.Equal("de-DE", reloaded.Language);
        Assert.Equal("deepspace", reloaded.Theme);
        Assert.Equal(1400, reloaded.WindowWidth);
        Assert.Equal(900, reloaded.WindowHeight);

        var stop = reloaded.ResolveHotkey(HotkeyAction.EmergencyStop);
        Assert.Equal(["Ctrl", "Alt"], stop.Modifiers);
        Assert.Equal("F12", stop.Key);

        // 未改动的功能仍是默认值
        var play = reloaded.ResolveHotkey(HotkeyAction.StartPlayback);
        Assert.Equal("P", play.Key);
    }

    [Fact]
    public void SaveFallback_IsUsed_WhenProgramDirectoryIsNotWritable()
    {
        // 模拟「装在 Program Files、程序目录不可写」：config.json 位置被一个目录占住，
        // 写入必然失败，此时必须退到回退路径并记下原因，而不是悄悄不保存。
        Directory.CreateDirectory(Path.Combine(_dir, "config.json"));

        var fallbackDir = Path.Combine(_dir, "fallback");
        Directory.CreateDirectory(fallbackDir);
        var fallbackPath = Path.Combine(fallbackDir, "config.json");

        var store = new SettingsStore(_dir, fallbackPath);
        var settings = store.Load();
        settings.Language = "de-DE";

        Assert.True(store.Save(settings), "主路径不可写时应有回退路径兜住");
        Assert.True(File.Exists(fallbackPath), "回退路径应真正写出文件");
        Assert.Equal(fallbackPath, store.Path);

        // 回退文件也要能被重新读回
        var reloaded = new SettingsStore(_dir, fallbackPath);
        Assert.Equal("de-DE", reloaded.Load().Language);
    }

    [Fact]
    public void CorruptedJson_FallsBackToDefaults_WithoutThrowing()
    {
        File.WriteAllText(Path.Combine(_dir, "config.json"), "{ this is not json ");

        var store = NewStore();
        var settings = store.Load();

        Assert.Equal("en-US", settings.Language);
        Assert.NotNull(store.LastError);
    }

    [Fact]
    public void PartialJson_IsNormalized_NotLeftEmpty()
    {
        // 手改 JSON 删了字段、或者把 hotkeys 写空，都不能导致启动后没有热键/没有语言。
        File.WriteAllText(Path.Combine(_dir, "config.json"),
            """
            {
              "language": "",
              "windowWidth": 0,
              "hotkeys": {
                "StartRecording": { "modifiers": ["Ctrl"], "key": "K" }
              }
            }
            """);

        var settings = NewStore().Load();

        Assert.Equal("en-US", settings.Language);
        Assert.Equal(1180, settings.WindowWidth);
        Assert.Equal("bamboo", settings.Theme);

        // 已写的保留，缺失的补默认
        Assert.Equal("K", settings.ResolveHotkey(HotkeyAction.StartRecording).Key);
        Assert.Equal("X", settings.ResolveHotkey(HotkeyAction.EmergencyStop).Key);
    }

    [Fact]
    public void HotkeyRebind_IsPersisted_AndAppliedOnNextStart()
    {
        Directory.CreateDirectory(_dir);
        var store = NewStore();
        store.Load();

        var registered = new List<HotkeyBinding>();
        var vm = new SettingsViewModel(
            new ThemeService(),
            new LocalizationService(),
            _ => "Ctrl+Shift+R",
            binding => registered.Add(binding),
            store);

        var row = vm.HotkeyRows.First(r => r.Action == HotkeyAction.EmergencyStop);
        var rebind = new HotkeyBinding(HotkeyAction.EmergencyStop, ["Ctrl", "Alt"], "F9");

        Assert.True(vm.ApplyCaptured(row, rebind));
        Assert.Equal("Ctrl+Alt+F9", row.ComboText);

        // 落盘
        var reloaded = NewStore().Load();
        var saved = reloaded.ResolveHotkey(HotkeyAction.EmergencyStop);
        Assert.Equal("F9", saved.Key);
        Assert.Equal(["Ctrl", "Alt"], saved.Modifiers);

        // 模拟重启：新建 VM 会用配置里的绑定去注册
        var afterRestart = new List<HotkeyBinding>();
        var store2 = NewStore();
        store2.Load();
        var vm2 = new SettingsViewModel(
            new ThemeService(),
            new LocalizationService(),
            _ => "Ctrl+Shift+R",
            binding => afterRestart.Add(binding),
            store2);

        var applied = afterRestart.First(b => b.Action == HotkeyAction.EmergencyStop);
        Assert.Equal("F9", applied.Key);
        Assert.Equal("Ctrl+Alt+F9", vm2.HotkeyRows.First(r => r.Action == HotkeyAction.EmergencyStop).ComboText);
    }

    [Fact]
    public void LanguageChange_IsPersistedImmediately()
    {
        var store = NewStore();
        store.Load();

        var vm = new SettingsViewModel(
            new ThemeService(),
            new LocalizationService(),
            _ => "Ctrl+Shift+R",
            _ => { },
            store)
        {
            SelectedLanguage = "zh-CN",
        };

        Assert.Equal("zh-CN", vm.SelectedLanguage);
        Assert.Equal("zh-CN", NewStore().Load().Language);
    }
}
