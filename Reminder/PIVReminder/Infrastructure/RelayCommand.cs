using System.Windows.Input;
namespace PIVReminder.Infrastructure;
/// <summary>将 WPF 命令委托给界面操作。</summary>
public sealed class RelayCommand(Action<object?> execute) : ICommand
{
    // 本项目命令始终可用，校验和确认由执行逻辑负责，无需订阅重新查询事件。
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute(parameter);
}
