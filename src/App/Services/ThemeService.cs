using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MouseAutomator.App.Services;

/// <summary>皮肤元数据（单一事实源来自 skin-themes.json 的 style 段）。</summary>
public sealed class SkinInfo
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string NameEn { get; init; }
    public bool IsDark { get; init; }
    public required string FontBody { get; init; }
    public required string FontDisplay { get; init; }
    public required string FontMono { get; init; }
    public double RadiusPanel { get; init; }
    public double RadiusButton { get; init; }
    public double RadiusCard { get; init; }
    public required string Texture { get; init; }
    public required string IconPack { get; init; }
    public required string Intensity { get; init; }
    public required string Motif { get; init; }
}

/// <summary>
/// 换肤服务：从嵌入式 skin-themes.json 读取 15 款皮肤，
/// 把 8 维度 Token 写入 Application.Resources 供全 UI 绑定。
/// 组件只引用语义键，不出现色值；色值只存在于 JSON 单一事实源。
/// </summary>
public sealed class ThemeService : INotifyPropertyChanged
{
    private readonly Dictionary<string, JsonElement> _skins = [];
    private string _currentId = "bamboo";

    public event EventHandler<string>? ThemeChanged;
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    /// <summary>当前插画背景画刷，供整窗绑定；换肤时替换对象引用即触发 UI 更新。</summary>
    private ImageBrush _backdrop = null!;
    public ImageBrush Backdrop => _backdrop;

    public IReadOnlyList<SkinInfo> AvailableSkins { get; }

    public string CurrentId => _currentId;

    /// <summary>当前皮肤的插画背景 URI（WPF Resource 打包）。</summary>
    public Uri BackdropUri => new(
        $"pack://application:,,,/Resources/Backdrops/{_currentId}.jpg", UriKind.Absolute);

    public ThemeService()
    {
        using var stream = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream("MouseAutomator.Skins")
            ?? throw new InvalidOperationException("未能加载皮肤主题资源");
        using var doc = JsonDocument.Parse(stream);

        foreach (var property in doc.RootElement.EnumerateObject())
        {
            _skins[property.Name] = property.Value.Clone();
        }

        AvailableSkins = _skins.Values
            .Select(ParseInfo)
            .OrderBy(s => s.Id == "bamboo" ? 0 : 1)
            .ToList();
    }

    private static SkinInfo ParseInfo(JsonElement e)
    {
        var style = e.GetProperty("style");
        return new SkinInfo
        {
            Id = e.GetProperty("id").GetString()!,
            Name = e.GetProperty("name").GetString()!,
            NameEn = e.GetProperty("nameEn").GetString()!,
            IsDark = e.GetProperty("isDark").GetBoolean(),
            FontBody = style.GetProperty("fontBody").GetString()!,
            FontDisplay = style.GetProperty("fontDisplay").GetString()!,
            FontMono = style.GetProperty("fontMono").GetString()!,
            RadiusPanel = ParsePx(style.GetProperty("radiusPanel")),
            RadiusButton = ParsePx(style.GetProperty("radiusButton")),
            RadiusCard = ParsePx(style.GetProperty("radiusCard")),
            Texture = style.GetProperty("texture").GetString()!,
            IconPack = style.GetProperty("iconPack").GetString()!,
            Intensity = style.GetProperty("intensity").GetString()!,
            Motif = style.GetProperty("motif").GetString()!,
        };
    }

    private static double ParsePx(JsonElement e) =>
        e.ValueKind == JsonValueKind.Number ? e.GetDouble() : ParsePx(e.GetString() ?? "8");

    private static double ParsePx(string s) =>
        double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 8;

    public void Apply(string id)
    {
        if (!_skins.TryGetValue(id, out var skin))
        {
            throw new ArgumentException($"未知皮肤：{id}", nameof(id));
        }

        _currentId = id;
        var resources = Application.Current.Resources;

        // 维度 1：颜色（三层 Token 的语义层 → 组件层）
        var tokens = skin.GetProperty("tokens");
        ApplyGroup(resources, tokens.GetProperty("bg"), "Bg");
        ApplyGroup(resources, tokens.GetProperty("border"), "Border");
        ApplyGroup(resources, tokens.GetProperty("fg"), "Fg");
        ApplyGroup(resources, tokens.GetProperty("accent"), "Accent");
        ApplyGroup(resources, tokens.GetProperty("status"), "Status");

        // 下拉项交互态：由强调色派生，保证深色/浅色皮肤下都跟随主题，不出现白块。
        resources["BgHover"] = new SolidColorBrush(ParseColor(
            tokens.GetProperty("accent").GetProperty("soft").GetString()!));
        resources["BgSelected"] = new SolidColorBrush(ParseColor(
            tokens.GetProperty("bg").GetProperty("subtle").GetString()!));

        // 维度 2-4, 7-8：字体 / 圆角 / 图标包 / 装饰强度
        var style = skin.GetProperty("style");
        resources["FontBody"] = ParseFontFamily(style.GetProperty("fontBody").GetString()!);
        resources["FontDisplay"] = ParseFontFamily(style.GetProperty("fontDisplay").GetString()!);
        resources["FontMono"] = ParseFontFamily(style.GetProperty("fontMono").GetString()!);
        // WPF 的 CornerRadius 属性需要 CornerRadius 对象，不能是裸 double。
        var radiusButton = ParsePx(style.GetProperty("radiusButton"));
        resources["RadiusButton"] = new CornerRadius(radiusButton);
        resources["RadiusPanel"] = new CornerRadius(ParsePx(style.GetProperty("radiusPanel")));
        resources["RadiusCard"] = new CornerRadius(ParsePx(style.GetProperty("radiusCard")));
        resources["IconPack"] = style.GetProperty("iconPack").GetString()!;
        resources["Intensity"] = style.GetProperty("intensity").GetString()!;
        resources["Texture"] = style.GetProperty("texture").GetString()!;
        resources["Motif"] = style.GetProperty("motif").GetString()!;

        // 维度 5-6：纹理键 + 插画背景画刷（7 层构图生成的 <id>.jpg）
        resources["SkinId"] = id;
        resources["IsDarkSkin"] = skin.GetProperty("isDark").GetBoolean();
        var image = new BitmapImage(new Uri($"pack://application:,,,/Resources/Backdrops/{id}.jpg", UriKind.Absolute));
        _backdrop = new ImageBrush(image) { Stretch = Stretch.UniformToFill };
        resources["BackdropBrush"] = _backdrop;

        ThemeChanged?.Invoke(this, id);
        OnPropertyChanged(nameof(Backdrop));
    }

    private static void ApplyGroup(ResourceDictionary resources, JsonElement group, string prefix)
    {
        foreach (var item in group.EnumerateObject())
        {
            var key = char.ToUpperInvariant(item.Name[0]) + item.Name[1..];
            resources[$"{prefix}{key}"] = new SolidColorBrush(ParseColor(item.Value.GetString()!));
        }
    }

    private static Color ParseColor(string hex)
    {
        var s = hex.TrimStart('#');
        return Color.FromArgb(
            0xFF,
            byte.Parse(s[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static FontFamily ParseFontFamily(string stack)
    {
        // JSON 字体栈带引号，取第一个字体族作为主字体，其余由 WPF 回退机制处理。
        var first = stack.Trim().Trim('"');
        var end = first.IndexOf('"');
        if (end > 0)
        {
            first = first[..end];
        }

        return new FontFamily(first);
    }
}
