using System.Windows;
using System.Windows.Controls;
using MouseAutomator.Core.Models;
using DragAction = MouseAutomator.Core.Models.DragAction;

namespace MouseAutomator.App.Converters;

/// <summary>按动作运行时类型选择对应的属性编辑器模板。</summary>
public sealed class ActionEditorSelector : DataTemplateSelector
{
    public DataTemplate? ClickTemplate { get; set; }
    public DataTemplate? MoveTemplate { get; set; }
    public DataTemplate? DragTemplate { get; set; }
    public DataTemplate? KeyTemplate { get; set; }
    public DataTemplate? WheelTemplate { get; set; }
    public DataTemplate? DelayTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
    {
        var template = item switch
        {
            ClickAction => ClickTemplate,
            MoveAction => MoveTemplate,
            DragAction => DragTemplate,
            KeyAction => KeyTemplate,
            WheelAction => WheelTemplate,
            DelayAction => DelayTemplate,
            _ => null,
        };
        return template ?? base.SelectTemplate(item, container);
    }
}
