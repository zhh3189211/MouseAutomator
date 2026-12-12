using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Windows;

namespace MouseAutomator.App.Services;

/// <summary>
/// 多语言服务：从嵌入式 JSON 语言包读取键值，缺失键回退到 en-US，
/// 再缺失则回退到键名本身。切换语言时触发属性变更，XAML 重新绑定。
/// </summary>
public sealed class LocalizationService : INotifyPropertyChanged
{
    private static readonly string[] Bundles = ["zh-CN", "en-US", "es-ES", "fr-FR", "ru-RU", "de-DE"];
    private readonly Dictionary<string, Dictionary<string, string>> _catalogs = [];
    // 默认语言为英语（用户要求）；配置文件里的 language 会覆盖它。
    private string _currentCulture = "en-US";

    public event PropertyChangedEventHandler? PropertyChanged;

    public IReadOnlyList<string> SupportedCultures => Bundles;

    public string CurrentCulture
    {
        get => _currentCulture;
        set
        {
            if (_currentCulture == value)
            {
                return;
            }

            if (!_catalogs.ContainsKey(value))
            {
                throw new ArgumentException($"不支持的语言：{value}", nameof(value));
            }

            _currentCulture = value;
            // WPF 的索引器绑定（Path=[key]）监听的是 "Item[]"，不是 "Item"。
            // 只发 "Item" 会导致切换语言后界面文字不刷新。
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item"));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentCulture)));
        }
    }

    /// <summary>索引器供 XAML 绑定：{Binding Source={StaticResource Loc}, Path=[app.title]}</summary>
    public string this[string key] => Get(key);

    public LocalizationService()
    {
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var culture in Bundles)
        {
            var resourceName = $"MouseAutomator.App.Resources.Localization.{culture}.json";
            using var stream = assembly.GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"未能加载语言包：{culture}");
            using var doc = JsonDocument.Parse(stream);
            _catalogs[culture] = doc.RootElement.EnumerateObject()
                .ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty);
        }
    }

    public string Get(string key)
    {
        if (_catalogs.TryGetValue(_currentCulture, out var current) &&
            current.TryGetValue(key, out var value))
        {
            return value;
        }

        if (_catalogs.TryGetValue("en-US", out var fallback) &&
            fallback.TryGetValue(key, out var fallbackValue))
        {
            return fallbackValue;
        }

        return key;
    }

    /// <summary>
    /// 判断脚本名是否为各语言下的「未命名」占位名。
    /// 用于切语言时只翻译默认名，用户自己命名的脚本一律不动。
    /// </summary>
    public bool IsUntitledName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return true;
        }

        return _catalogs.Values.Any(c =>
            c.TryGetValue("script.untitled", out var value) && value == name);
    }

}
