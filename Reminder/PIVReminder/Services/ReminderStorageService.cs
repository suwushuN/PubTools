using System.IO;
using System.Text.Json;
using PIVReminder.Models;
namespace PIVReminder.Services;
/// <summary>校验并原子保存配置和独立触发状态，不操作界面。</summary>
public sealed class ReminderStorageService
{
    private readonly string _directory;
    private readonly JsonSerializerOptions _options = new() { WriteIndented = true };
    /// <summary>正式配置路径，独立于运行触发状态。</summary>
    public string ConfigurationPath => Path.Combine(_directory, "reminders.json");
    /// <summary>任务触发日期的状态路径，用于重启防重复。</summary>
    public string StatePath => Path.Combine(_directory, "reminder-state.json");
    /// <summary>选择存储目录；正式环境使用当前用户 LocalApplicationData。</summary>
    /// <param name="directory">可选独立目录，验证程序用它隔离测试数据。</param>
    public ReminderStorageService(string? directory = null) => _directory = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PIVReminder");
    /// <summary>仅在文件不存在时生成默认配置；现有文件损坏时将异常传给调用方。</summary>
    /// <returns>已完成业务规则校验的配置。</returns>
    public ReminderSettings LoadSettings()
    {
        if (!File.Exists(ConfigurationPath)) { var defaults = ReminderSettings.CreateDefault(); SaveSettings(defaults); return defaults; }
        var settings = JsonSerializer.Deserialize<ReminderSettings>(File.ReadAllText(ConfigurationPath), _options) ?? throw new InvalidDataException("配置为空。");
        Validate(settings); return settings;
    }
    /// <summary>恢复已触发日期；状态文件不存在时返回空状态，损坏时禁止静默重置。</summary>
    public ReminderExecutionState LoadState()
    {
        if (!File.Exists(StatePath)) return new();
        var state = JsonSerializer.Deserialize<ReminderExecutionState>(File.ReadAllText(StatePath), _options) ?? throw new InvalidDataException("状态为空。");
        if (state.TriggeredDates == null || state.TriggeredDates.Any(pair => pair.Key == Guid.Empty || pair.Value == null)) throw new InvalidDataException("触发状态无效。");
        return state;
    }
    /// <summary>校验全局模式、宽限、任务时间、内容、星期及稳定 Id 的唯一性。</summary>
    /// <exception cref="InvalidDataException">配置缺失必要数据或违反上述业务约束。</exception>
    public static void Validate(ReminderSettings settings)
    {
        if (!Enum.IsDefined(settings.Mode) || settings.CustomDays == null || settings.CustomDays.Any(day => !Enum.IsDefined(day)) || settings.GraceSeconds is < 0 or > 60 || settings.Items == null) throw new InvalidDataException("全局规则无效，宽限必须为 0～60 秒。");
        if (settings.Items.Any(item => item == null || item.Id == Guid.Empty || item.Time < TimeSpan.Zero || item.Time >= TimeSpan.FromDays(1) || item.Time.Ticks % TimeSpan.TicksPerMinute != 0 || string.IsNullOrWhiteSpace(item.Content) || (item.DaysOfWeek != null && item.DaysOfWeek.Any(day => !Enum.IsDefined(day))))) throw new InvalidDataException("任务 Id、时间、星期或内容无效。");
        if (settings.Items.Select(item => item.Id).Distinct().Count() != settings.Items.Count) throw new InvalidDataException("任务 Id 重复。");
    }
    /// <summary>先验证配置，再执行安全写入；失败时抛出异常供界面提示。</summary>
    public void SaveSettings(ReminderSettings settings) { Validate(settings); Write(ConfigurationPath, settings); }
    /// <summary>保存触发状态，调用成功后调度才可以发布弹窗消息。</summary>
    public void SaveState(ReminderExecutionState state) => Write(StatePath, state);
    private void Write<T>(string file, T value)
    {
        Directory.CreateDirectory(_directory);
        // 临时文件与目标同目录，保证替换发生在同一卷；唯一名称避免临时文件冲突。
        string temporary = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            // Flush(true) 请求将缓冲区写入磁盘，再替换原文件，减少异常中断造成的半文件。
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { JsonSerializer.Serialize(stream, value, _options); stream.Flush(true); }
            // 已有文件使用 Replace，首次创建使用 Move；不先删除原文件。
            if (File.Exists(file)) File.Replace(temporary, file, null); else File.Move(temporary, file);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
