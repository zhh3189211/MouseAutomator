using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 验证动作上的扁平坐标属性可写回（替代 WPF 无法回写的 struct 子属性绑定）。
/// 这类属性是编辑器输入真正落地到模型的唯一通道。
/// </summary>
public class ModelBindingTests
{
    [Fact]
    public void Click_PositionX_WritesBackToStruct()
    {
        var click = new ClickAction { Position = new ScreenPoint(10, 20) };

        click.PositionX = 555;

        Assert.Equal(555, click.Position.X);
        Assert.Equal(20, click.Position.Y); // Y 不受影响
        Assert.Equal(555, click.PositionX);
    }

    [Fact]
    public void Move_FromAndTarget_IndependentWriteBack()
    {
        var move = new MoveAction { From = new(1, 2), Target = new(3, 4) };

        move.FromX = 100;
        move.TargetY = 999;

        Assert.Equal(new ScreenPoint(100, 2), move.From);
        Assert.Equal(new ScreenPoint(3, 999), move.Target);
    }

    [Fact]
    public void Drag_AllFourCoordinateAxes_Writable()
    {
        var drag = new DragAction { From = new(0, 0), To = new(0, 0) };

        drag.FromX = 11;
        drag.FromY = 22;
        drag.ToX = 33;
        drag.ToY = 44;

        Assert.Equal(new ScreenPoint(11, 22), drag.From);
        Assert.Equal(new ScreenPoint(33, 44), drag.To);
    }

    [Fact]
    public void Wheel_PositionAxes_Writable()
    {
        var wheel = new WheelAction { Position = new(7, 8) };

        wheel.PositionY = 200;

        Assert.Equal(new ScreenPoint(7, 200), wheel.Position);
    }

    [Fact]
    public void FlatCoordinateProperty_RaisesPropertyChanged()
    {
        var click = new ClickAction();
        var changed = new List<string?>();
        click.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        click.PositionX = 42;

        Assert.Contains(nameof(ClickAction.PositionX), changed);
    }

    [Fact]
    public void FlatCoordinateProperties_AreNotSerialized()
    {
        // 扁平属性是 UI 适配层，不应写进 JSON 造成冗余字段。
        var json = System.Text.Json.JsonSerializer.Serialize<ActionBase>(new ClickAction { Position = new(5, 6) });
        Assert.DoesNotContain("PositionX", json);
        Assert.DoesNotContain("PositionY", json);
    }
}
