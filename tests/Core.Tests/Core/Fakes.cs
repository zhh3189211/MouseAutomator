using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Models;

namespace MouseAutomator.Tests.Core;

/// <summary>假时钟：记录所有延时请求，立即完成，不真实等待。</summary>
public sealed class FakeClock : IClock
{
    public List<TimeSpan> Delays { get; } = [];
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Delays.Add(delay);
        Now += delay;
        return Task.CompletedTask;
    }

    public double TotalDelayMs => Delays.Sum(d => d.TotalMilliseconds);
}

/// <summary>假注入器：把每次输入调用记录为字符串，用于验证动作序列。</summary>
public sealed class RecordingSink : IInputSink
{
    public List<string> Calls { get; } = [];

    public void MoveTo(ScreenPoint point) => Calls.Add($"M:{point.X},{point.Y}");
    public void MouseDown(MouseButton button) => Calls.Add($"D:{button}");
    public void MouseUp(MouseButton button) => Calls.Add($"U:{button}");
    public void KeyDown(string keyCode) => Calls.Add($"KD:{keyCode}");
    public void KeyUp(string keyCode) => Calls.Add($"KU:{keyCode}");
    public void Wheel(int delta) => Calls.Add($"W:{delta}");

    public string Trace => string.Join("|", Calls);
}

/// <summary>假事件源：直接推送原始事件，用于录制测试。</summary>
public sealed class FakeEventSource : IEventSource
{
    public event EventHandler<RawInputEvent>? InputOccurred;

    public void Push(RawInputEvent raw) => InputOccurred?.Invoke(this, raw);
    public void Start() { }
    public void Stop() { }
    public void Dispose() { }
}
