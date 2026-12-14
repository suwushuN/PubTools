using System.Text.Json.Serialization;
namespace PIVReminder.Models;
/// <summary>全局运行日期模式。</summary>
public enum RunMode { Weekdays, EveryDay, Custom }
/// <summary>每日任务配置，编辑时保持 Id。</summary>
public sealed class ReminderItem
{
    /// <summary>跨编辑和重启保持稳定的任务标识，不使用列表索引代替。</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>每日本地时分，范围 00:00～23:59，秒及更小单位必须为零。</summary>
    public TimeSpan Time { get; set; }
    /// <summary>非空提醒文本，由配置和编辑窗口共同校验。</summary>
    public string Content { get; set; } = string.Empty;
    /// <summary>是否参与调度；禁用不删除已有触发日期。</summary>
    public bool IsEnabled { get; set; } = true;
    /// <summary>可选任务星期限制；null 沿用全局规则，非 null 时与全局规则取交集。</summary>
    public List<DayOfWeek>? DaysOfWeek { get; set; }
    /// <summary>合并列表中的来源标记；不作为配置字段保存。</summary>
    [JsonIgnore]
    public string ScopeLabel => DaysOfWeek == null ? "公共" : "当天额外";
    /// <summary>编辑和删除时说明操作影响范围，包括旧配置中的多星期任务。</summary>
    [JsonIgnore]
    public string ScopeDescription => DaysOfWeek == null
        ? "公共提醒：修改、禁用或删除将影响所有允许运行的日期。"
        : DaysOfWeek.Count == 0
            ? "额外提醒：未配置任何星期，当前不会执行。"
            : "额外提醒：" + string.Join("、", DaysOfWeek.Distinct().OrderBy(day => ((int)day + 6) % 7)
                .Select(day => new[] { "周日", "周一", "周二", "周三", "周四", "周五", "周六" }[(int)day]))
                + "；修改、禁用或删除影响上述星期。";
    public string DisplayTime => Time.ToString(@"hh\:mm");
}
/// <summary>全局日期、宽限及任务配置。</summary>
public sealed class ReminderSettings
{
    public RunMode Mode { get; set; } = RunMode.Weekdays;
    public List<DayOfWeek> CustomDays { get; set; } = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    /// <summary>运行中允许补发的最大延迟秒数，包含边界，合法范围 0～60。</summary>
    public int GraceSeconds { get; set; } = 60;
    public List<ReminderItem> Items { get; set; } = [];
    /// <summary>首次启动创建九条业务默认提醒；不包含调试时间或测试数据。</summary>
    public static ReminderSettings CreateDefault()
    {
        string exercise = "喝水、放松眼睛 5 分钟并站立活动";
        string[] times = ["09:15","10:00","11:00","11:35","14:00","15:00","16:00","17:00","17:50"];
        string[] contents = ["安排每日工作计划",exercise,exercise,"自定义提醒",exercise,"休息 15 分钟","下午茶，走路活动 5～10 分钟",exercise,"自定义提醒"];
        return new() { Items = times.Select((time,index) => new ReminderItem { Time = TimeSpan.Parse(time), Content = contents[index] }).ToList() };
    }
}
/// <summary>保存各任务实际触发日期，避免日期回拨后重复。</summary>
public sealed class ReminderExecutionState
{
    /// <summary>任务 Id 到实际触发本地日期集合，不随日期推进删除，防止日期回拨重复。</summary>
    public Dictionary<Guid, HashSet<DateOnly>> TriggeredDates { get; set; } = [];
}
/// <summary>一次显示消息，测试消息独立于触发状态。</summary>
public sealed record ReminderMessage(string Content, DateTime Time, bool IsTest = false)
{
    public string Caption => $"{(IsTest ? "[测试] " : "")}{Time:MM-dd HH:mm}  {Content}";
}
