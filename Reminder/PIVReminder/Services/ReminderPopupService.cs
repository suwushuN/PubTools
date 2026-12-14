using PIVReminder.Models;
using PIVReminder.Views;
namespace PIVReminder.Services;
/// <summary>复用一个非模态提醒窗口。</summary>
public sealed class ReminderPopupService : IDisposable
{
    private ReminderPopupWindow? _window;
    /// <summary>在 UI 线程创建或复用弹窗，将整批消息追加，保留尚未确认的旧消息。</summary>
    /// <param name="messages">真实提醒或测试提醒的显示消息。</param>
    public void Show(IReadOnlyList<ReminderMessage> messages)
    {
        if (_window == null)
        {
            _window = new ReminderPopupWindow();
            // 用户确认关闭后清空引用，下次新提醒才会创建新窗口。
            _window.Closed += (_, _) => _window = null;
            _window.Append(messages); _window.Show();
        }
        else _window.Append(messages);
    }
    /// <summary>应用退出时关闭尚未确认的提醒窗口，由窗口负责停止动画。</summary>
    public void Dispose() => _window?.Close();
}
