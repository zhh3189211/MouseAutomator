using System.Globalization;
using System.Windows.Data;
using MouseAutomator.App.Services;
using MouseAutomator.Core.Models;

namespace MouseAutomator.App.ViewModels;

/// <summary>
/// 下拉项：值保持英文枚举名（程序用），显示用本地化文本（用户看）。
/// 这样切换语言时界面变、模型不变。
/// </summary>
public sealed class LocalizedOption(string value, string display)
{
    /// <summary>模型实际使用的值（如 "Click"）。</summary>
    public string Value { get; } = value;

    /// <summary>界面显示文本（如 "点击"）。</summary>
    public string Display { get; } = display;

    public override string ToString() => Display;
}

/// <summary>
/// 转换器共用的取词入口。
/// 设计器或单元测试里 App.Loc 可能尚未初始化，此时降级返回键名，不抛空引用。
/// </summary>
internal static class ConverterLocalization
{
    public static string Resolve(string key)
    {
        var loc = App.Loc;
        return loc is null ? key : loc[key];
    }
}

/// <summary>
/// 把动作类型枚举换成当前语言的名称。
/// 语言切换时由窗口 Language 变化触发重新求值。
/// </summary>
public sealed class KindToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ActionKind kind
            ? ConverterLocalization.Resolve($"kind.{kind.ToString().ToLowerInvariant()}")
            : value?.ToString() ?? string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("动作类型显示为只读，无需反向转换。");
}

/// <summary>把浮点缓动枚举换成当前语言名称。</summary>
public sealed class EasingToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            Easing.Linear => ConverterLocalization.Resolve("easing.linear"),
            Easing.EaseInOut => ConverterLocalization.Resolve("easing.easeInOut"),
            _ => value?.ToString() ?? string.Empty,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// 状态文本：值是语言键（如 status.ready）就取译文，是普通文本（如「已删除 3 个动作」）原样返回。
/// </summary>
public sealed class StatusToTextConverter : IValueConverter
{
    private const string KeyPrefix = "status.";

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = value as string ?? string.Empty;
        if (text.Length == 0)
        {
            return string.Empty;
        }

        // 只有形如 "status.xxx" 的才是语言键，其余是已经成文的提示，不能交给翻译再兜底（会原样返回键名）。
        return text.StartsWith(KeyPrefix, StringComparison.Ordinal)
            ? ConverterLocalization.Resolve(text)
            : text;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>把点击模式换成当前语言名称。</summary>
public sealed class ClickModeToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            ClickMode.Click => ConverterLocalization.Resolve("clickMode.click"),
            ClickMode.Down => ConverterLocalization.Resolve("clickMode.down"),
            ClickMode.Up => ConverterLocalization.Resolve("clickMode.up"),
            _ => value?.ToString() ?? string.Empty,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>把鼠标按键枚举换成当前语言名称。</summary>
public sealed class MouseButtonToTextConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value switch
        {
            MouseButton.Left => ConverterLocalization.Resolve("mouse.left"),
            MouseButton.Right => ConverterLocalization.Resolve("mouse.right"),
            MouseButton.Middle => ConverterLocalization.Resolve("mouse.middle"),
            _ => value?.ToString() ?? string.Empty,
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
