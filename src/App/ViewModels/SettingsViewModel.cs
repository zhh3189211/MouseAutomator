using System.Collections.ObjectModel;
using MouseAutomator.App.Services;
using MouseAutomator.Platform.Windows.Hotkeys;

namespace MouseAutomator.App.ViewModels;

/// <summary>热键表格的一行：功能名 + 当前组合键 + 是否处于捕获态。</summary>
public sealed class HotkeyRowViewModel : ViewModelBase
{
    private string _comboText;
    private bool _isCapturing;

    public HotkeyRowViewModel(HotkeyAction action, string displayName, string comboText)
    {
        Action = action;
        DisplayName = displayName;
        _comboText = comboText;
    }

    public HotkeyAction Action { get; }

    public string DisplayName { get; }

    public string ComboText
    {
        get => _comboText;
        set => SetProperty(ref _comboText, value);
    }

    public bool IsCapturing
    {
        get => _isCapturing;
        set
        {
            if (SetProperty(ref _isCapturing, value))
            {
                OnPropertyChanged(nameof(ShownText));
            }
        }
    }

    /// <summary>捕获态时显示提示，而不是旧的组合键。</summary>
    public string ShownText => IsCapturing
        ? App.Text("hotkeys.capturing", "Press the key combination...")
        : ComboText;
}

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly ThemeService _theme;
    private readonly LocalizationService _loc;
    private readonly Func<HotkeyAction, string> _describe;
    private readonly Action<HotkeyBinding> _registerHotkey;
    private readonly SettingsStore? _store;

    /// <summary>当前生效的热键绑定，用于持久化（行的 ComboText 只是显示文本）。</summary>
    private readonly Dictionary<HotkeyAction, HotkeyBinding> _bindings = [];

    private string _selectedTheme = AppSettings.DefaultTheme;
    private string _selectedLanguage = AppSettings.DefaultLanguage;

    public IReadOnlyList<SkinInfo> Themes { get; }
    public IReadOnlyList<string> Languages { get; }

    /// <summary>
    /// 皮肤显示名：中文语言下用中文名，其余语言用英文名。
    /// 之前下拉列表直接取 Name，英文界面里会冒出「石墨 / 深空」。
    /// </summary>
    public string DisplayNameOfSkin(SkinInfo skin) =>
        _loc.CurrentCulture.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? skin.Name
            : skin.NameEn;

    /// <summary>当前语言下的皮肤显示名列表（顺序与 <see cref="Themes"/> 一致）。</summary>
    public IReadOnlyList<string> ThemeDisplayNames =>
        Themes.Select(DisplayNameOfSkin).ToList();
    public ObservableCollection<HotkeyRowViewModel> HotkeyRows { get; } = [];

    public string SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (SetProperty(ref _selectedTheme, value))
            {
                _theme.Apply(value);
                Persist();
            }
        }
    }

    public string SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (SetProperty(ref _selectedLanguage, value))
            {
                _loc.CurrentCulture = value;
                RefreshDisplayNames();
                Persist();
            }
        }
    }

    public SettingsViewModel(
        ThemeService theme,
        LocalizationService loc,
        Func<HotkeyAction, string> describe,
        Action<HotkeyBinding> registerHotkey,
        SettingsStore? store = null)
    {
        _theme = theme;
        _loc = loc;
        _describe = describe;
        _registerHotkey = registerHotkey;
        _store = store;
        Themes = theme.AvailableSkins;
        Languages = loc.SupportedCultures;
        _selectedTheme = theme.CurrentId;
        _selectedLanguage = loc.CurrentCulture;

        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            HotkeyRows.Add(new HotkeyRowViewModel(action, DisplayNameOf(action), _describe(action)));
        }

        ApplySavedHotkeys();
    }

    /// <summary>
    /// 把配置里保存的热键注册进全局管理器，并同步表格显示文本。
    /// 管理器此时是内置默认值，Register 会先清掉同功能的旧绑定，不会出现「一键两绑」。
    /// </summary>
    private void ApplySavedHotkeys()
    {
        if (_store is null)
        {
            return;
        }

        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var binding = _store.Current.ResolveHotkey(action);
            _bindings[action] = binding;
            _registerHotkey(binding);

            var row = HotkeyRows.FirstOrDefault(r => r.Action == action);
            if (row is not null)
            {
                row.ComboText = HotkeyCombo.Format(binding.Modifiers, binding.Key);
            }
        }
    }

    /// <summary>把语言/皮肤/热键写回 config.json；写失败不抛，原因保留在 store.LastError。</summary>
    private void Persist()
    {
        if (_store is null)
        {
            return;
        }

        var config = _store.Current;
        config.Language = _selectedLanguage;
        config.Theme = _selectedTheme;

        foreach (var (action, binding) in _bindings)
        {
            config.Hotkeys[action.ToString()] = new HotkeySetting
            {
                Modifiers = [.. binding.Modifiers],
                Key = binding.Key,
            };
        }

        _store.Save(config);
    }

    private static string DisplayNameOf(HotkeyAction action) =>
        // 功能名跟随语言，键名与枚举成员一致（hotkeyfn.StartRecording 等）；
        // App.Loc 未初始化（单测/设计器）时兜底为枚举名，不抛空引用。
        App.Text($"hotkeyfn.{action}", action.ToString());

    private void RefreshDisplayNames()
    {
        // 语言切换只改功能名（行对象里 DisplayName 不可变，调用方会重建行）；
        // 组合键文本必须沿用当前绑定，不能用 _describe —— 改绑后管理器与显示可能不同步。
        foreach (var row in HotkeyRows)
        {
            row.ComboText = _bindings.TryGetValue(row.Action, out var binding)
                ? HotkeyCombo.Format(binding.Modifiers, binding.Key)
                : _describe(row.Action);
        }
    }

    /// <summary>
    /// 语言切换后重建表格行：功能名要换成新语言，组合键沿用当前绑定。
    /// 直接替换集合内容（不是新集合），绑定不会断。
    /// </summary>
    public void RebuildHotkeyRows()
    {
        HotkeyRows.Clear();
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var text = _bindings.TryGetValue(action, out var binding)
                ? HotkeyCombo.Format(binding.Modifiers, binding.Key)
                : _describe(action);
            HotkeyRows.Add(new HotkeyRowViewModel(action, DisplayNameOf(action), text));
        }
    }

    /// <summary>捕获完成：写回绑定并立即生效。</summary>
    public bool ApplyCaptured(HotkeyRowViewModel row, HotkeyBinding binding)
    {
        if (!HotkeyCombo.IsUsable(binding))
        {
            row.IsCapturing = false;
            row.ComboText = _describe(row.Action);
            return false;
        }

        _registerHotkey(binding);
        _bindings[row.Action] = binding;
        row.ComboText = HotkeyCombo.Format(binding.Modifiers, binding.Key);
        row.IsCapturing = false;
        Persist();
        return true;
    }

    public void CancelCapture(HotkeyRowViewModel row)
    {
        row.IsCapturing = false;
        row.ComboText = _describe(row.Action);
    }
}
