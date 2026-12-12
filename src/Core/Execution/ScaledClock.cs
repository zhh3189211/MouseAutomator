using MouseAutomator.Core.Abstractions;

namespace MouseAutomator.Core.Execution;

/// <summary>倍速时钟包装器：所有延时统一缩放，保证 PressMs、拖拽步进、重复间隔都按倍速执行。</summary>
internal sealed class ScaledClock : IClock
{
    private readonly IClock _inner;
    private readonly double _speed;

    public ScaledClock(IClock inner, double speed)
    {
        if (speed <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(speed), "倍速必须大于 0");
        }

        _inner = inner;
        _speed = speed;
    }

    public DateTimeOffset Now => _inner.Now;

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        var scaled = TimeSpan.FromMilliseconds(delay.TotalMilliseconds / _speed);
        return _inner.DelayAsync(scaled, cancellationToken);
    }
}
