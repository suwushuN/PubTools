using System.ComponentModel;
using System.Windows;
namespace PIVReminder.Views;
/// <summary>最小化或关闭时驻留托盘，明确退出由命令完成。</summary>
public partial class MainWindow : Window
{
    public MainWindow() { InitializeComponent(); }

    // 标题栏和界面按钮都会改变 WindowState，由此统一进入托盘，避免两个入口行为不同。
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState == WindowState.Minimized) MinimizeToTray();
    }

    /// <summary>隐藏主窗口和任务栏按钮，不停止调度。</summary>
    private void MinimizeToTray()
    {
        ShowInTaskbar = false;
        Hide();
    }

    // 关闭按钮不是退出入口；只有 App.IsExiting 为 true 才允许实际关闭窗口。
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!((App)Application.Current).IsExiting)
        {
            e.Cancel = true;
            WindowState = WindowState.Minimized;
            MinimizeToTray();
        }
        base.OnClosing(e);
    }
}
