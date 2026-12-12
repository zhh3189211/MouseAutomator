namespace MouseAutomator.App.Services;

/// <summary>
/// 点关闭按钮后要做什么。
/// 注意：这是**会话内**记忆，不写进 config.json —— 用户要求重启后必须重新询问。
/// </summary>
public enum CloseDecision
{
    /// <summary>弹窗询问（每次启动都从这个状态开始）。</summary>
    Ask,

    /// <summary>直接退出程序。</summary>
    Exit,

    /// <summary>最小化到托盘继续后台运行。</summary>
    Tray,
}
