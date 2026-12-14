using System.Globalization;
using System.Windows;
using PIVReminder.Models;
namespace PIVReminder.Views;
/// <summary>新增、编辑共用窗口，确认前不修改原对象。</summary>
public partial class ReminderEditorWindow : Window
{
    private readonly ReminderItem? _original;
    private readonly DayOfWeek? _defaultDay;
    /// <summary>仅在校验通过并确认后生成的结果，取消时为 null。</summary>
    public ReminderItem? Result { get; private set; }
    /// <summary>从原任务复制显示值；不把控件直接绑定到正在调度的原对象。</summary>
    /// <param name="original">待编辑的原任务，null 表示新增。</param>
    /// <param name="defaultDay">新增时所属星期，null 为公共；编辑已有任务时不改变原作用范围。</param>
    public ReminderEditorWindow(ReminderItem? original, DayOfWeek? defaultDay = null)
    {
        InitializeComponent(); _original=original; _defaultDay=defaultDay;
        var scope = original ?? new ReminderItem { DaysOfWeek = defaultDay.HasValue ? [defaultDay.Value] : null };
        ScopeText.Text = scope.ScopeDescription;
        Title = original == null ? "新增提醒" : "编辑提醒";
        TimeInput.Text=original?.DisplayTime ?? "09:00"; ContentInput.Text=original?.Content ?? string.Empty;
    }
    private void SaveClicked(object sender, RoutedEventArgs e)
    {
        if(!DateTime.TryParseExact(TimeInput.Text,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out var time) || string.IsNullOrWhiteSpace(ContentInput.Text))
        { MessageBox.Show(this,"请输入有效的 HH:mm 时间和非空提醒内容。"); return; }
        // 编辑保留 Id、启用状态和星期；复制星期列表避免可变引用与原对象共享。
        Result=new ReminderItem { Id=_original?.Id ?? Guid.NewGuid(), Time=time.TimeOfDay, Content=ContentInput.Text.Trim(), IsEnabled=_original?.IsEnabled ?? true, DaysOfWeek=_original != null ? _original.DaysOfWeek?.ToList() : _defaultDay.HasValue ? [_defaultDay.Value] : null };
        DialogResult=true;
    }
}
