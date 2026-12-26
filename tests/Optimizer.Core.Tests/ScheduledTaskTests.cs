using System.Globalization;
using System.Xml.Linq;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>Windows' own scheduled tasks: which are protected and why, switching the others with undo, and what a list shows about a task.</summary>
public class ScheduledTaskTests
{
    private const string Maps = @"\Microsoft\Windows\Maps\MapsToastTask";
    private static readonly Facts Pc = new Facts().Set("os.build", 26300).Set("elevated", true);
    private static readonly ApplyOptions Expert = new() { ContinueWithoutRestorePoint = true, ExpertMode = true };

    private static ScheduledTaskInfo Task(string path, bool enabled = true) => new(path, enabled, "Microsoft", @"C:\Windows\System32\x.exe", "/quiet", false, false, null);

    private static TaskRow Row(string path, bool enabled = true) => new(Task(path, enabled), [new StartupScanner.TaskAction(@"""C:\Windows\System32\x.exe"" /quiet", @"C:\Windows\System32\x.exe", "")]);

    // ---------------- what is protected ----------------

    [Theory]
    [InlineData(@"\Microsoft\Windows\WindowsUpdate\Scheduled Start", "updates")]
    [InlineData(@"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan", "updates")]
    [InlineData(@"\Microsoft\Windows\Servicing\StartComponentCleanup", "updates")]
    [InlineData(@"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan", "security")]
    [InlineData(@"\Microsoft\Windows\CertificateServicesClient\UserTask", "security")]
    [InlineData(@"\Microsoft\Windows\PI\Secure-Boot-Update", "security")]
    [InlineData(@"\Microsoft\Windows\Time Synchronization\SynchronizeTime", "time")]
    [InlineData(@"\Microsoft\Windows\Registry\RegIdleBackup", "recovery")]
    [InlineData(@"\microsoft\windows\textservicesframework\msctfmonitor", "desktop")]
    public void AProtectedTaskIsNotSwitchedAndSaysWhy(string path, string group)
    {
        var row = Row(path);
        Assert.Equal(group, row.Protection!.Id);
        Assert.NotEmpty(row.Protection.Text("en"));
        Assert.NotEqual(row.Protection.Text("en"), row.Protection.Text("de"));
        Assert.False(row.CanSwitch(allowRisky: true));
        Assert.Null(row.Change(false));
        Assert.Null(row.Change(true));
    }

    [Fact]
    public void TheProtectedTasksAreCompleteAndLeaveTheCatalogsTweaksAlone()
    {
        var groups = CatalogData.Current.ProtectedTasks.Groups;
        Assert.Equal(groups.Count, groups.Select(g => g.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(groups, g =>
        {
            Assert.False(string.IsNullOrWhiteSpace(g.En) || string.IsNullOrWhiteSpace(g.De), g.Id);
            Assert.All(g.Tasks, t => Assert.StartsWith(@"\Microsoft\Windows\", t, StringComparison.Ordinal));
            Assert.NotEmpty(g.Tasks);
            Assert.All(g.Sources, s => Assert.StartsWith("https://", s, StringComparison.Ordinal));
        });
        foreach (var tweak in TweakCatalog.Current.Tweaks)
            foreach (var task in tweak.Actions.OfType<ScheduledTaskAction>())
                Assert.True(CatalogData.Current.ProtectedTasks.Find(task.Path) is null, $"{tweak.Id} turns off {task.Path}, which is protected");
    }

    // ---------------- switching the others ----------------

    [Fact]
    public async Task AWindowsTaskIsTurnedOffInExpertModeAndUndoTurnsItOnAgain()
    {
        using var fx = new EngineFixture();
        fx.Tasks.Enabled[Maps] = true;
        var row = Row(Maps);
        Assert.Equal((false, true, true), (row.CanSwitch(allowRisky: false), row.CanSwitch(allowRisky: true), row.IsWindows));
        var off = row.Change(false)!;

        var refused = await fx.Engine.ApplyAsync(off, Pc, new ApplyOptions { ContinueWithoutRestorePoint = true });
        Assert.Equal("block.expertMode", refused.Blocks!.Single().ReasonKey);
        Assert.True(fx.Tasks.Enabled[Maps]);

        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(off, Pc, Expert)).Outcome);
        Assert.False(fx.Tasks.Enabled[Maps]);
        Assert.True(fx.Engine.Revert(off).Success);
        Assert.True(fx.Tasks.Enabled[Maps]);
        // Only turned off, never deleted.
        Assert.Null(StartupTweaks.Delete(StartupScanner.TaskEntry(row.Task, row.Actions[0])));
    }

    /// <summary>A task whose folder needs special rights, and one that takes the change without an error and keeps its state: both fail and say so.</summary>
    [Fact]
    public async Task ATaskThatCannotBeChangedFailsWithAClearMessage()
    {
        using var fx = new EngineFixture();
        fx.Tasks.Enabled[Maps] = true;
        fx.Tasks.Denied.Add(Maps);
        var off = Row(Maps).Change(false)!;
        var result = await fx.Engine.ApplyAsync(off, Pc, Expert);
        Assert.Equal(ApplyOutcome.Failed, result.Outcome);
        Assert.Equal("Windows does not allow changes to this task.", result.ErrorIn("en"));
        Assert.Equal("Windows lässt Änderungen an dieser Aufgabe nicht zu.", result.ErrorIn("de"));
        Assert.Null(fx.Store.Get(off.Id));

        fx.Tasks.Denied.Clear();
        fx.Tasks.Stubborn.Add(Maps);
        result = await fx.Engine.ApplyAsync(off, Pc, Expert);
        Assert.Equal(ApplyOutcome.Failed, result.Outcome);
        Assert.Equal("Windows hat die Änderung an dieser Aufgabe nicht übernommen.", result.ErrorIn("de"));
        Assert.Null(fx.Store.Get(off.Id));

        // The same for an undo: the entry stays, so it can be tried again.
        fx.Tasks.Stubborn.Clear();
        await fx.Engine.ApplyAsync(off, Pc, Expert);
        fx.Tasks.Denied.Add(Maps);
        var undo = fx.Engine.Revert(off);
        Assert.False(undo.Success);
        Assert.NotNull(fx.Store.Get(off.Id));
    }

    // ---------------- what a list shows ----------------

    [Fact]
    public void ARowSaysWhatATaskRunsAndWhoseItIs()
    {
        using var fx = new EngineFixture();
        fx.Tasks.Listed.Add(Task(@"\Vendor\Updater") with { Author = "Vendor Inc.", NextRun = new DateTime(2027, 1, 2, 3, 0, 0), State = ScheduledTaskState.Ready });
        fx.Tasks.Listed.Add(Task(Maps));
        var rows = TaskRow.List(fx.Tasks, new StartupScanner(fx.Registry, fx.Tasks, null));
        Assert.Equal(["MapsToastTask", "Updater"], rows.Select(r => r.Name));
        var updater = rows[1];
        Assert.Equal((@"\Vendor\", @"""C:\Windows\System32\x.exe"" /quiet", "Vendor Inc.", false), (updater.Folder, updater.Runs, updater.Vendor, updater.IsWindows));
        Assert.Equal((ScheduledTaskState.Ready, 2027), (updater.Task.State, updater.Task.NextRun!.Value.Year));
        // Another program's task needs no Expert mode, and its change is the one of the Startup page.
        Assert.True(updater.CanSwitch(allowRisky: false));
        Assert.Equal(StartupTweaks.Set(new StartupScanner(fx.Registry, fx.Tasks, null).ScheduledTasks().Single(e => e.Target == updater.Path), false)!.Id, updater.Change(false)!.Id);
        Assert.Equal("Vendor GmbH", (updater with { Signature = new SignatureInfo(SignatureStatus.Signed, "Vendor GmbH", false) }).Vendor);
        // Tunero's own task is turned on and off in Settings.
        Assert.False(Row(OwnTaskAction.Folder + "Apply changes again").CanSwitch(allowRisky: true));
    }

    private static string Words(string triggers, string lang, string settings = "") => TaskTrigger.Text(TaskTrigger.Read(XElement.Parse(
        $"""<Task xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task"><Triggers>{triggers}</Triggers><Settings>{settings}</Settings></Task>""")), lang, CultureInfo.GetCultureInfo("de-DE"));

    [Theory]
    [InlineData("<LogonTrigger/>", "At sign-in", "Bei der Anmeldung")]
    [InlineData("<BootTrigger/><LogonTrigger/>", "At startup; at sign-in", "Beim Systemstart; bei der Anmeldung")]
    [InlineData("<CalendarTrigger><StartBoundary>2026-01-01T03:00:00</StartBoundary><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>", "Every day at 03:00", "Jeden Tag um 03:00")]
    [InlineData("<CalendarTrigger><StartBoundary>2026-01-01T03:00:00</StartBoundary><ScheduleByDay><DaysInterval>3</DaysInterval></ScheduleByDay></CalendarTrigger>", "Every 3 days at 03:00", "Alle 3 Tage um 03:00")]
    [InlineData("<CalendarTrigger><StartBoundary>2026-01-01T12:30:00</StartBoundary><ScheduleByWeek><WeeksInterval>1</WeeksInterval><DaysOfWeek><Sunday/><Monday/></DaysOfWeek></ScheduleByWeek></CalendarTrigger>",
        "Every week on Monday, Sunday at 12:30", "Jede Woche am Montag, Sonntag um 12:30")]
    [InlineData("<CalendarTrigger><StartBoundary>2026-01-01T12:30:00</StartBoundary><ScheduleByMonth/></CalendarTrigger>", "Every month at 12:30", "Jeden Monat um 12:30")]
    [InlineData("<TimeTrigger><StartBoundary>2026-01-02T03:04:00</StartBoundary></TimeTrigger>", "Once, on 02.01.2026 at 03:04", "Einmal, am 02.01.2026 um 03:04")]
    [InlineData("<TimeTrigger><Repetition><Interval>PT6H</Interval></Repetition><StartBoundary>2026-01-02T03:04:00</StartBoundary></TimeTrigger>", "Every 6 hours", "Alle 6 Stunden")]
    [InlineData("<LogonTrigger><Repetition><Interval>PT15M</Interval></Repetition></LogonTrigger>", "At sign-in, then every 15 minutes", "Bei der Anmeldung, danach alle 15 Minuten")]
    [InlineData("<WnfStateChangeTrigger/><WnfStateChangeTrigger/>", "When Windows reports a change", "Wenn Windows eine Änderung meldet")]
    [InlineData("<BootTrigger><Enabled>false</Enabled></BootTrigger><IdleTrigger/>", "When the PC is idle", "Wenn der PC nichts zu tun hat")]
    [InlineData("<BootTrigger><Enabled>false</Enabled></BootTrigger>", "Never by itself: its triggers are off", "Nie von selbst: Ihre Auslöser sind aus")]
    [InlineData("", "Only when a program or a person starts it", "Nur, wenn ein Programm oder ein Mensch sie startet")]
    [InlineData("<SomethingNew/>", "On a schedule or event", "Nach Zeitplan oder Ereignis")]
    [InlineData("<TimeTrigger><Repetition><Interval>soon</Interval></Repetition><StartBoundary>never</StartBoundary></TimeTrigger>", "On a schedule or event", "Nach Zeitplan oder Ereignis")]
    public void ATriggerIsSaidInWords(string xml, string en, string de)
    {
        Assert.Equal(en, Words(xml, "en"));
        Assert.Equal(de, Words(xml, "de"));
    }

    /// <summary>A maintenance task has no trigger: Windows starts it when the PC is idle and plugged in.</summary>
    [Fact]
    public void AMaintenanceTaskSaysSo() =>
        Assert.Equal("During automatic maintenance", Words("", "en", "<MaintenanceSettings><Period>P7D</Period></MaintenanceSettings>"));

    [Fact]
    [Trait("Category", "Hardware")]
    public void TheTasksOfThisPcAreReadWithTheirTriggers()
    {
        var tasks = new Platform.SystemTaskScheduler().List();
        Assert.NotEmpty(tasks);
        Assert.Contains(tasks, t => t.Triggers.Any(x => x.Kind == TaskTriggerKind.SignIn));
        Assert.Contains(tasks, t => t.State == ScheduledTaskState.Ready && t.NextRun > DateTime.Now);
        Assert.Contains(tasks, t => t.Description is not null);
        Assert.All(tasks, t => Assert.NotEmpty(TaskTrigger.Text(t.Triggers, "de")));
    }
}
