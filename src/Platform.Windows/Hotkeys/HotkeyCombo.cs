namespace MouseAutomator.Platform.Windows.Hotkeys;

/// <summary>
/// 组合键的规范化与格式化。纯函数，供界面捕获与热键匹配共用，
/// 保证「捕获出的字符串」与「钩子回调时的匹配字符串」始终一致。
/// </summary>
public static class HotkeyCombo
{
    /// <summary>固定修饰键顺序，避免 Ctrl+Shift 与 Shift+Ctrl 显示成两种写法。</summary>
    private static readonly string[] ModifierOrder = ["Ctrl", "Shift", "Alt", "Win"];

    public static bool IsModifier(string key) =>
        ModifierOrder.Contains(key, StringComparer.OrdinalIgnoreCase);

    /// <summary>按 Ctrl → Shift → Alt → 主键 的顺序拼出组合键文本。</summary>
    public static string Format(IEnumerable<string> modifiers, string mainKey)
    {
        var set = new HashSet<string>(modifiers.Where(IsModifier), StringComparer.OrdinalIgnoreCase);
        var ordered = ModifierOrder.Where(m => set.Contains(m)).ToList();

        var body = string.Join("+", ordered);
        return ordered.Count == 0 ? mainKey : $"{body}+{mainKey}";
    }

    /// <summary>把捕获到的修饰键布尔值与主键组合成绑定。</summary>
    public static HotkeyBinding Create(
        HotkeyAction action, bool ctrl, bool shift, bool alt, string mainKey)
    {
        var modifiers = new List<string>(3);
        if (ctrl)
        {
            modifiers.Add("Ctrl");
        }

        if (shift)
        {
            modifiers.Add("Shift");
        }

        if (alt)
        {
            modifiers.Add("Alt");
        }

        return new HotkeyBinding(action, [.. modifiers], mainKey);
    }

    /// <summary>校验一条绑定是否可用：必须有主键，且主键不能是修饰键本身。</summary>
    public static bool IsUsable(HotkeyBinding binding) =>
        !string.IsNullOrWhiteSpace(binding.Key) && !IsModifier(binding.Key);
}
