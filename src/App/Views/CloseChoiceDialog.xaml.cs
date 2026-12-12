using System.Windows;
using System.Windows.Input;
using MouseAutomator.App.Services;

namespace MouseAutomator.App.Views;

/// <summary>
/// 关闭确认框：让用户在「退出程序」与「最小化到托盘」之间选择，并可勾选不再提示。
/// 无系统标题栏（WindowStyle=None + 透明），自己画标题与关闭按钮，才能跟随皮肤。
/// </summary>
public partial class CloseChoiceDialog : Window
{
    public CloseChoiceDialog()
    {
        InitializeComponent();
    }

    /// <summary>用户的选择；取消时为 <see cref="CloseDecision.Ask"/>。</summary>
    public CloseDecision Choice { get; private set; } = CloseDecision.Ask;

    /// <summary>是否勾选了「记住我的选择」。</summary>
    public bool Remember => RememberBox.IsChecked == true;

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // 没有系统标题栏，标题行要能拖动，否则窗口位置无法调整。
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Tray_Click(object sender, RoutedEventArgs e) => Choose(CloseDecision.Tray);

    private void Exit_Click(object sender, RoutedEventArgs e) => Choose(CloseDecision.Exit);

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
        }
    }

    private void Choose(CloseDecision decision)
    {
        Choice = decision;
        DialogResult = true;
    }
}
