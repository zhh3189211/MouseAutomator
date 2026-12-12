using MouseAutomator.Core.Abstractions;
using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Execution;

/// <summary>回放运行状态。</summary>
public enum PlaybackState
{
    Idle,
    Running,
    Paused,
    Stopped,
}

/// <summary>回放调度器：串行执行、循环次数、倍速、暂停与急停。</summary>
public sealed class PlaybackEngine
{
    private readonly HandlerRegistry _registry;
    private readonly IClock _clock;
    private CancellationTokenSource? _cts;
    private TaskCompletionSource? _pauseGate;

    public PlaybackEngine(HandlerRegistry registry, IClock clock)
    {
        _registry = registry;
        _clock = clock;
    }

    public PlaybackState State { get; private set; } = PlaybackState.Idle;

    /// <summary>急停：取消当前执行，不可恢复。</summary>
    public void EmergencyStop()
    {
        if (State is PlaybackState.Running or PlaybackState.Paused)
        {
            _cts?.Cancel();
            _pauseGate?.TrySetResult();
        }
    }

    public void Pause()
    {
        if (State == PlaybackState.Running)
        {
            State = PlaybackState.Paused;
            _pauseGate ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
    }

    public void Resume()
    {
        if (State == PlaybackState.Paused)
        {
            State = PlaybackState.Running;
            _pauseGate?.TrySetResult();
            _pauseGate = null;
        }
    }

    public async Task RunAsync(
        Script script,
        IInputSink sink,
        int? loopOverride = null,
        double? speedOverride = null,
        CancellationToken externalToken = default)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(sink);

        if (State != PlaybackState.Idle)
        {
            throw new InvalidOperationException("回放引擎正忙");
        }

        var speed = speedOverride ?? script.SpeedMultiplier;
        if (speed <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(speedOverride), "倍速必须大于 0");
        }

        var loops = loopOverride ?? script.LoopCount;
        if (loops < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(loopOverride), "执行次数不能为负数");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
        _cts = linked;
        State = PlaybackState.Running;
        // 倍速作用于所有延时（含 PressMs、拖拽步进、重复间隔），统一交给 ScaledClock。
        var scaledClock = new ScaledClock(_clock, speed);

        try
        {
            for (var loop = 0; loops == 0 || loop < loops; loop++)
            {
                foreach (var action in script.Actions)
                {
                    if (!action.Enabled)
                    {
                        continue;
                    }

                    // 每轮让出线程：零延时的无限循环也必须能被急停/取消打断，否则会冻结 UI。
                    await Task.Yield();
                    linked.Token.ThrowIfCancellationRequested();
                    await WaitIfPausedAsync(linked.Token).ConfigureAwait(false);

                    if (action.DelayBeforeMs > 0)
                    {
                        await scaledClock.DelayAsync(
                            TimeSpan.FromMilliseconds(action.DelayBeforeMs), linked.Token).ConfigureAwait(false);
                    }

                    var handler = _registry.Get(action.Kind);
                    await handler.ExecuteAsync(action, sink, scaledClock, linked.Token).ConfigureAwait(false);
                }

                if (script.LoopIntervalMs > 0 && (loops == 0 || loop < loops - 1))
                {
                    await scaledClock.DelayAsync(
                        TimeSpan.FromMilliseconds(script.LoopIntervalMs), linked.Token).ConfigureAwait(false);
                }
            }

            State = PlaybackState.Stopped;
        }
        catch (OperationCanceledException)
        {
            State = PlaybackState.Stopped;
            throw;
        }
        finally
        {
            _cts = null;
            _pauseGate = null;
        }
    }

    private async Task WaitIfPausedAsync(CancellationToken token)
    {
        while (State == PlaybackState.Paused)
        {
            var gate = _pauseGate;
            if (gate is null)
            {
                break;
            }

            await gate.Task.WaitAsync(token).ConfigureAwait(false);
        }
    }
}
