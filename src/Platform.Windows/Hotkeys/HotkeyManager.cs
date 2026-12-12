using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Input;

namespace MouseAutomator.Platform.Windows.Hotkeys;

/// <summary>热键动作枚举。急停必须全局可用。</summary>
public enum HotkeyAction
{
    StartRecording,
    StopRecording,
    StartPlayback,
    PausePlayback,
    EmergencyStop,
    PickCoordinate,
}

/// <summary>热键绑定：动作 + 修饰键 + 主键。</summary>
public sealed record HotkeyBinding(
    HotkeyAction Action,
    string[] Modifiers,
    string Key);

/// <summary>
/// 全局热键管理器：依赖事件源抽象，可注入测试替身。
/// 复用低级键盘钩子，无需 RegisterHotKey 与窗口句柄，因此不受窗口焦点限制。
/// </summary>
public sealed class HotkeyManager : IDisposable
{
    private readonly IEventSource _source;
    private readonly Dictionary<string, HotkeyBinding> _bindings = [];
    private readonly HashSet<string> _heldModifiers = [];
    private bool _started;

    public event EventHandler<HotkeyAction>? HotkeyPressed;

    public HotkeyManager(IEventSource source)
    {
        _source = source;
    }

    /// <summary>
    /// 注册绑定。注册前先移除同一功能的旧绑定，
    /// 避免改绑后旧组合键仍然生效（一个功能两个热键）。
    /// 同一组合键被不同功能注册时，后注册者覆盖前者。
    /// </summary>
    public void Register(HotkeyBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        Unregister(binding.Action);
        _bindings[ComboKey(binding.Modifiers, binding.Key)] = binding;
    }

    /// <summary>
    /// 重绑前先移除该功能已有的所有组合键。
    /// 否则改绑后旧组合键仍然生效，会出现「一个功能两个热键」。
    /// </summary>
    public void Unregister(HotkeyAction action)
    {
        var stale = _bindings
            .Where(p => p.Value.Action == action)
            .Select(p => p.Key)
            .ToList();

        foreach (var key in stale)
        {
            _bindings.Remove(key);
        }
    }

    /// <summary>当前某功能绑定的组合键文本；未绑定时返回空串。</summary>
    public string Describe(HotkeyAction action)
    {
        var binding = _bindings.Values.FirstOrDefault(b => b.Action == action);
        return binding is null ? string.Empty : HotkeyCombo.Format(binding.Modifiers, binding.Key);
    }

    public void Clear() => _bindings.Clear();

    /// <summary>
    /// 判断一个按键事件是否属于已注册热键（或其修饰键），用于录制时过滤。
    /// 修饰键单独按下时也视为热键组成部分，避免 Ctrl/Shift 被录成 KeyAction。
    /// </summary>
    public bool IsHotkeyEvent(RawInputEvent raw)
    {
        if (raw.KeyCode is null)
        {
            return false;
        }

        var normalized = NormalizeKey(raw.KeyCode);
        if (IsModifier(normalized))
        {
            return true;
        }

        return _bindings.Values.Any(b =>
            string.Equals(NormalizeKey(b.Key), normalized, StringComparison.OrdinalIgnoreCase));
    }

    public void Start()
    {
        if (_started)
        {
            return;
        }

        _source.InputOccurred += OnInput;
        _source.Start();
        _started = true;
    }

    private void OnInput(object? sender, RawInputEvent raw)
    {
        if (raw.KeyCode is null)
        {
            return;
        }

        var normalized = NormalizeKey(raw.KeyCode);
        if (raw.Kind == RawEventKind.KeyDown)
        {
            if (IsModifier(normalized))
            {
                _heldModifiers.Add(normalized);
            }

            var combo = ComboKey(_heldModifiers.ToArray(), normalized);
            if (_bindings.TryGetValue(combo, out var binding))
            {
                HotkeyPressed?.Invoke(this, binding.Action);
            }
        }
        else if (raw.Kind == RawEventKind.KeyUp && IsModifier(normalized))
        {
            _heldModifiers.Remove(normalized);
        }
    }

    private static bool IsModifier(string key) => HotkeyCombo.IsModifier(key);

    private static string NormalizeKey(string key)
    {
        var upper = key.Trim().ToUpperInvariant();
        return upper switch
        {
            "CONTROL" => "Ctrl",
            "ESCAPE" => "Esc",
            _ => key.Trim(),
        };
    }

    private static string ComboKey(IEnumerable<string> modifiers, string key)
    {
        var mods = modifiers
            .Where(IsModifier)
            .Select(NormalizeKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase);
        return $"{string.Join("+", mods)}+{NormalizeKey(key)}".ToUpperInvariant();
    }

    public void Dispose()
    {
        if (_started)
        {
            _source.InputOccurred -= OnInput;
            _started = false;
        }
    }
}
