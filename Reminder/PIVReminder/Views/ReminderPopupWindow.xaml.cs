using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PIVReminder.Models;
namespace PIVReminder.Views;
/// <summary>持续强调色闪烁，只有用户关闭后才停止。</summary>
public partial class ReminderPopupWindow : Window
{
    private readonly ObservableCollection<ReminderMessage> _messages = [];
    private readonly Storyboard _blink = new();
    /// <summary>建立消息绑定、边框 Storyboard 及原生窗口消息处理。</summary>
    public ReminderPopupWindow()
    {
        InitializeComponent(); Messages.ItemsSource = _messages;
        // 单程 0.5 秒并自动往返，约 1 秒一轮；只闪边框，不覆盖关闭按钮。
        var animation = new ColorAnimation(Color.FromRgb(37,99,235), Color.FromRgb(245,158,11), TimeSpan.FromSeconds(.5)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever };
        Storyboard.SetTarget(animation, Frame);
        Storyboard.SetTargetProperty(animation, new PropertyPath("(Border.BorderBrush).(SolidColorBrush.Color)"));
        _blink.Children.Add(animation);
        // 句柄创建后才可修改扩展样式；0x08000000 为 WS_EX_NOACTIVATE，尽量不抢焦点。
        SourceInitialized += (_, _) => { var source = (HwndSource)PresentationSource.FromVisual(this); source.AddHook(WindowHook); SetExtendedStyle(source.Handle, new IntPtr(GetExtendedStyle(source.Handle).ToInt64() | 0x08000000)); };
        Loaded += (_, _) => { Position(); RestartBlink(); };
        // 正常确认或退出清理都会经过 Closed，移除可控 Storyboard 的动画时钟。
        Closed += (_, _) => _blink.Remove(this);
    }
    /// <summary>追加全部消息；窗口已显示时从头启动闪烁，突出本次新增提醒。</summary>
    public void Append(IEnumerable<ReminderMessage> messages) { foreach (var message in messages) _messages.Add(message); if (IsLoaded) RestartBlink(); }
    private void RestartBlink() { _blink.Remove(this); _blink.Begin(this, true); }
    private void CloseClicked(object sender, RoutedEventArgs e) => Close();
    private IntPtr WindowHook(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // 显示器、工作区或 DPI 改变后重新计算物理坐标。
        if (message is 0x007E or 0x001A or 0x02E0) Dispatcher.BeginInvoke(new Action(Position));
        return IntPtr.Zero;
    }
    // Windows API 使用屏幕物理像素；WPF Width/Height 及边距使用 DIP，按主屏 DPI 换算。
    private void Position()
    {
        IntPtr monitor = MonitorFromPoint(new POINT(), 1); // 原点属于主显示器。
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        // Work 排除任务栏区域；获取失败时保留窗口现有位置，不隐藏消息。
        if (!GetMonitorInfo(monitor, ref info)) return;
        GetDpiForMonitor(monitor, 0, out uint dpiX, out uint dpiY);
        // 未得到有效 DPI 时退回 96 DPI，避免生成零尺寸。
        if (dpiX == 0) dpiX = 96; if (dpiY == 0) dpiY = 96;
        int width = (int)Math.Round(Width * dpiX / 96), height = (int)Math.Round(Height * dpiY / 96);
        int marginX = (int)(16 * dpiX / 96), marginY = (int)(16 * dpiY / 96);
        // HWND_TOPMOST=-1；SWP_NOACTIVATE=0x0010，定位同时避免主动激活窗口。
        SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), info.Work.Right-width-marginX, info.Work.Bottom-height-marginY, width, height, 0x0010);
    }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Size; public RECT Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll", CharSet=CharSet.Auto)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    // 原生 Long/LongPtr 按进程位数选择，避免 32 位入口不存在或 64 位指针截断。
    private static IntPtr GetExtendedStyle(IntPtr hwnd) => IntPtr.Size == 8 ? GetWindowLongPtr(hwnd, -20) : new IntPtr(GetWindowLong(hwnd, -20));
    private static void SetExtendedStyle(IntPtr hwnd, IntPtr value)
    {
        if (IntPtr.Size == 8) SetWindowLongPtr(hwnd, -20, value);
        else SetWindowLong(hwnd, -20, value.ToInt32());
    }
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongW")] private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
