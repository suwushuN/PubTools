using System.Collections.ObjectModel;
using System.Windows;
using PIVReminder.Infrastructure;
using PIVReminder.Models;
using PIVReminder.Services;
using PIVReminder.Views;
namespace PIVReminder.ViewModels;
/// <summary>管理任务编辑、运行模式及用户命令，不执行时间判断。</summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly ReminderSettings _settings;
    private readonly ReminderStorageService _storage;
    private readonly ReminderSchedulerService _scheduler;
    private readonly Window _owner;
    private string _currentTime = DateTime.Now.ToString("yyyy-MM-dd dddd HH:mm:ss");
    private string _status = "运行中";
    private int _selectedDayIndex = DateTime.Today.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)DateTime.Today.DayOfWeek;
    public string CurrentTime { get => _currentTime; private set => Set(ref _currentTime, value); }
    public string Status { get => _status; private set => Set(ref _status, value); }
    /// <summary>供 DataGrid 绑定的集合；增删替换时与正式配置集合保持同步。</summary>
    public ObservableCollection<ReminderItem> Items { get; }
    /// <summary>仅用于显示的合并列表；任务引用仍来自 Items，不复制公共任务。</summary>
    public ObservableCollection<ReminderItem> VisibleItems { get; } = [];
    public string[] DayGroups { get; } = ["公共", "周一", "周二", "周三", "周四", "周五", "周六", "周日"];
    /// <summary>0 表示公共，1～7 表示周一至周日，切换不影响调度数据。</summary>
    public int SelectedDayIndex
    {
        get => _selectedDayIndex;
        set
        {
            if (value < 0 || value > 7 || value == _selectedDayIndex) return;
            Set(ref _selectedDayIndex, value);
            RefreshVisibleItems();
        }
    }
    private DayOfWeek? SelectedDay => SelectedDayIndex == 0 ? null : (DayOfWeek)(SelectedDayIndex % 7);
    public string DaySummary
    {
        get
        {
            if (SelectedDay is not DayOfWeek day) return "公共提醒：新增或修改将适用于所有允许运行的日期。";
            bool allowed = _settings.Mode switch
            {
                RunMode.EveryDay => true,
                RunMode.Custom => _settings.CustomDays.Contains(day),
                _ => day is not DayOfWeek.Saturday and not DayOfWeek.Sunday
            };
            return DayGroups[SelectedDayIndex] + "：公共提醒 + 当天额外提醒，按时间排序。" +
                (allowed ? "当天允许执行（仍受单条启用及启动/暂停控制）。" : "当天已被全局运行日期禁用，仅供查看和编辑。");
        }
    }

    /// <summary>自定义星期选项，选择变化时更新全局 CustomDays。</summary>
    public ObservableCollection<DayOption> Days { get; }
    /// <summary>ComboBox 索引与 RunMode 的声明顺序对应。</summary>
    public int Mode { get => (int)_settings.Mode; set { _settings.Mode = (RunMode)value; Notify(); Notify(nameof(DaySummary)); } }
    public RelayCommand AddCommand { get; }
    public RelayCommand EditCommand { get; }
    public RelayCommand DeleteCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand ToggleCommand { get; }
    public RelayCommand TestCommand { get; }
    public RelayCommand ExitCommand { get; }
    public RelayCommand MinimizeCommand { get; }
    /// <summary>建立主界面绑定与命令；调度时间判断全部交由调度服务。</summary>
    public MainViewModel(ReminderSettings settings, ReminderStorageService storage, ReminderSchedulerService scheduler, ReminderPopupService popups, Window owner)
    {
        _settings=settings; _storage=storage; _scheduler=scheduler; _owner=owner;
        // 集合本身独立，任务对象仍共享：勾选启用后调度直接读取最新值。
        Items=new(settings.Items);
        Items.CollectionChanged += (_, _) => RefreshVisibleItems();
        RefreshVisibleItems();
        Days=new(Enum.GetValues<DayOfWeek>().Select(day => new DayOption(day, settings.CustomDays.Contains(day))));
        foreach(var day in Days) day.PropertyChanged += (_, _) =>
        {
            settings.CustomDays = Days.Where(option=>option.IsSelected).Select(option=>option.Day).ToList();
            Notify(nameof(DaySummary));
        };
        AddCommand=new(_ => Edit(null)); EditCommand=new(item=>Edit(item as ReminderItem));
        DeleteCommand=new(item => { if(item is ReminderItem reminder && MessageBox.Show(owner,"删除此提醒？\n"+reminder.ScopeDescription,"确认删除",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes) { settings.Items.Remove(reminder); Items.Remove(reminder); } });
        SaveCommand=new(_ => Save());
        ToggleCommand=new(_ => { if(scheduler.IsRunning) scheduler.Pause(); else scheduler.Start(); Status=scheduler.IsRunning ? "运行中" : "已暂停"; });
        // 测试直接走展示服务，不调用调度检查或修改真实触发日期。
        TestCommand=new(_=>popups.Show([new ReminderMessage("这是一条测试提醒，请手动关闭。",DateTime.Now,true)]));
        // 只改变窗口状态；隐藏窗口和任务栏按钮由 MainWindow.OnStateChanged 统一处理。
        MinimizeCommand=new(_=>owner.WindowState=WindowState.Minimized);
        // 保存失败时保持进程运行，防止未保存配置在退出时丢失。
        ExitCommand=new(_=> { if(Save()) ((App)Application.Current).ExitApplication(); });
        scheduler.ClockChanged += now => CurrentTime=now.ToString("yyyy-MM-dd dddd HH:mm:ss");
        scheduler.Failed += message => { Status="已暂停（发生错误）"; MessageBox.Show(owner,message,"调度异常",MessageBoxButton.OK,MessageBoxImage.Error); };
    }
    // LINQ 的稳定排序保留同时间、同来源任务在原集合中的顺序。
    // VisibleItems 不用于调度，切换星期不会改变 settings.Items 或触发状态。
    private void RefreshVisibleItems()
    {
        var selectedDay = SelectedDay;
        var visible = Items.Where(item => item.DaysOfWeek == null ||
            (selectedDay.HasValue && item.DaysOfWeek.Contains(selectedDay.Value)))
            .OrderBy(item => item.Time).ThenBy(item => item.DaysOfWeek == null ? 0 : 1).ToList();
        VisibleItems.Clear();
        foreach (var item in visible) VisibleItems.Add(item);
        Notify(nameof(DaySummary));
    }

    // 保存不重建任务 Id 或触发状态，已经触发的提醒不会因保存再次触发。
    private bool Save()
    {
        try { _storage.SaveSettings(_settings); Status=_scheduler.IsRunning ? "运行中 · 配置已保存" : "已暂停 · 配置已保存"; return true; }
        catch(Exception ex) { MessageBox.Show(_owner,"保存失败，原文件保留："+ex.Message,"保存失败",MessageBoxButton.OK,MessageBoxImage.Error); return false; }
    }
    // null 代表新增；编辑窗口确认前不改正式对象，取消不会留下半完成修改。
    private void Edit(ReminderItem? original)
    {
        var editor = new ReminderEditorWindow(original, SelectedDay) { Owner=_owner };
        if(editor.ShowDialog()!=true) return;
        var result=editor.Result!;
        // 两个集合需要同步替换；替换对象使列表刷新，编辑时仍保留原 Id 的防重复语义。
        if(original==null) { _settings.Items.Add(result); Items.Add(result); }
        else { int index=Items.IndexOf(original); _settings.Items[_settings.Items.IndexOf(original)]=result; Items[index]=result; }
    }
}
/// <summary>自定义星期选项。</summary>
public sealed class DayOption(DayOfWeek day, bool selected) : ObservableObject
{
    private bool _selected=selected;
    public DayOfWeek Day { get; }=day;
    public string Label => new[] {"周日","周一","周二","周三","周四","周五","周六"}[(int)Day];
    public bool IsSelected { get=>_selected; set=>Set(ref _selected,value); }
}
