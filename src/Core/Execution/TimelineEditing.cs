using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Execution;

/// <summary>时间轴上拖拽块的手法。</summary>
public enum TimelineDragMode
{
    /// <summary>整块平移：开始与结束都移动，时长不变。</summary>
    Move,

    /// <summary>只拖左边缘：结束不变，开始后移/前移（时长随之缩短/延长）。</summary>
    ResizeStart,

    /// <summary>只拖右边缘：开始不变，结束移动（时长随之延长/缩短）。</summary>
    ResizeEnd,
}

/// <summary>
/// 把时间轴上的拖拽换算成动作参数修改。
/// 时间轴是顺序串联结构，因此「改变开始时间」等价于改本动作的 DelayBeforeMs；
/// 「改变时长」直接改动作自身的时长字段。纯函数，便于测试。
/// </summary>
public static class TimelineEditing
{
    /// <summary>时长下限，保证块仍有可点宽度，也不会退化成 0 导致后续无法拖拽。</summary>
    public const int MinDurationMs = 10;

    /// <summary>
    /// 对动作应用一次拖拽产生的毫秒增量。
    /// </summary>
    /// <param name="action">目标动作。</param>
    /// <param name="mode">拖拽手法。</param>
    /// <param name="deltaMs">拖拽位移换算出的毫秒增量（向右为正）。</param>
    /// <returns>是否真的改动了动作参数。</returns>
    public static bool Apply(ActionBase action, TimelineDragMode mode, int deltaMs)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (deltaMs == 0)
        {
            return false;
        }

        return mode switch
        {
            TimelineDragMode.Move => ApplyMove(action, deltaMs),
            TimelineDragMode.ResizeStart => ApplyResizeStart(action, deltaMs),
            TimelineDragMode.ResizeEnd => ApplyResizeEnd(action, deltaMs),
            _ => false,
        };
    }

    /// <summary>整块平移：只动前置延时，时长保持不变。</summary>
    private static bool ApplyMove(ActionBase action, int deltaMs)
    {
        var next = action.DelayBeforeMs + deltaMs;
        if (next < 0)
        {
            next = 0; // 不能把开始时间推到序列起点之前
        }

        if (next == action.DelayBeforeMs)
        {
            return false;
        }

        action.DelayBeforeMs = next;
        return true;
    }

    /// <summary>拖左边缘：结束点不变 → 前置延时与时长反向变化。</summary>
    private static bool ApplyResizeStart(ActionBase action, int deltaMs)
    {
        var duration = action.GetDurationMs();
        var newDelay = action.DelayBeforeMs + deltaMs;
        var newDuration = duration - deltaMs;

        // 左边缘不能越过起点，也不能把时长压到下限。
        if (newDelay < 0)
        {
            var fix = -newDelay;
            newDelay = 0;
            newDuration = duration - deltaMs + fix;
        }

        if (newDuration < MinDurationMs)
        {
            var fix = MinDurationMs - newDuration;
            newDelay -= fix;
            newDuration = MinDurationMs;
            if (newDelay < 0)
            {
                newDelay = 0;
            }
        }

        if (newDelay == action.DelayBeforeMs && newDuration == duration)
        {
            return false;
        }

        action.DelayBeforeMs = newDelay;
        action.SetDurationMs(newDuration);
        return true;
    }

    /// <summary>拖右边缘：开始点不变 → 只改时长。</summary>
    private static bool ApplyResizeEnd(ActionBase action, int deltaMs)
    {
        var duration = action.GetDurationMs();
        var next = duration + deltaMs;
        if (next < MinDurationMs)
        {
            next = MinDurationMs;
        }

        if (next == duration)
        {
            return false;
        }

        action.SetDurationMs(next);
        return true;
    }
}
