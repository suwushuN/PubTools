using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace PIVReminder.Services;

/// <summary>管理系统托盘入口，恢复主窗口并委托现有命令保存退出。</summary>
public sealed class TrayIconService : IDisposable
{
    private readonly Window _window;
    private readonly Action _exit;
    private readonly Forms.NotifyIcon _icon;
    private readonly Icon _trayImage;
    private readonly Forms.ContextMenuStrip _menu;
    private bool _disposed;

    /// <summary>建立当前进程的托盘图标及菜单，不创建调度器。</summary>
    /// <param name="window">恢复时显示的现有主窗口。</param>
    /// <param name="exit">复用主界面保存退出流程的回调。</param>
    public TrayIconService(Window window, Action exit)
    {
        _window = window;
        _exit = exit;
        // 从程序集内嵌的多分辨率 ICO 选择托盘尺寸，避免依赖部署目录中的散落文件。
        // 克隆解除对资源流的依赖；该图标由本服务拥有并在退出时释放。
        using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Reminder;component/Assets/PIVReminder.ico")).Stream)
        using (var image = new Icon(stream, Forms.SystemInformation.SmallIconSize))
            _trayImage = (Icon)image.Clone();
        _menu = new Forms.ContextMenuStrip();
        _menu.Items.Add("显示主窗口", null, (_, _) => RestoreWindow());
        _menu.Items.Add("退出程序", null, (_, _) => _window.Dispatcher.Invoke(() =>
        {
            // 保存失败时提示由可见的主窗口承载，保持已有保存退出逻辑。
            RestoreWindow();
            _exit();
        }));
        // 仅借用 Windows 原生 NotifyIcon；展开区或折叠区位置由 Windows 设置决定。
        _icon = new Forms.NotifyIcon
        {
            Text = "定时器",
            Icon = _trayImage,
            ContextMenuStrip = _menu,
            Visible = true
        };
        _icon.DoubleClick += OnDoubleClick;
    }

    /// <summary>恢复任务栏按钮及主窗口。</summary>
    public void RestoreWindow()
    {
        if (_disposed) return;
        // 在 WPF Dispatcher 上恢复窗口，确保窗口状态更新遵守 UI 线程规则。
        _window.Dispatcher.Invoke(() =>
        {
            _window.ShowInTaskbar = true;
            _window.Show();
            _window.WindowState = WindowState.Normal;
            _window.Activate();
        });
    }

    private void OnDoubleClick(object? sender, EventArgs args) => RestoreWindow();

    /// <summary>幂等清理托盘图标和菜单，避免退出后通知区域残留图标资源。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _icon.DoubleClick -= OnDoubleClick;
        _icon.Visible = false;
        _icon.Dispose();
        _trayImage.Dispose();
        _menu.Dispose();
    }
}
