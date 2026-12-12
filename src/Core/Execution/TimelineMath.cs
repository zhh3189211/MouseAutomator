using MouseAutomator.Core.Models;

namespace MouseAutomator.Core.Execution;

/// <summary>时间轴推导：从动作序列算出时间轴块。纯函数，UI 与测试共用。</summary>
public static class TimelineMath
{
    /// <param name="StartMs">槽位起点（上一个动作结束的时刻），即延时开始的时刻。</param>
    /// <param name="DelayMs">本动作的前置延时。</param>
    /// <param name="DurationMs">本动作的执行时长。</param>
    /// <param name="EndMs">本动作结束时刻 = StartMs + DelayMs + DurationMs。</param>
    public readonly record struct Segment(
        ActionBase Action,
        double StartMs,
        double DelayMs,
        double DurationMs,
        double EndMs)
    {
        /// <summary>真正开始执行的时刻（延时结束之后）。时间轴块必须按这个位置绘制。</summary>
        public double ExecutionStartMs => StartMs + DelayMs;
    }

    /// <summary>时长口径统一走 ActionBase.GetDurationMs，避免与拖拽编辑各算一套。</summary>
    public static double GetDuration(ActionBase action) => action.GetDurationMs();

    /// <summary>按序推导各段时间。StartMs 为该动作开始前的累计时刻，EndMs 含本动作时长与前置延时。</summary>
    public static List<Segment> Build(IEnumerable<ActionBase> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var result = new List<Segment>();
        var cursor = 0.0;
        foreach (var action in actions)
        {
            var duration = GetDuration(action);
            // 前置延时同样钳制为非负，避免负输入让时间轴倒流。
            var delay = Math.Max(0, action.DelayBeforeMs);
            result.Add(new Segment(action, cursor, delay, duration, cursor + delay + duration));
            cursor += delay + duration;
        }

        return result;
    }

    public static double TotalDuration(IEnumerable<ActionBase> actions) =>
        Build(actions).LastOrDefault().EndMs;

    /// <summary>
    /// 从序列中移除指定动作，返回 (被删数量, 删除后应选中的邻近动作)。
    /// 邻近动作取「被删位置中最小下标」在删除后对应位置，越界则取最后一项。
    /// </summary>
    public static (int Removed, ActionBase? NextSelected) RemoveAll(
        IList<ActionBase> actions, IEnumerable<ActionBase> targets)
    {
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(targets);

        var set = new HashSet<ActionBase>(targets);
        if (set.Count == 0)
        {
            return (0, null);
        }

        var firstIndex = -1;
        for (var i = 0; i < actions.Count; i++)
        {
            if (set.Contains(actions[i]))
            {
                firstIndex = i;
                break;
            }
        }

        var removed = 0;
        for (var i = actions.Count - 1; i >= 0; i--)
        {
            if (set.Contains(actions[i]))
            {
                actions.RemoveAt(i);
                removed++;
            }
        }

        if (actions.Count == 0)
        {
            return (removed, null);
        }

        var next = Math.Min(Math.Max(0, firstIndex), actions.Count - 1);
        return (removed, actions[next]);
    }
}
