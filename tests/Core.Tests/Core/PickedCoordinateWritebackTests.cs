using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Execution;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 用户反馈：拾取坐标后，选中的动作 X/Y 输入框不更新。
/// 根因：编辑器绑定的是扁平属性（PositionX / TargetX / ToX），
/// 而写坐标只设置了 ScreenPoint 结构属性；结构属性若不发变更通知，
/// WPF 就收不到 PositionX 的变化，界面永远停在旧值。
/// 本组测试钉住「写结构属性 → 同名扁平属性必须发通知」这条链。
/// </summary>
public class PickedCoordinateWritebackTests
{
    /// <summary>收集某个动作对象发出的 PropertyChanged 属性名。</summary>
    private static List<string?> Watch(ActionBase action)
    {
        var names = new List<string?>();
        action.PropertyChanged += (_, e) => names.Add(e.PropertyName);
        return names;
    }

    [Fact]
    public void Click_Position_NotifiesFlatAxisProperties()
    {
        var click = new ClickAction();
        var changed = Watch(click);

        click.Position = new ScreenPoint(1234, 567);

        Assert.Contains(nameof(ClickAction.PositionX), changed);
        Assert.Contains(nameof(ClickAction.PositionY), changed);
    }

    [Fact]
    public void Move_Target_NotifiesFlatAxisProperties()
    {
        var move = new MoveAction();
        var changed = Watch(move);

        move.Target = new ScreenPoint(800, 600);

        Assert.Contains(nameof(MoveAction.TargetX), changed);
        Assert.Contains(nameof(MoveAction.TargetY), changed);
    }

    [Fact]
    public void Move_From_NotifiesFlatAxisProperties()
    {
        var move = new MoveAction();
        var changed = Watch(move);

        move.From = new ScreenPoint(11, 22);

        Assert.Contains(nameof(MoveAction.FromX), changed);
        Assert.Contains(nameof(MoveAction.FromY), changed);
    }

    [Fact]
    public void Drag_To_NotifiesFlatAxisProperties()
    {
        var drag = new DragAction();
        var changed = Watch(drag);

        drag.To = new ScreenPoint(400, 300);

        Assert.Contains(nameof(DragAction.ToX), changed);
        Assert.Contains(nameof(DragAction.ToY), changed);
    }

    [Fact]
    public void Wheel_Position_NotifiesFlatAxisProperties()
    {
        var wheel = new WheelAction();
        var changed = Watch(wheel);

        wheel.Position = new ScreenPoint(66, 77);

        Assert.Contains(nameof(WheelAction.PositionX), changed);
        Assert.Contains(nameof(WheelAction.PositionY), changed);
    }

    /// <summary>整体链路：取点后写入选中的动作，扁平属性要变、且要发通知。</summary>
    [Theory]
    [InlineData(ActionKind.Click)]
    [InlineData(ActionKind.Move)]
    [InlineData(ActionKind.Drag)]
    [InlineData(ActionKind.Wheel)]
    public void ApplyPickedCoordinate_UpdatesSelectedActionAndNotifies(ActionKind kind)
    {
        var source = new FakeEventSource();
        using var vm = new MainViewModel(source, HandlerRegistry.CreateDefault(), new FakeClock(), new RecordingSink());

        vm.AddAction(kind.ToString());
        var action = vm.SelectedAction;
        Assert.NotNull(action);

        var changed = Watch(action!);

        vm.ApplyPickedCoordinate(new ScreenPoint(321, 654));

        var (x, y) = kind switch
        {
            ActionKind.Click => (((ClickAction)action!).PositionX, ((ClickAction)action!).PositionY),
            ActionKind.Move => (((MoveAction)action!).TargetX, ((MoveAction)action!).TargetY),
            ActionKind.Drag => (((DragAction)action!).ToX, ((DragAction)action!).ToY),
            ActionKind.Wheel => (((WheelAction)action!).PositionX, ((WheelAction)action!).PositionY),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        Assert.Equal(321, x);
        Assert.Equal(654, y);

        // UI 只认扁平属性的通知名，这里必须命中，否则输入框不会刷新。
        var flatX = kind switch
        {
            ActionKind.Click => nameof(ClickAction.PositionX),
            ActionKind.Move => nameof(MoveAction.TargetX),
            ActionKind.Drag => nameof(DragAction.ToX),
            _ => nameof(WheelAction.PositionX),
        };
        Assert.Contains(flatX, changed);
    }

    /// <summary>没选中动作时不能静默吞掉：要给出可见提示，且不抛异常。</summary>
    [Fact]
    public void ApplyPickedCoordinate_WithoutSelection_ShowsHint()
    {
        var source = new FakeEventSource();
        using var vm = new MainViewModel(source, HandlerRegistry.CreateDefault(), new FakeClock(), new RecordingSink());

        Assert.Null(vm.SelectedAction);

        var applied = vm.ApplyPickedCoordinate(new ScreenPoint(10, 20));

        Assert.False(applied);
        Assert.Equal("status.pickNoTarget", vm.Status);
    }
}
