using System.Windows.Threading;
using PIVReminder.Models;
namespace PIVReminder.Services;
/// <summary>用一个 UI 计时器调度；落盘成功后通知展示。</summary>
public sealed class ReminderSchedulerService : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly ReminderSettings _settings;
    private readonly ReminderExecutionState _state;
    private readonly ReminderStorageService _storage;
    private readonly Func<DateTime> _clock;
    // 固定启动边界：恢复调度不重置该时间，启动前已过的计划始终不补发。
    private readonly DateTime _startedAt;
    /// <summary>是否允许触发新提醒；暂停期间计时器仍更新界面时钟。</summary>
    public bool IsRunning { get; private set; }
    /// <summary>每次 Tick 发布当前本地时间，包括暂停期间。</summary>
    public event Action<DateTime>? ClockChanged;
    /// <summary>本轮到期提醒，只有对应触发状态成功落盘后才发布。</summary>
    public event Action<IReadOnlyList<ReminderMessage>>? RemindersDue;
    /// <summary>状态保存或展示失败时发布原因；服务已先暂停调度。</summary>
    public event Action<string>? Failed;
    /// <summary>连接配置、独立触发状态与存储，并记录启动边界。</summary>
    /// <param name="settings">UI 线程内共享的实时配置，编辑后下一轮检查生效。</param>
    /// <param name="state">从文件恢复的实际触发日期集合。</param>
    /// <param name="storage">状态持久化服务。</param>
    /// <param name="clock">本地时间提供器；测试可注入，正式环境默认 DateTime.Now。</param>
    public ReminderSchedulerService(ReminderSettings settings, ReminderExecutionState state, ReminderStorageService storage, Func<DateTime>? clock = null)
    {
        _settings = settings; _state = state; _storage = storage; _clock = clock ?? (() => DateTime.Now); _startedAt = _clock();
        _timer.Tick += OnTick;
    }
    /// <summary>开始或恢复调度；重复调用不会创建额外计时器。</summary>
    public void Start() { IsRunning = true; _timer.Start(); }
    /// <summary>暂停新提醒判断，不关闭已有弹窗，也不停止界面时钟更新。</summary>
    public void Pause() => IsRunning = false;
    // DispatcherTimer 在所属 UI 线程回调，无需跨线程读写列表或操作窗口。
    private void OnTick(object? sender, EventArgs args) { var now = _clock(); ClockChanged?.Invoke(now); Check(now); }
    /// <summary>以完整本地计划时间检查，启动前已过的计划不补发。</summary>
    /// <param name="now">本轮使用的 Windows 本地日期时间，测试入口可传入模拟时间。</param>
    /// <remarks>应在所属 UI 线程调用；状态日期按任务分别累计，以抵御日期回拨。</remarks>
    public void Check(DateTime now)
    {
        if (!IsRunning) return;
        // 先过滤全局日期模式；单任务星期限制还会在下面与全局规则取交集。
        bool allowed = _settings.Mode switch { RunMode.EveryDay => true, RunMode.Custom => _settings.CustomDays.Contains(now.DayOfWeek), _ => now.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday };
        if (!allowed) return;
        var date = DateOnly.FromDateTime(now);
        // 计划时间必须不早于进程启动、已经到达、仍在宽限内且当天未触发。
        // 用 now.Date + Time 形成完整计划时间，避免只比较 TimeOfDay 丢失日期信息。
        // ToList 固定本轮候选，后续统一记状态和发布，多个同刻提醒只形成一批消息。
        var due = _settings.Items.Where(item => item.IsEnabled && (item.DaysOfWeek == null || item.DaysOfWeek.Contains(now.DayOfWeek)) &&
            now.Date + item.Time >= _startedAt && now >= now.Date + item.Time && (now - (now.Date + item.Time)).TotalSeconds <= _settings.GraceSeconds &&
            (!_state.TriggeredDates.TryGetValue(item.Id, out var dates) || !dates.Contains(date))).ToList();
        if (due.Count == 0) return;
        // 展示前先登记内存状态；这样展示过程中的 UI 重入不会重复命中同一日期。
        foreach (var item in due)
        {
            if (!_state.TriggeredDates.TryGetValue(item.Id, out var dates)) _state.TriggeredDates[item.Id] = dates = [];
            dates.Add(date);
        }
        try { _storage.SaveState(_state); }
        catch (Exception ex)
        {
            // 文件未保存成功时撤销本轮内存标记，暂停后可由用户排障再恢复。
            foreach (var item in due) _state.TriggeredDates[item.Id].Remove(date);
            Pause(); Failed?.Invoke("状态保存失败，调度已暂停：" + ex.Message); return;
        }
        // 落盘后即视为已触发：若展示失败则暂停，但不撤销记录，以优先避免重复。
        try { RemindersDue?.Invoke(due.Select(item => new ReminderMessage(item.Content, now.Date + item.Time)).ToList()); }
        catch (Exception ex) { Pause(); Failed?.Invoke("弹窗失败，调度已暂停；已记录消息不会自动重发：" + ex.Message); }
    }
    /// <summary>真正退出时停止计时器并解绑回调，不再更新时间或检查任务。</summary>
    public void Dispose() { _timer.Stop(); _timer.Tick -= OnTick; IsRunning = false; }
}
