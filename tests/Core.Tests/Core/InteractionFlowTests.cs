using MouseAutomator.App.Services;
using MouseAutomator.App.ViewModels;
using MouseAutomator.Core.Models;
using MouseAutomator.Platform.Windows.Hotkeys;
using Xunit;

namespace MouseAutomator.Tests.Core;

/// <summary>热键表格捕获状态机与屏幕工具按住取点的行为验证。</summary>
public class InteractionFlowTests
{
    private static SettingsViewModel CreateSettings(Action<HotkeyBinding>? onRegister = null, Func<HotkeyAction, string>? describe = null)
    {
        var theme = new ThemeService();
        var loc = new LocalizationService();
        return new SettingsViewModel(
            theme,
            loc,
            describe ?? (_ => "Ctrl+Shift+R"),
            onRegister ?? (_ => { }));
    }

    [Fact]
    public void HotkeyRows_CoverEveryAction_OneRowEach()
    {
        var settings = CreateSettings();
        var actions = Enum.GetValues<HotkeyAction>();

        Assert.Equal(actions.Length, settings.HotkeyRows.Count);
        Assert.Equal(actions.OrderBy(a => a), settings.HotkeyRows.Select(r => r.Action).OrderBy(a => a));
    }

    [Fact]
    public void HotkeyRow_ShownText_SwitchesBetweenComboAndPrompt()
    {
        var settings = CreateSettings(_ => { }, _ => "Ctrl+Shift+R");
        var row = settings.HotkeyRows.First(r => r.Action == HotkeyAction.StartRecording);

        Assert.Equal("Ctrl+Shift+R", row.ShownText);

        row.IsCapturing = true;

        // 不断言具体文案（文案已本地化），只断言「捕获态显示的不是组合键本身」。
        Assert.NotEqual(row.ComboText, row.ShownText);

        settings.CancelCapture(row);
        Assert.False(row.IsCapturing);
        Assert.Equal("Ctrl+Shift+R", row.ShownText);
    }

    [Fact]
    public void ApplyCaptured_RegistersAndUpdatesText()
    {
        HotkeyBinding? registered = null;
        var settings = CreateSettings(b => registered = b, _ => "Ctrl+Shift+R");
        var row = settings.HotkeyRows.First(r => r.Action == HotkeyAction.EmergencyStop);
        row.IsCapturing = true;

        var ok = settings.ApplyCaptured(
            row, HotkeyCombo.Create(HotkeyAction.EmergencyStop, true, false, true, "F12"));

        Assert.True(ok);
        Assert.NotNull(registered);
        Assert.Equal("Ctrl+Alt+F12", row.ComboText);
        Assert.False(row.IsCapturing);
    }

    [Fact]
    public void ApplyCaptured_ModifierOnly_IsRejectedAndReverts()
    {
        var registered = false;
        var settings = CreateSettings(_ => registered = true, _ => "Ctrl+Shift+X");
        var row = settings.HotkeyRows.First(r => r.Action == HotkeyAction.EmergencyStop);
        row.IsCapturing = true;

        var ok = settings.ApplyCaptured(row, new HotkeyBinding(HotkeyAction.EmergencyStop, ["Ctrl"], "Ctrl"));

        Assert.False(ok);
        Assert.False(registered);              // 不注册非法绑定
        Assert.Equal("Ctrl+Shift+X", row.ComboText); // 恢复原值
        Assert.False(row.IsCapturing);
    }

    [Fact]
    public void CancelCapture_RevertsToStoredCombo()
    {
        var settings = CreateSettings(_ => { }, _ => "Alt+Q");
        var row = settings.HotkeyRows.First();
        row.IsCapturing = true;

        settings.CancelCapture(row);

        Assert.Equal("Alt+Q", row.ComboText);
        Assert.False(row.IsCapturing);
    }

    [Fact]
    public void ScreenTools_PressThenCapture_SetsPressingFlagAndRecordsAtRelease()
    {
        // 注入固定光标，避免依赖真实桌面（服务会话取不到光标会抛异常）。
        var cursor = new ScreenPoint(321, 654);
        using var tools = new ScreenToolsViewModel(() => cursor);

        Assert.False(tools.IsPressing);
        tools.BeginPress();
        Assert.True(tools.IsPressing);

        var point = tools.EndPressAndCapture();
        Assert.False(tools.IsPressing);
        Assert.Equal(cursor, point);
        Assert.Equal($"{point.X}, {point.Y}", tools.CoordinateText);
    }

    [Fact]
    public void ScreenTools_PushPicked_EmitsCapturedPoint()
    {
        var cursor = new ScreenPoint(88, 99);
        using var tools = new ScreenToolsViewModel(() => cursor);
        ScreenPoint? emitted = null;
        tools.CoordinatePicked += (_, p) => emitted = p;

        tools.BeginPress();
        var point = tools.EndPressAndCapture();
        tools.PushPicked();

        Assert.Equal(point, emitted);
    }

    [Fact]
    public void ScreenTools_PushPicked_WithoutCapture_DoesNothing()
    {
        var cursor = new ScreenPoint(1, 2);
        using var tools = new ScreenToolsViewModel(() => cursor);
        var emitted = false;
        tools.CoordinatePicked += (_, _) => emitted = true;

        tools.PushPicked();

        Assert.False(emitted);
    }
}
