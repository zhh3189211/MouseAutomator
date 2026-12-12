namespace MouseAutomator.Core.Models;

/// <summary>鼠标按键。None 用于未指定按键的场景。</summary>
public enum MouseButton
{
    None = 0,
    Left = 1,
    Right = 2,
    Middle = 3,
}

/// <summary>单击模式：Click=按下并松开；Down/Up=拆分按下与松开。</summary>
public enum ClickMode
{
    Click = 0,
    Down = 1,
    Up = 2,
}

/// <summary>键盘动作模式。</summary>
public enum KeyMode
{
    Press = 0,
    Down = 1,
    Up = 2,
}

/// <summary>缓动方式。默认 Linear，保证可预测。</summary>
public enum Easing
{
    Linear = 0,
    EaseInOut = 1,
}

/// <summary>动作类型判别器。新增动作类型时在此追加枚举值并注册 Handler。</summary>
public enum ActionKind
{
    Move = 0,
    Drag = 1,
    Click = 2,
    Key = 3,
    Wheel = 4,
    Delay = 5,
}

/// <summary>原始输入事件类型，录制层使用。</summary>
public enum RawEventKind
{
    MouseMove = 0,
    MouseDown = 1,
    MouseUp = 2,
    KeyDown = 3,
    KeyUp = 4,
    Wheel = 5,
}
