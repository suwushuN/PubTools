using System.IO;
using System.Windows;
using PIVReminder.Models;
using PIVReminder.Services;
using PIVReminder.Views;
using PIVReminder.ViewModels;

internal static class Program
{
    private static int _passed;
    [STAThread]
    private static int Main()
    {
        string directory = Path.Combine(Path.GetTempPath(), "PIVReminder-verify-" + Guid.NewGuid());
        try
        {
            var storage = new ReminderStorageService(directory);
            var defaults = storage.LoadSettings();
            Assert(defaults.Items.Count == 9 && defaults.Mode == RunMode.Weekdays, "默认九条工作日提醒");
            defaults.Items[0].Content = "持久化验证"; storage.SaveSettings(defaults);
            Assert(storage.LoadSettings().Items[0].Content == "持久化验证", "配置保存重载");
            var duplicate = ReminderSettings.CreateDefault(); duplicate.Items[1].Id = duplicate.Items[0].Id;
            Throws(() => storage.SaveSettings(duplicate), "重复 Id 拒绝");
            var invalid = ReminderSettings.CreateDefault(); invalid.Items[0].Content = " ";
            Throws(() => storage.SaveSettings(invalid), "空内容拒绝");
            invalid.Items[0].Content = "有效"; invalid.Items[0].Time = TimeSpan.FromHours(24);
            Throws(() => storage.SaveSettings(invalid), "无效时间拒绝");
            File.WriteAllText(storage.ConfigurationPath, "{broken");
            Throws(() => storage.LoadSettings(), "损坏配置提示异常");
            Assert(File.ReadAllText(storage.ConfigurationPath) == "{broken", "损坏配置不覆盖");
            DateTime monday = new(2026, 11, 16, 9, 0, 0);
            RunCase(directory, monday, monday.AddHours(1), 1, "准时触发");
            RunCase(directory, monday, monday.AddHours(1).AddSeconds(30), 1, "延迟三十秒补发");
            RunCase(directory, monday, monday.AddHours(1).AddSeconds(60), 1, "延迟六十秒补发边界");
            RunCase(directory, monday, monday.AddHours(1).AddSeconds(61), 0, "超过六十秒跳过");
            RunCase(directory, monday.AddHours(1).AddSeconds(1), monday.AddHours(1).AddSeconds(30), 0, "启动历史不补发");
            RunCase(directory, monday.AddDays(5), monday.AddDays(5).AddHours(1), 0, "周末跳过");
            RunCase(directory, monday, monday.AddHours(1), 0, "禁用任务跳过", enabled:false);
            RunCase(directory, monday, monday.AddHours(1), 1, "每天模式周末运行", mode:RunMode.EveryDay, weekend:true);
            var settings = new ReminderSettings { Items = [new ReminderItem { Time=TimeSpan.FromHours(10), Content="状态测试" }] };
            var state = new ReminderExecutionState(); int fired=0;
            using(var scheduler = new ReminderSchedulerService(settings,state,storage,()=>monday))
            {
                scheduler.RemindersDue += messages=>fired+=messages.Count;
                scheduler.Start(); scheduler.Pause(); scheduler.Check(monday.AddHours(1));
                Assert(fired==0, "暂停不触发");
                scheduler.Start(); scheduler.Check(monday.AddHours(1)); scheduler.Check(monday.AddHours(1).AddSeconds(1));
                Assert(fired==1, "恢复并同日防重复");
                scheduler.Check(monday.AddDays(1).AddHours(1)); scheduler.Check(monday.AddHours(1));
                Assert(fired==2, "跨日期运行和日期回拨防重复");
            }
            using(var restarted = new ReminderSchedulerService(settings,storage.LoadState(),storage,()=>monday))
            {
                restarted.RemindersDue += messages=>fired+=messages.Count;
                restarted.Start(); restarted.Check(monday.AddHours(1));
                Assert(fired==2, "重启读取状态防重复");
            }
            settings.Mode=RunMode.Custom; settings.CustomDays=[DayOfWeek.Tuesday];
            using(var custom = new ReminderSchedulerService(settings,new(),storage,()=>monday))
            {
                int count=0; custom.RemindersDue += messages=>count+=messages.Count;
                custom.Start(); custom.Check(monday.AddHours(1)); Assert(count==0,"自定义星期排除");
                custom.Check(monday.AddDays(1).AddHours(1)); Assert(count==1,"自定义星期允许");
            }
            string blocked=Path.Combine(directory,"blocked"); File.WriteAllText(blocked,"block");
            using(var scheduler = new ReminderSchedulerService(new ReminderSettings { Items=settings.Items },new(),new ReminderStorageService(blocked),()=>monday))
            {
                bool failed=false; int count=0; scheduler.Failed+=_=>failed=true; scheduler.RemindersDue+=_=>count++;
                scheduler.Start(); scheduler.Check(monday.AddHours(1));
                Assert(failed && !scheduler.IsRunning && count==0, "状态保存失败暂停且不显示");
            }
            var app = new VerificationApplication { ShutdownMode=ShutdownMode.OnExplicitShutdown };
            VerifyDailyTasks(directory);
            using(var popups = new ReminderPopupService())
            {
                popups.Show([new ReminderMessage("测试一",monday,true)]);
                popups.Show([new ReminderMessage("测试二",monday,true)]);
                Assert(app.Windows.OfType<ReminderPopupWindow>().Count()==1,"多提醒复用窗口");
                var window=app.Windows.OfType<ReminderPopupWindow>().Single();
                var list=(System.Windows.Controls.ItemsControl)window.FindName("Messages");
                Assert(list.Items.Count==2,"合并保留所有消息");
                Assert(window.Topmost && !window.ShowInTaskbar && !window.ShowActivated,"置顶及非抢焦点设置");
                window.Close();
                popups.Show([new ReminderMessage("关闭后再次提醒",monday,true)]);
                Assert(app.Windows.OfType<ReminderPopupWindow>().Count()==1,"关闭后重新显示");
            }
            var main = new MainWindow();
            main.Show();
            bool exitRequested = false;
            using (var tray = new TrayIconService(main, () => exitRequested = true))
            {
                main.WindowState = WindowState.Minimized;
                Assert(!main.IsVisible && !main.ShowInTaskbar, "最小化后隐藏窗口及任务栏按钮");
                tray.RestoreWindow();
                Assert(main.IsVisible && main.ShowInTaskbar && main.WindowState == WindowState.Normal, "托盘恢复窗口及任务栏按钮");
                main.Close();
                Assert(!main.IsVisible && !main.ShowInTaskbar, "关闭主窗口驻留托盘");
                tray.RestoreWindow();
                Assert(main.IsVisible, "关闭隐藏后仍可恢复");
                Assert(!exitRequested, "最小化及恢复不会触发退出");
            }
            app.ExitApplication();
            Console.WriteLine($"PASS: {_passed} checks"); return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if(Directory.Exists(directory)) Directory.Delete(directory,true); }
    }
    private static void VerifyDailyTasks(string directory)
    {
        var storage = new ReminderStorageService(Path.Combine(directory, "daily"));
        var settings = new ReminderSettings
        {
            Items = Enumerable.Range(0, 5).Select(index => new ReminderItem
            { Time = TimeSpan.FromHours(9 + index), Content = "公共" + index }).ToList()
        };
        var ids = settings.Items.Select(item => item.Id).ToArray();
        var owner = new Window();
        owner.Show();
        using var scheduler = new ReminderSchedulerService(settings, new(), storage, () => new DateTime(2026, 11, 16, 7, 0, 0));
        using var popups = new ReminderPopupService();
        var vm = new MainViewModel(settings, storage, scheduler, popups, owner);
        int todayIndex = DateTime.Today.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)DateTime.Today.DayOfWeek;
        Assert(vm.SelectedDayIndex == todayIndex, "默认选择当天星期");
        vm.SelectedDayIndex = 1;
        CompleteEditor(() => vm.AddCommand.Execute(null), "08:00", "晨会");
        var meeting = settings.Items.Single(item => item.Content == "晨会");
        Assert(meeting.DaysOfWeek!.SequenceEqual(new[] { DayOfWeek.Monday }), "周一新增自动归属周一");
        Assert(vm.VisibleItems.Count == 6 && vm.VisibleItems.First() == meeting, "周一五条公共加晨会按时间合并");
        Assert(vm.VisibleItems.Where(item => item.DaysOfWeek == null).Select(item => item.Id).SequenceEqual(ids), "公共任务不复制且保持 Id");
        vm.SelectedDayIndex = 5;
        CompleteEditor(() => vm.AddCommand.Execute(null), "14:00", "培训");
        var training = settings.Items.Single(item => item.Content == "培训");
        Assert(training.DaysOfWeek!.SequenceEqual(new[] { DayOfWeek.Friday }), "周五新增自动归属周五");
        Assert(vm.VisibleItems.Count == 6 && vm.VisibleItems.Last() == training && !vm.VisibleItems.Contains(meeting), "周五公共加培训且不混入晨会");
        vm.SelectedDayIndex = 2;
        Assert(vm.VisibleItems.Count == 5, "普通星期只显示公共五条");
        vm.SelectedDayIndex = 0;
        CompleteEditor(() => vm.AddCommand.Execute(null), "15:00", "新增公共");
        var addedCommon = settings.Items.Single(item => item.Content == "新增公共");
        Assert(addedCommon.DaysOfWeek == null && vm.VisibleItems.Count == 6, "公共分类新增保持公共归属");
        vm.SelectedDayIndex = 1;
        CompleteEditor(() => vm.EditCommand.Execute(meeting), "09:00", "晨会已调整");
        var editedMeeting = settings.Items.Single(item => item.Id == meeting.Id);
        Assert(editedMeeting.DaysOfWeek!.SequenceEqual(meeting.DaysOfWeek!) && editedMeeting.Id == meeting.Id, "额外任务编辑保留 Id 及星期");
        Assert(vm.VisibleItems[0].Id == ids[0] && vm.VisibleItems[1] == editedMeeting, "相同时间公共排在额外之前");
        CompleteEditor(() => vm.EditCommand.Execute(vm.Items.Single(item => item.Id == ids[0])), "09:00", "公共已调整");
        vm.SelectedDayIndex = 5;
        Assert(vm.VisibleItems.Single(item => item.Id == ids[0]).Content == "公共已调整", "从星期列表编辑公共对其他日期生效");
        var legacy = new ReminderItem { Content = "历史多星期任务", Time = TimeSpan.FromHours(14), DaysOfWeek = [DayOfWeek.Monday, DayOfWeek.Friday] };
        settings.Items.Add(legacy); vm.Items.Add(legacy);
        CompleteEditor(() => vm.EditCommand.Execute(legacy), "14:00", "历史多星期已编辑");
        Assert(settings.Items.Single(item => item.Id == legacy.Id).DaysOfWeek!.SequenceEqual(legacy.DaysOfWeek), "历史多星期任务编辑不拆分");
        vm.SelectedDayIndex = 1;
        Assert(vm.VisibleItems.Any(item => item.Id == legacy.Id), "历史多星期任务周一可见");
        vm.SelectedDayIndex = 5;
        Assert(vm.VisibleItems.Any(item => item.Id == legacy.Id), "历史多星期任务周五可见");
        Assert(vm.VisibleItems.Where(item => item.Time == TimeSpan.FromHours(14)).Select(item => item.Id).SequenceEqual(new[] { training.Id, legacy.Id }), "同时间同来源保持原集合顺序");
        vm.SelectedDayIndex = 6;
        Assert(vm.DaySummary.Contains("禁用"), "工作日模式周六提示禁用但公共仍可查看");
        vm.Mode = (int)RunMode.EveryDay;
        Assert(vm.DaySummary.Contains("允许执行"), "每天模式周末提示更新");
        vm.Mode = (int)RunMode.Custom;
        foreach (var option in vm.Days) option.IsSelected = option.Day == DayOfWeek.Sunday;
        vm.SelectedDayIndex = 7;
        Assert(vm.DaySummary.Contains("允许执行"), "自定义全局日期实时更新提示");
        vm.SaveCommand.Execute(null);
        var reloaded = storage.LoadSettings();
        Assert(reloaded.Items.Count == settings.Items.Count && reloaded.Items.Single(item => item.Id == training.Id).DaysOfWeek!.Single() == DayOfWeek.Friday, "公共及额外配置保存重载");
        Assert(!File.ReadAllText(storage.ConfigurationPath).Contains("ScopeDescription"), "显示范围说明不写入配置");
        // 用独立的五条公共加两条额外验证真实调度，不改正式默认值。
        var scheduleSettings = new ReminderSettings { Items = settings.Items.Where(item => ids.Contains(item.Id)).Concat(new[]
        {
            new ReminderItem { Content="晨会", Time=TimeSpan.FromHours(8), DaysOfWeek=[DayOfWeek.Monday] },
            new ReminderItem { Content="培训", Time=TimeSpan.FromHours(14), DaysOfWeek=[DayOfWeek.Friday] },
            new ReminderItem { Content="周六额外", Time=TimeSpan.FromHours(14), DaysOfWeek=[DayOfWeek.Saturday] }
        }).ToList() };
        var executionState = new ReminderExecutionState();
        using (var actual = new ReminderSchedulerService(scheduleSettings, executionState, storage, () => new DateTime(2026,11,16,7,0,0)))
        {
            var messages = new List<ReminderMessage>();
            actual.RemindersDue += batch => messages.AddRange(batch);
            actual.Start();
            for (int offset=0; offset<6; offset++)
            {
                messages.Clear();
                for (int hour=8; hour<=14; hour++) actual.Check(new DateTime(2026,11,16).AddDays(offset).AddHours(hour));
                Assert(messages.Count == (offset is 0 or 4 ? 6 : offset == 5 ? 0 : 5), "实际调度公共加额外：" + offset);
            }
            messages.Clear();
            actual.Check(new DateTime(2026,11,16,8,0,0));
            Assert(messages.Count==0, "合并任务日期回拨及重复检查不重发");
            scheduleSettings.Mode=RunMode.EveryDay;
            actual.Check(new DateTime(2026,11,21,14,0,0));
            Assert(messages.Count==1 && messages[0].Content=="周六额外", "周末额外受全局规则限制，改每天后可执行");
        }
        Assert(settings.Items.Count==9 && vm.Items.Count==9, "分类切换不增删底层配置");
        owner.Close();
    }

    private static void CompleteEditor(Action open, string time, string content)
    {
        Application.Current.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var editor = Application.Current.Windows.OfType<ReminderEditorWindow>().Single();
            ((System.Windows.Controls.TextBox)editor.FindName("TimeInput")).Text = time;
            ((System.Windows.Controls.TextBox)editor.FindName("ContentInput")).Text = content;
            typeof(ReminderEditorWindow).GetMethod("SaveClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .Invoke(editor, new object[] { editor, new RoutedEventArgs() });
        }));
        open();
    }

    private static void RunCase(string directory, DateTime start, DateTime now, int expected, string name, bool enabled=true, RunMode mode=RunMode.Weekdays, bool weekend=false)
    {
        if(weekend) { start=start.AddDays(5); now=now.AddDays(5); }
        var settings=new ReminderSettings { Mode=mode, Items=[new ReminderItem { Time=TimeSpan.FromHours(10), Content="测试实例", IsEnabled=enabled }] };
        using var scheduler=new ReminderSchedulerService(settings,new(),new ReminderStorageService(directory),()=>start);
        int count=0; scheduler.RemindersDue+=messages=>count+=messages.Count;
        scheduler.Start(); scheduler.Check(now); Assert(count==expected,name);
    }
    private static void Assert(bool condition,string name)
    {
        if(!condition) throw new Exception("FAIL: "+name);
        _passed++; Console.WriteLine("PASS: "+name);
    }
    private static void Throws(Action action,string name)
    {
        try { action(); } catch { Assert(true,name); return; }
        throw new Exception("FAIL: "+name);
    }
}

/// <summary>模态窗口会启动 Dispatcher 消息循环；覆盖启动入口，避免装配正式服务或访问用户配置。</summary>
internal sealed class VerificationApplication : PIVReminder.App
{
    protected override void OnStartup(StartupEventArgs e) { }
}
