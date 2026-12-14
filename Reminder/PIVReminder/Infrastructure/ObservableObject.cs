using System.ComponentModel;
using System.Runtime.CompilerServices;
namespace PIVReminder.Infrastructure;
/// <summary>提供原生属性通知。</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>通知绑定刷新指定属性，默认使用调用成员名称。</summary>
    protected void Notify([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    /// <summary>赋值并通知绑定；保留现有每次赋值均通知的行为。</summary>
    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null) { field = value; Notify(name); }
}
