using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using MouseAutomator.Core.Models;
using Xunit;

// System.Windows 里有个同名 DragAction 委托，显式指向业务模型
using DragAction = MouseAutomator.Core.Models.DragAction;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 真实 WPF 绑定链路验证：编辑器输入框（绑定扁平属性）必须在坐标被写入后立即刷新。
/// 这是用户可见行为的最后一环——模型通知对了但绑定不刷新，界面一样是死的。
/// </summary>
public class CoordinateBindingRefreshTests
{
    /// <summary>WPF 控件需要 STA 线程。</summary>
    private static void RunSta(Action body)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw new InvalidOperationException("STA 线程内断言失败", error);
        }
    }

    /// <summary>把绑定排队的刷新任务真正跑一遍（无窗口时没有消息循环）。</summary>
    private static void PumpDispatcher()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(
            DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static TextBox BindBox(object source, string path, bool twoWay)
    {
        var box = new TextBox();
        var binding = new Binding(path)
        {
            Source = source,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
        };
        if (twoWay)
        {
            binding.Mode = BindingMode.TwoWay;
        }

        box.SetBinding(TextBox.TextProperty, binding);
        BindingOperations.GetBindingExpression(box, TextBox.TextProperty)!.UpdateTarget();
        return box;
    }

    [Fact]
    public void ClickEditor_Boxes_RefreshWhenPickWritesPosition()
    {
        RunSta(() =>
        {
            var click = new ClickAction { Position = new ScreenPoint(0, 0) };
            var xBox = BindBox(click, nameof(ClickAction.PositionX), twoWay: true);
            var yBox = BindBox(click, nameof(ClickAction.PositionY), twoWay: true);
            PumpDispatcher();

            Assert.Equal("0", xBox.Text);
            Assert.Equal("0", yBox.Text);

            // 等同于「拾取坐标」写入
            click.Position = new ScreenPoint(1234, 567);
            PumpDispatcher();

            Assert.Equal("1234", xBox.Text);
            Assert.Equal("567", yBox.Text);
        });
    }

    [Fact]
    public void MoveEditor_Boxes_RefreshWhenPickWritesTarget()
    {
        RunSta(() =>
        {
            var move = new MoveAction();
            var toX = BindBox(move, nameof(MoveAction.TargetX), twoWay: true);
            var toY = BindBox(move, nameof(MoveAction.TargetY), twoWay: true);
            PumpDispatcher();

            move.Target = new ScreenPoint(800, 600);
            PumpDispatcher();

            Assert.Equal("800", toX.Text);
            Assert.Equal("600", toY.Text);
        });
    }

    [Fact]
    public void DragAndWheelEditors_RefreshWhenPickWrites()
    {
        RunSta(() =>
        {
            var drag = new DragAction();
            var dragToX = BindBox(drag, nameof(DragAction.ToX), twoWay: true);
            var dragToY = BindBox(drag, nameof(DragAction.ToY), twoWay: true);

            var wheel = new WheelAction();
            var wheelX = BindBox(wheel, nameof(WheelAction.PositionX), twoWay: true);
            var wheelY = BindBox(wheel, nameof(WheelAction.PositionY), twoWay: true);
            PumpDispatcher();

            drag.To = new ScreenPoint(31, 41);
            wheel.Position = new ScreenPoint(51, 61);
            PumpDispatcher();

            Assert.Equal("31", dragToX.Text);
            Assert.Equal("41", dragToY.Text);
            Assert.Equal("51", wheelX.Text);
            Assert.Equal("61", wheelY.Text);
        });
    }
}
