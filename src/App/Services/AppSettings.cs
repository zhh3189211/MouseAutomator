using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using MouseAutomator.Platform.Windows.Hotkeys;

namespace MouseAutomator.App.Services;

/// <summary>单个热键的配置形态（与 HotkeyBinding 一一对应，便于手改 JSON）。</summary>
public sealed class HotkeySetting
{
    public string[] Modifiers { get; set; } = [];

    public string Key { get; set; } = string.Empty;
}

/// <summary>
/// 程序配置：语言、皮肤、窗口尺寸、热键绑定。
/// 只存「程序状态」，不存脚本内容（脚本是数据，另有目录）。
/// </summary>
public sealed class AppSettings
{
    /// <summary>默认语言为英语（用户要求）。</summary>
    public const string DefaultLanguage = "en-US";

    /// <summary>默认皮肤沿用设计规范里的青竹。</summary>
    public const string DefaultTheme = "bamboo";

    public const int DefaultWidth = 1180;
    public const int DefaultHeight = 780;

    public string Language { get; set; } = DefaultLanguage;

    public string Theme { get; set; } = DefaultTheme;

    public int WindowWidth { get; set; } = DefaultWidth;

    public int WindowHeight { get; set; } = DefaultHeight;

    /// <summary>按功能名存热键，键名与 HotkeyAction 成员一致，手改时不易错位。</summary>
    public Dictionary<string, HotkeySetting> Hotkeys { get; set; } = [];

    /// <summary>内置默认热键（与 MainViewModel.ConfigureDefaultHotkeys 保持一致）。</summary>
    public static IReadOnlyDictionary<string, HotkeySetting> DefaultHotkeys { get; } =
        new Dictionary<string, HotkeySetting>(StringComparer.Ordinal)
        {
            [nameof(HotkeyAction.StartRecording)] = new() { Modifiers = ["Ctrl", "Shift"], Key = "R" },
            [nameof(HotkeyAction.StopRecording)] = new() { Modifiers = ["Ctrl", "Shift"], Key = "S" },
            [nameof(HotkeyAction.StartPlayback)] = new() { Modifiers = ["Ctrl", "Shift"], Key = "P" },
            [nameof(HotkeyAction.PausePlayback)] = new() { Modifiers = ["Ctrl", "Shift"], Key = "Space" },
            [nameof(HotkeyAction.EmergencyStop)] = new() { Modifiers = ["Ctrl", "Shift"], Key = "X" },
            [nameof(HotkeyAction.PickCoordinate)] = new() { Modifiers = ["Ctrl", "Shift"], Key = "C" },
        };

    /// <summary>用默认值填满缺失项（手改 JSON 删掉某段时不至于空绑定）。</summary>
    public AppSettings Normalize()
    {
        if (string.IsNullOrWhiteSpace(Language))
        {
            Language = DefaultLanguage;
        }

        if (string.IsNullOrWhiteSpace(Theme))
        {
            Theme = DefaultTheme;
        }

        if (WindowWidth <= 0)
        {
            WindowWidth = DefaultWidth;
        }

        if (WindowHeight <= 0)
        {
            WindowHeight = DefaultHeight;
        }

        foreach (var (action, setting) in DefaultHotkeys)
        {
            if (!Hotkeys.TryGetValue(action, out var current) ||
                string.IsNullOrWhiteSpace(current.Key))
            {
                Hotkeys[action] = new HotkeySetting
                {
                    Modifiers = [.. setting.Modifiers],
                    Key = setting.Key,
                };
            }
        }

        return this;
    }

    /// <summary>取某个功能的热键；缺项时回退默认值。</summary>
    public HotkeyBinding ResolveHotkey(HotkeyAction action)
    {
        var name = action.ToString();
        if (Hotkeys.TryGetValue(name, out var setting) && !string.IsNullOrWhiteSpace(setting.Key))
        {
            return new HotkeyBinding(action, [.. setting.Modifiers], setting.Key);
        }

        var fallback = DefaultHotkeys[name];
        return new HotkeyBinding(action, [.. fallback.Modifiers], fallback.Key);
    }
}

/// <summary>
/// 配置读写：文件固定在**程序目录**下的 config.json。
/// 程序目录不可写时（例如装在 Program Files）退到 LocalAppData，并把原因记在 <see cref="LastError"/>，
/// 避免「设置悄悄不保存」这种最难查的故障。
/// </summary>
public sealed class SettingsStore
{
    private const string FileName = "config.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _primaryDirectory;
    private readonly string _fallbackPath;
    private string? _activePath;

    /// <summary>最近一次保存/加载的错误说明；正常时为 null。</summary>
    public string? LastError { get; private set; }

    /// <summary>当前实际使用的配置文件路径。</summary>
    public string Path => _activePath ?? System.IO.Path.Combine(_primaryDirectory, FileName);

    /// <summary>
    /// 程序目录优先；默认取 EXE 所在目录。
    /// fallbackPath 仅用于测试注入，正常运行时是 %LocalAppData%/MouseAutomator/config.json。
    /// </summary>
    public SettingsStore(string? primaryDirectory = null, string? fallbackPath = null)
    {
        _primaryDirectory = primaryDirectory ?? AppContext.BaseDirectory;
        _fallbackPath = fallbackPath ?? DefaultFallbackPath();
    }

    /// <summary>加载配置；文件缺失/损坏时返回默认值并保证字段完整。</summary>
    public AppSettings Load()
    {
        var primaryPath = System.IO.Path.Combine(_primaryDirectory, FileName);

        foreach (var candidate in Candidates(primaryPath))
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                var json = File.ReadAllText(candidate);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (loaded is not null)
                {
                    _activePath = candidate;
                    Current = loaded.Normalize();
                    return Current;
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // 损坏的配置不该让程序启动失败：保留错误说明，按默认值继续。
                LastError = $"{candidate}: {ex.Message}";
            }
        }

        _activePath = primaryPath;
        Current = new AppSettings().Normalize();
        return Current;
    }

    /// <summary>当前生效的配置对象（Load 之后可用）。</summary>
    public AppSettings Current { get; private set; } = new();

    /// <summary>保存配置；返回是否成功（失败不抛，错误原因在 <see cref="LastError"/>）。</summary>
    public bool Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        foreach (var target in SaveTargets())
        {
            try
            {
                var directory = System.IO.Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonSerializer.Serialize(settings, JsonOptions);

                // 先写临时文件再替换：中途崩溃不会留下半截 JSON。
                var temp = target + ".tmp";
                File.WriteAllText(temp, json);
                File.Move(temp, target, overwrite: true);

                _activePath = target;
                Current = settings;
                LastError = null;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                LastError = $"{target}: {ex.Message}";
            }
        }

        return false;
    }

    /// <summary>读取顺序：程序目录 → 回退目录。</summary>
    private IEnumerable<string> Candidates(string primaryPath)
    {
        yield return primaryPath;
        yield return _fallbackPath;
    }

    /// <summary>写入顺序：程序目录优先，失败后退到 LocalAppData。</summary>
    private IEnumerable<string> SaveTargets()
    {
        yield return _activePath ?? System.IO.Path.Combine(_primaryDirectory, FileName);
        yield return _fallbackPath;
    }

    private static string DefaultFallbackPath() => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MouseAutomator",
        FileName);
}
