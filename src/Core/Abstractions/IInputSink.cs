using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Abstractions;

/// <summary>输入注入抽象：Core 只依赖它，平台实现放进 Platform.Windows。</summary>
public interface IInputSink
{
    void MoveTo(ScreenPoint point);
    void MouseDown(MouseButton button);
    void MouseUp(MouseButton button);
    void KeyDown(string keyCode);
    void KeyUp(string keyCode);

    /// <summary>Delta 正为向上、负为向下。</summary>
    void Wheel(int delta);
}

/// <summary>事件源抽象：全局钩子实现它，录制器只依赖它。</summary>
public interface IEventSource : IDisposable
{
    event EventHandler<RawInputEvent>? InputOccurred;
    void Start();
    void Stop();
}
