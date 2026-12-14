using System.Threading;
using System.Windows;
using PIVReminder.Services;
using PIVReminder.ViewModels;
using PIVReminder.Views;
namespace PIVReminder;
/// <summary>应用单实例、启动失败保护和明确退出清理。</summary>
public partial class App : Application
{
    private Mutex? _mutex;
    private bool _ownsMutex;
    private ReminderSchedulerService? _scheduler;
    private ReminderPopupService? _popups;
    private TrayIconService? _tray;
    /// <summary>区分真正退出与主窗口关闭后驻留托盘，供窗口关闭事件判断。</summary>
    public bool IsExiting { get; private set; }
    /// <summary>允许主窗口关闭并结束应用；调用方须先完成配置保存。</summary>
    public void ExitApplication() { IsExiting=true; Shutdown(); }
    /// <summary>依次建立单实例、读取配置状态、连接服务并启动 UI 调度。</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Local 命名空间限制当前登录会话；仅持有 Mutex 的实例可以启动调度。
        _mutex=new Mutex(true,@"Local\PIVReminder-"+Environment.UserName,out _ownsMutex);
        if(!_ownsMutex) { MessageBox.Show("Reminder 已在运行，请双击系统托盘中的图标打开现有窗口。"); Shutdown(); return; }
        try
        {
            var storage=new ReminderStorageService();
            // 加载异常交由启动错误分支处理，不能用默认数据覆盖损坏文件后继续调度。
            var settings=storage.LoadSettings(); var state=storage.LoadState();
            _scheduler=new(settings,state,storage); _popups=new();
            // 调度只发布消息，独立服务负责 Window 生命周期。所有回调沿用 WPF UI 线程。
            _scheduler.RemindersDue+=_popups.Show;
            var window=new MainWindow(); MainWindow=window;
            window.DataContext=new MainViewModel(settings,storage,_scheduler,_popups,window);
            var viewModel = (MainViewModel)window.DataContext;
            // 托盘退出复用 ViewModel 的保存命令，避免从另一个入口绕过保存。
            _tray = new TrayIconService(window, () => viewModel.ExitCommand.Execute(null));
            // 先完成界面和事件连接，再允许计时器触发。
            window.Show(); _scheduler.Start();
        }
        catch(Exception ex)
        {
            MessageBox.Show("无法启动。原有配置和状态文件已保留，请检查 %LocalAppData% 下 PIVReminder 的 JSON 文件及权限。 "+ex.Message,"启动失败",MessageBoxButton.OK,MessageBoxImage.Error);
            IsExiting=true; Shutdown(1);
        }
    }
    /// <summary>清理托盘、计时器和弹窗，仅在实际拥有 Mutex 时释放所有权。</summary>
    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose(); _scheduler?.Dispose(); _popups?.Dispose();
        if(_ownsMutex) _mutex?.ReleaseMutex(); _mutex?.Dispose(); base.OnExit(e);
    }
}
