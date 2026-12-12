using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using MouseAutomator.Core.Recording;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>多选删除与录制实时回显的回归测试。</summary>
public class MultiSelectAndRecordingTests
{
    [Fact]
    public void RemoveAll_DeletesAllTargets_KeepsOrderOfRest()
    {
        var a = new ClickAction();
        var b = new DelayAction();
        var c = new KeyAction();
        var d = new WheelAction();
        var list = new List<ActionBase> { a, b, c, d };

        var (removed, _) = TimelineMath.RemoveAll(list, new ActionBase[] { b, d });

        Assert.Equal(2, removed);
        Assert.Equal(new ActionBase[] { a, c }, list.ToArray());
    }

    [Fact]
    public void RemoveAll_EmptyInput_IsNoOp()
    {
        var list = new List<ActionBase> { new ClickAction() };

        var (removed, next) = TimelineMath.RemoveAll(list, []);

        Assert.Equal(0, removed);
        Assert.Null(next);
        Assert.Single(list);
    }

    [Fact]
    public void RemoveAll_AllSelected_LeavesEmpty()
    {
        var a = new ClickAction();
        var b = new DelayAction();
        var list = new List<ActionBase> { a, b };

        var (removed, next) = TimelineMath.RemoveAll(list, new ActionBase[] { a, b });

        Assert.Equal(2, removed);
        Assert.Empty(list);
        Assert.Null(next);
    }

    [Fact]
    public void RemoveAll_SelectsNeighbourAtFirstRemovedIndex()
    {
        var a = new ClickAction();
        var b = new DelayAction();
        var c = new KeyAction();
        var list = new List<ActionBase> { a, b, c };

        var (_, next) = TimelineMath.RemoveAll(list, new ActionBase[] { b });

        Assert.Same(c, next); // 删中间后选中原位置上的下一个
    }

    [Fact]
    public void RemoveAll_RemovingLast_SelectsNewLast()
    {
        var a = new ClickAction();
        var b = new DelayAction();
        var list = new List<ActionBase> { a, b };

        var (_, next) = TimelineMath.RemoveAll(list, new ActionBase[] { b });

        Assert.Same(a, next);
    }

    [Fact]
    public void Recorder_RaisesActionRecorded_ForEveryEmittedAction()
    {
        var recorder = new EventRecorder();
        var emitted = new List<ActionBase>();
        recorder.ActionRecorded += (_, action) => emitted.Add(action);
        recorder.Start();

        var t = DateTimeOffset.UnixEpoch;
        recorder.Push(new RawInputEvent(RawEventKind.KeyDown, t, new(0, 0), KeyCode: "A"));
        recorder.Push(new RawInputEvent(RawEventKind.Wheel, t, new(5, 5), WheelDelta: 120));
        recorder.Push(new RawInputEvent(RawEventKind.MouseDown, t, new(10, 10), MouseButton.Left));
        recorder.Push(new RawInputEvent(RawEventKind.MouseUp, t.AddMilliseconds(30), new(10, 10), MouseButton.Left));

        Assert.Equal(3, emitted.Count);
        Assert.IsType<KeyAction>(emitted[0]);
        Assert.IsType<WheelAction>(emitted[1]);
        Assert.IsType<ClickAction>(emitted[2]);
    }

    [Fact]
    public void Recorder_EmittedActions_AreSameInstancesAsReturnedScript()
    {
        var recorder = new EventRecorder();
        var emitted = new List<ActionBase>();
        recorder.ActionRecorded += (_, a) => emitted.Add(a);
        recorder.Start();

        recorder.Push(new RawInputEvent(RawEventKind.KeyDown, DateTimeOffset.UnixEpoch, new(0, 0), KeyCode: "B"));
        var script = recorder.Stop();

        // 界面实时追加的对象必须与最终脚本里的是同一批，否则会重复或丢失。
        Assert.Single(script.Actions);
        Assert.Same(emitted[0], script.Actions[0]);
    }

    [Fact]
    public void Recorder_ActionRecorded_NotRaisedAfterStop()
    {
        var recorder = new EventRecorder();
        var count = 0;
        recorder.ActionRecorded += (_, _) => count++;
        recorder.Start();
        recorder.Stop();

        recorder.Push(new RawInputEvent(RawEventKind.KeyDown, DateTimeOffset.UnixEpoch, new(0, 0), KeyCode: "C"));

        Assert.Equal(0, count);
    }
}
