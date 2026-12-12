using MouseAutomator.Core.Models;
using MouseAutomator.Core.Recording;
using MouseAutomator.Core.Storage;
using MouseAutomator.Platform.Windows.Input;
using Xunit;

namespace MouseAutomator.Tests.Core;

public class RecordingStorageTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Recorder_PairsClickDownUp_WithPressDuration()
    {
        var recorder = new EventRecorder();
        recorder.Start();
        recorder.Push(new RawInputEvent(RawEventKind.MouseDown, T0, new(10, 10), MouseButton.Left));
        recorder.Push(new RawInputEvent(RawEventKind.MouseUp, T0.AddMilliseconds(120), new(10, 10), MouseButton.Left));
        var script = recorder.Stop("测试");

        var click = Assert.IsType<ClickAction>(Assert.Single(script.Actions));
        Assert.Equal(120, click.PressMs);
        Assert.Equal(ClickMode.Click, click.Mode);
        Assert.Equal(new ScreenPoint(10, 10), click.Position);
        Assert.False(recorder.IsRecording);
    }

    [Fact]
    public void Recorder_DownMoveUp_ProducesDrag()
    {
        var recorder = new EventRecorder();
        recorder.Start();
        recorder.Push(new RawInputEvent(RawEventKind.MouseDown, T0, new(10, 10), MouseButton.Left));
        recorder.Push(new RawInputEvent(RawEventKind.MouseMove, T0.AddMilliseconds(50), new(200, 80)));
        recorder.Push(new RawInputEvent(RawEventKind.MouseUp, T0.AddMilliseconds(150), new(200, 80), MouseButton.Left));
        var script = recorder.Stop();

        var drag = Assert.IsType<DragAction>(Assert.Single(script.Actions));
        Assert.Equal(new ScreenPoint(10, 10), drag.From);
        Assert.Equal(new ScreenPoint(200, 80), drag.To);
        Assert.Equal(150, drag.DurationMs);
    }

    [Fact]
    public void Recorder_IgnoresPushWhenNotRecording()
    {
        var recorder = new EventRecorder();
        recorder.Push(new RawInputEvent(RawEventKind.MouseDown, T0, new(0, 0), MouseButton.Left));
        var script = recorder.Stop();
        Assert.Empty(script.Actions);
    }

    [Fact]
    public void Recorder_RecordsTimeGapsBetweenActions()
    {
        var recorder = new EventRecorder();
        recorder.Start();
        recorder.Push(new RawInputEvent(RawEventKind.MouseDown, T0, new(1, 1), MouseButton.Left));
        recorder.Push(new RawInputEvent(RawEventKind.MouseUp, T0.AddMilliseconds(50), new(1, 1), MouseButton.Left));
        recorder.Push(new RawInputEvent(RawEventKind.MouseDown, T0.AddMilliseconds(300), new(2, 2), MouseButton.Left));
        recorder.Push(new RawInputEvent(RawEventKind.MouseUp, T0.AddMilliseconds(350), new(2, 2), MouseButton.Left));
        var script = recorder.Stop();

        Assert.Equal(2, script.Actions.Count);
        Assert.Equal(0, script.Actions[0].DelayBeforeMs);
        Assert.Equal(250, script.Actions[1].DelayBeforeMs);
    }

    [Fact]
    public void Storage_RoundTrip_PreservesPolymorphicActions()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ma-test-{Guid.NewGuid():N}.json");
        try
        {
            var store = new ScriptStore();
            var original = new Script
            {
                Name = "多态测试",
                LoopCount = 5,
                Tags = ["a", "b"],
                Actions =
                [
                    new ClickAction { Position = new(1, 2), PressMs = 80 },
                    new DragAction { From = new(1, 1), To = new(9, 9), DurationMs = 200 },
                    new KeyAction { KeyCode = "A", Modifiers = ["Ctrl"] },
                    new WheelAction { Delta = -120 },
                ],
            };

            store.Save(original, path);
            var loaded = store.Load(path);

            Assert.Equal("多态测试", loaded.Name);
            Assert.Equal(5, loaded.LoopCount);
            Assert.Equal(["a", "b"], loaded.Tags);
            Assert.Equal(4, loaded.Actions.Count);
            Assert.IsType<ClickAction>(loaded.Actions[0]);
            Assert.IsType<DragAction>(loaded.Actions[1]);
            Assert.IsType<KeyAction>(loaded.Actions[2]);
            Assert.IsType<WheelAction>(loaded.Actions[3]);
            Assert.Equal(80, ((ClickAction)loaded.Actions[0]).PressMs);
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Storage_RejectsFutureVersion()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ma-ver-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{\"FormatVersion\":999,\"Script\":{\"Name\":\"future\"}}");
            Assert.Throws<InvalidDataException>(() => new ScriptStore().Load(path));
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public void Storage_MissingFile_Throws()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ma-missing-{Guid.NewGuid():N}.json");
        Assert.Throws<FileNotFoundException>(() => new ScriptStore().Load(path));
    }

    [Fact]
    public void Dpi_LogicalPhysical_RoundTrip_WithDirection()
    {
        const double scale = 1.5;
        var physical = Dpi.LogicalToPhysical(new ScreenPoint(100, 200), scale);
        Assert.Equal(new ScreenPoint(150, 300), physical);

        var logical = Dpi.PhysicalToLogical(physical, scale);
        Assert.Equal(new ScreenPoint(100, 200), logical);
    }

    [Fact]
    public void Dpi_NormalizedCoordinates_PreserveDirectionAndNegativeOrigin()
    {
        // 双屏场景：副屏在左侧，虚拟屏幕原点 X=-1920。
        var screen = new VirtualScreen(-1920, 0, 3840, 1080);
        var left = Dpi.ToNormalized(new ScreenPoint(-1000, 500), screen);
        var right = Dpi.ToNormalized(new ScreenPoint(1000, 500), screen);
        var top = Dpi.ToNormalized(new ScreenPoint(0, 100), screen);
        var bottom = Dpi.ToNormalized(new ScreenPoint(0, 900), screen);

        // X 增大 → 归一化 X 增大；Y 增大 → 归一化 Y 增大。
        Assert.True(right.NormalizedX > left.NormalizedX);
        Assert.True(bottom.NormalizedY > top.NormalizedY);

        var roundTrip = Dpi.FromNormalized(right.NormalizedX, right.NormalizedY, screen);
        Assert.InRange(Math.Abs(roundTrip.X - 1000), 0, 1);
        Assert.InRange(Math.Abs(roundTrip.Y - 500), 0, 1);
    }

    [Fact]
    public void Dpi_RejectsInvalidScale()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Dpi.LogicalToPhysical(new(1, 1), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Dpi.ToNormalized(new(1, 1), new VirtualScreen(0, 0, 0, 0)));
    }
}
