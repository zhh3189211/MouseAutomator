namespace MouseAutomator.Core.Models;

/// <summary>录制得到的原始事件（平台无关）。</summary>
public sealed record RawInputEvent(
    RawEventKind Kind,
    DateTimeOffset Timestamp,
    ScreenPoint Position,
    MouseButton Button = MouseButton.None,
    string? KeyCode = null,
    int WheelDelta = 0);

/// <summary>脚本：动作序列 + 循环/倍速/热键配置。</summary>
public sealed class Script
{
    /// <summary>新建脚本的默认名（界面层会用语言包覆盖，这里只作兜底）。</summary>
    public const string DefaultName = "未命名脚本";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = DefaultName;
    public string[] Tags { get; set; } = [];
    public int Version { get; set; } = 1;
    public List<ActionBase> Actions { get; set; } = [];
    public int LoopCount { get; set; } = 1;
    public int LoopIntervalMs { get; set; }
    public double SpeedMultiplier { get; set; } = 1.0;
    public string? HotkeyId { get; set; }
}
