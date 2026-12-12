using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Models;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>
/// 坐标显示语义：空闲必须冻结、按住才跟随、松开定格。
/// 注入可控光标源，避免依赖真实系统光标。
/// </summary>
public class CoordinateFreezeTests
{
    private sealed class FakeCursor
    {
        public ScreenPoint Value { get; set; } = new(10, 20);
        public ScreenPoint Read() => Value;
    }

    [Fact]
    public void Idle_DoesNotUpdate_EvenWhenCursorMoves()
    {
        var cursor = new FakeCursor();
        using var vm = new ScreenToolsViewModel(cursor.Read);

        Assert.Equal("—", vm.CoordinateText);

        cursor.Value = new ScreenPoint(500, 600);
        vm.UpdatePreview(); // 空闲调用应无效

        Assert.Equal("—", vm.CoordinateText);
    }

    [Fact]
    public void Pressing_FollowsCursor()
    {
        var cursor = new FakeCursor { Value = new(11, 22) };
        using var vm = new ScreenToolsViewModel(cursor.Read);

        vm.BeginPress();
        Assert.True(vm.IsPressing);
        Assert.Equal("11, 22", vm.CoordinateText);

        cursor.Value = new ScreenPoint(333, 444);
        vm.UpdatePreview();

        Assert.Equal("333, 444", vm.CoordinateText);
    }

    [Fact]
    public void Release_FreezesAtReleasePoint_ThenIdleStopsMoving()
    {
        var cursor = new FakeCursor { Value = new(70, 80) };
        using var vm = new ScreenToolsViewModel(cursor.Read);

        vm.BeginPress();
        cursor.Value = new ScreenPoint(900, 910);
        vm.UpdatePreview();
        Assert.Equal("900, 910", vm.CoordinateText);

        // 松开：定格
        var captured = vm.EndPressAndCapture();
        Assert.Equal(new ScreenPoint(900, 910), captured);
        Assert.False(vm.IsPressing);
        Assert.Equal("900, 910", vm.CoordinateText);

        // 松开后移动鼠标 + 触发预览，数值必须不变
        cursor.Value = new ScreenPoint(1, 1);
        vm.UpdatePreview();
        Assert.Equal("900, 910", vm.CoordinateText);
    }

    [Fact]
    public void PressAgain_ResumesTracking()
    {
        var cursor = new FakeCursor { Value = new(5, 5) };
        using var vm = new ScreenToolsViewModel(cursor.Read);

        vm.BeginPress();
        vm.EndPressAndCapture();
        Assert.Equal("5, 5", vm.CoordinateText);

        cursor.Value = new ScreenPoint(60, 61);
        vm.UpdatePreview();
        Assert.Equal("5, 5", vm.CoordinateText); // 仍冻结

        vm.BeginPress();                          // 再次按住
        Assert.Equal("60, 61", vm.CoordinateText); // 恢复跟随
    }

    [Fact]
    public void BeginPress_ShowsCurrentCursorImmediately()
    {
        var cursor = new FakeCursor { Value = new(123, 456) };
        using var vm = new ScreenToolsViewModel(cursor.Read);

        vm.BeginPress();

        Assert.Equal("123, 456", vm.CoordinateText);
    }

    [Fact]
    public void CancelPress_StopsTracking_WithoutChangingDisplay()
    {
        var cursor = new FakeCursor { Value = new(200, 300) };
        using var vm = new ScreenToolsViewModel(cursor.Read);

        vm.BeginPress();
        Assert.Equal("200, 300", vm.CoordinateText);

        // 捕获被夺走 → 中止，坐标保持但不继续跟手
        vm.CancelPress();
        Assert.False(vm.IsPressing);

        cursor.Value = new ScreenPoint(1, 2);
        vm.UpdatePreview();
        Assert.Equal("200, 300", vm.CoordinateText);
    }

    [Fact]
    public void PushPicked_SendsReleasePoint()
    {
        var cursor = new FakeCursor { Value = new(42, 43) };
        using var vm = new ScreenToolsViewModel(cursor.Read);
        ScreenPoint? emitted = null;
        vm.CoordinatePicked += (_, p) => emitted = p;

        vm.BeginPress();
        vm.EndPressAndCapture();
        vm.PushPicked();

        Assert.Equal(new ScreenPoint(42, 43), emitted);
    }
}
