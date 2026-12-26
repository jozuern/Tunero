using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.History;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Stability;

namespace Optimizer.App.Tests;

/// <summary>The three parts of Health in words, on made-up results and the made-up laptop of --laptop-demo.</summary>
// With the tests that switch the app's language: some here do too.
[Collection(nameof(ChangeGateCollection))]
public sealed class HealthPartsTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    private static HardwareProfile Laptop() => DemoLaptop.Of(new HardwareProfile
    {
        Os = new BuildInfo(26300, 0, "26H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null),
        Power = new PowerInfo(Guid.Empty, "Balanced", PowerPersonality.Balanced, null, null, null, null, true, false, false, null),
    }, Now);

    private static void In(string language, Action test)
    {
        var before = Loc.Instance.Language;
        Loc.Instance.SetLanguage(language);
        try { test(); }
        finally { Loc.Instance.SetLanguage(before); }
    }

    private static FindingItemViewModel Row(string id, FindingStatus status, bool ignored = false) =>
        new(new Finding { Id = id, Kind = FindingKind.Advisor, Status = status }, Loc.Instance.Language, null, "gaming") { IsIgnored = ignored };

    // ---------------- the results of a part ----------------

    [Fact]
    public void APartShowsWhatNeedsALookFirstAndFoldsTheRest() => In("en", () =>
    {
        var part = new HealthPart(HealthPart.StabilityChecks, foldPassed: true);
        part.Show(
        [
            Row(HardwareErrorCheck.Id, FindingStatus.Ok), Row(ProblemDeviceCheck.Id, FindingStatus.Unknown), Row(StorageErrorCheck.Id, FindingStatus.Info),
            Row(GraphicsResetCheck.Id, FindingStatus.Problem, ignored: true), Row(UnexpectedRestartCheck.Id, FindingStatus.Problem),
            // No result about this PC's health: a check of another part, and one for a part this PC does not have.
            Row(DiskHealthCheck.Id, FindingStatus.Problem), Row(DriverPolicyCheck.Id, FindingStatus.Unsupported),
        ]);
        Assert.Equal([UnexpectedRestartCheck.Id, StorageErrorCheck.Id, ProblemDeviceCheck.Id], part.Rows.Select(r => r.Finding.Id));
        Assert.Equal([GraphicsResetCheck.Id, HardwareErrorCheck.Id], part.Folded.Select(r => r.Finding.Id));
        Assert.Equal("1 problem, 1 note, 1 check without an answer", part.Answer);
        Assert.Equal("1 check passed, 1 ignored", part.FoldedText);
    });

    [Theory]
    [InlineData("en", "no problems so far, 1 result still being read, 1 check without an answer")]
    [InlineData("de", "bisher keine Probleme, 1 Ergebnis wird noch gelesen, 1 Prüfung ohne Ergebnis")]
    public void WhatIsStillBeingReadIsNoMissingAnswer(string language, string answer) => In(language, () =>
    {
        var part = new HealthPart(HealthPart.StabilityChecks, foldPassed: true);
        part.Show([new(Finding.NotRead(HardwareErrorCheck.Id) with { StillReading = true }, language, null, "gaming"), Row(ProblemDeviceCheck.Id, FindingStatus.Unknown)]);
        Assert.Equal(answer, part.Answer);
    });

    /// <summary>The lists that a part fills say why they are empty: the part has not answered, or it could not be read.</summary>
    [Fact]
    public void AnEmptyListSaysWhetherItsPartIsStillBeingRead()
    {
        var pc = new FakePageHost().Profile! with { Extras = new HardwareExtras { DiskHealthUnread = true } };
        foreach (var (reading, days, disks) in new[] { (true, "Scan_StillReadingDetails", "Scan_StillReadingDetails"), (false, "Health_DaysUnread", "Health_DisksNone") })
        {
            var page = new HealthViewModel(new FakePageHost { Profile = pc with { StillReading = reading ? new HashSet<string> { ScanPart.EventLogs, ScanPart.DiskHealth } : new HashSet<string>() } });
            page.BuildDays();
            page.BuildDisks();
            Assert.Equal((Loc.Instance[days], true, Loc.Instance[disks]), (page.DaysTitle, page.DisksEmpty, page.DisksEmptyText));
        }
    }

    [Fact]
    public void ProtectionKeepsARowForWhatIsFine() => In("en", () =>
    {
        var part = new HealthPart(HealthPart.ProtectionChecks, foldPassed: false);
        part.Show([Row(ProtectionCheck.Id, FindingStatus.Ok), Row(UpdatesCheck.Id, FindingStatus.Ok)]);
        Assert.Equal(2, part.Rows.Count);
        Assert.Empty(part.Folded);
        Assert.Equal("no problems", part.Answer);
        part.Show([]);
        Assert.Equal("nothing was checked", part.Answer);
    });

    /// <summary>A check in two parts would count twice, one in none would be missing from the page.</summary>
    [Fact]
    public void EveryCheckOfAPartExistsOnce()
    {
        var all = HealthPart.StabilityChecks.Concat(HealthPart.ProtectionChecks).Concat(HealthPart.ConditionChecks).ToList();
        Assert.Equal(all.Count, all.Distinct(StringComparer.Ordinal).Count());
        Assert.All(all, id => Assert.NotNull(DocStore.GetOrEnglish(id, "en")));
    }

    /// <summary>
    /// A PC that switches off, reports hardware errors or has a failing drive is a problem whatever it is used for: the
    /// profile Battery life hid the shutdowns and gave such a laptop 100 of 100. A new profile has to list all of them.
    /// </summary>
    [Fact]
    public void NoProfileHidesWhatIsAProblemOnEveryPc()
    {
        var everybody = HealthPart.StabilityChecks.Concat([DiskHealthCheck.Id, SsdFirmwareCheck.Id, KnownFaultCheck.Id, LowDiskSpaceCheck.Id]);
        Assert.All(from p in CatalogData.Current.Profiles.Profiles from id in everybody select (Profile: p, Id: id), x =>
        {
            var problem = new Finding { Id = x.Id, Kind = FindingKinds.FromId(x.Id), Status = FindingStatus.Problem, Impact = 3 };
            var (visible, impact) = ProfileView.Finding(x.Profile, problem);
            Assert.True(visible && impact >= 1, $"{x.Profile.Id} hides {x.Id} or takes nothing off for it");
        });
    }

    [Fact]
    public void ThePageAnswersInOneLineAndSaysWhenItCannot() => In("en", () =>
    {
        var host = new FakePageHost { Profile = null };
        var failed = false;
        var page = new HealthViewModel(host)
        {
            Results = checks => checks.Contains(DiskHealthCheck.Id) ? [Row(DiskHealthCheck.Id, FindingStatus.Problem)] : [], ScanFailed = () => failed,
        };
        page.BuildResults();
        Assert.False(page.HasResult);
        Assert.Equal("", page.Answer);
        Assert.Equal(Loc.Instance["Health_Scanning"], page.Note);
        failed = true;
        page.BuildResults();
        Assert.Equal(Loc.Instance["Health_NoResult"], page.Note);

        host.Profile = Laptop();
        page.BuildResults();
        Assert.True(page.HasResult);
        Assert.Equal("Stability: nothing was checked. Protection and data: nothing was checked. Drives and battery: 1 problem.", page.Answer);
        Assert.Equal(DiskHealthCheck.Id, Assert.Single(page.AllRows).Finding.Id);
        host.Profile = host.Profile with { System = host.Profile.System! with { HasBattery = false } };
        page.BuildResults();
        Assert.EndsWith("Drives: 1 problem.", page.Answer, StringComparison.Ordinal);
    });

    // ---------------- the last 30 days ----------------

    [Fact]
    public void ADayTellsItsFaultsThenWhatChanged() => In("en", () =>
    {
        var extras = Laptop().Extras!;
        var timeline = StabilityTimeline.Build(extras)!;
        var days = TimelineText.Days(timeline, id => id == "power.balancedPlan" ? "Balanced plan" : null, Now.ToLocalTime());
        Assert.Equal("6 faults in the last 30 days", TimelineText.Summary(timeline, Now.ToLocalTime()));
        Assert.StartsWith("Program crashed: 2, ", TimelineText.Counts(timeline), StringComparison.Ordinal);
        Assert.Null(TimelineText.Limits(timeline, extras.Stability, Now.ToLocalTime()));

        var crashed = days.SelectMany(d => d.Rows).Single(r => r.Title == "Program crashed: example.exe");
        Assert.StartsWith("2 times, last at ", crashed.When, StringComparison.Ordinal);
        TimelineRow DriveError(HardwareExtras of) => TimelineText.Days(StabilityTimeline.Build(of)!, _ => null, Now.ToLocalTime()).SelectMany(d => d.Rows).Single(r => r.Title == "Drive error: Disk 0");
        // Six minutes before the shutdown: a line of its day, and no claim the check does not make.
        var drive = DriveError(extras);
        Assert.Null(drive.Note);
        Assert.False(string.IsNullOrEmpty(drive.Detail));
        var close = extras.UnexpectedShutdowns![0].Time.AddMinutes(-3);
        Assert.Equal("Shortly before an unexpected shutdown", DriveError(extras with { Stability = extras.Stability! with { DriveEvents = [new DriveEvent(close, DriveEventKind.ControllerReset, 0)] } }).Note);
        var stop = days.SelectMany(d => d.Rows).Single(r => r.Title.StartsWith("Blue screen", StringComparison.Ordinal));
        Assert.Equal("Blue screen: DRIVER_POWER_STATE_FAILURE", stop.Title);

        // Several changes of a kind share a line, and an id no catalog knows any more stays readable.
        var drivers = days.SelectMany(d => d.Rows).Single(r => r.Title == "2 drivers installed");
        Assert.Contains("Example Wi-Fi (23.40.0)", drivers.Detail, StringComparison.Ordinal);
        var own = days.SelectMany(d => d.Rows).Single(r => r.Title == "2 changes with Tunero");
        Assert.True(own.IsChange);
        Assert.Contains("Balanced plan", own.Detail, StringComparison.Ordinal);
        Assert.Contains("battery.boostOffDc", own.Detail, StringComparison.Ordinal);
        foreach (var day in days) Assert.Equal(day.Rows.OrderBy(r => r.IsChange), day.Rows);
    });

    [Fact]
    public void ALogThatBeginsLateSaysSinceWhen() => In("en", () =>
    {
        var extras = new HardwareExtras { UnexpectedShutdowns = [], Stability = new StabilityData { Since = Now.AddDays(-3), HardwareErrors = [], GraphicsEvents = [], DriveEvents = [], RefusedDrivers = [], Changes = [] } };
        var timeline = StabilityTimeline.Build(extras)!;
        Assert.Equal("No faults since December 20", TimelineText.Summary(timeline, Now.ToLocalTime()));
        var limits = TimelineText.Limits(timeline, extras.Stability, Now.ToLocalTime())!;
        Assert.Contains(Loc.Instance["Health_LogShort"], limits, StringComparison.Ordinal);
        // The programs' log was not read: that is not "no crashes".
        Assert.Contains("Could not be read: Program crashed", limits, StringComparison.Ordinal);
    });

    /// <summary>The programs' log can go back less far than the other one: "no crashes" is then said of a shorter time.</summary>
    [Theory]
    [InlineData("en", "only goes back to December 18")]
    [InlineData("de", "nur bis zum 18. Dezember zurück")]
    public void AShortProgramsLogSaysSo(string language, string since) => In(language, () =>
    {
        var extras = Laptop().Extras!;
        extras = extras with { Stability = extras.Stability! with { ProgramLogFrom = Now.AddDays(-5) } };
        var limits = TimelineText.Limits(StabilityTimeline.Build(extras)!, extras.Stability, Now.ToLocalTime());
        Assert.Contains(since, limits, StringComparison.Ordinal);
    });

    /// <summary>Undone, a change built for this PC is neither in the catalog nor among the active backups: its name still shows, never its id.</summary>
    [Fact]
    public void AnUndoneChangeBuiltForThisPcHasItsName() => In("en", () =>
    {
        var host = new FakePageHost { Profile = Laptop() };
        var at = DateTime.UtcNow.AddMinutes(-5);
        host.Profile = host.Profile with { Extras = new HardwareExtras { Stability = new StabilityData { Since = at.AddDays(-40) }, OwnChanges = [new OwnChange(at, "default.gpu.gameMode", true) { Page = "gpu.gameMode" }] } };
        var page = new HealthViewModel(host);
        page.BuildDays();
        var row = Assert.Single(page.Days.SelectMany(d => d.Rows));
        Assert.EndsWith(": " + ChangeRunner.StoredTitle("default.gpu.gameMode", "gpu.gameMode", null, "en"), row.Title, StringComparison.Ordinal);
        Assert.DoesNotContain("default.", row.Title, StringComparison.Ordinal);
    });

    [Fact]
    public void AMonthWithManyDaysShowsTheNewestFirst()
    {
        var shutdowns = Enumerable.Range(1, 9).Select(d => new UnexpectedShutdown(DateTime.UtcNow.AddDays(-d), 0, false)).ToList();
        var host = new FakePageHost();
        host.Profile = host.Profile! with { Extras = new HardwareExtras { UnexpectedShutdowns = shutdowns, Stability = new StabilityData { Since = DateTime.UtcNow.AddDays(-90) } } };
        var page = new HealthViewModel(host);
        page.BuildDays();
        Assert.Equal(HealthViewModel.DaysShownFirst, page.Days.Count);
        Assert.Equal(Loc.Instance.Format("Health_ShowAllDays", 9), page.ShowAllDaysText);
        page.ToggleDaysCommand.Execute(null);
        Assert.Equal(9, page.Days.Count);
        Assert.Equal(Loc.Instance["Health_ShowFewerDays"], page.ShowAllDaysText);
        page.ToggleDaysCommand.Execute(null);
        Assert.Equal(HealthViewModel.DaysShownFirst, page.Days.Count);

        host.Profile = host.Profile with { Extras = null };
        page.BuildDays();
        Assert.Empty(page.Days);
        Assert.Null(page.ShowAllDaysText);
        Assert.Equal(Loc.Instance["Health_DaysUnread"], page.DaysTitle);
    }

    // ---------------- the battery ----------------

    private static IReadOnlyList<SummaryItem> Battery(HardwareProfile p, params HistoryRecord[] history) =>
        BatteryText.Rows(p, history, CatalogData.Current.Profiles.Profiles.Single(u => u.Id == "battery"), id => id, Now.ToLocalTime());

    private static SummaryItem Of(IReadOnlyList<SummaryItem> rows, string label) => rows.Single(r => r.Label == Loc.Instance[label]);

    [Fact]
    public void ALaptopTellsWhatItsBatteryHoldsAndUses() => In("en", () =>
    {
        var rows = Battery(Laptop());
        var capacity = Of(rows, "Health_BatteryCapacity");
        Assert.Equal($"Holds {43.5:0.0} of {50.0:0.0} Wh when full (87 %)", capacity.Value);
        Assert.Equal(0.87, capacity.Fill!.Value, 3);
        Assert.Contains(" W on average, about ", Of(rows, "Health_OnBattery").Value, StringComparison.Ordinal);
        var compared = Of(rows, "Health_Compare");
        Assert.StartsWith($"{8.1:0.0} W on average, before it ", compared.Value, StringComparison.Ordinal);
        Assert.Contains("no proof", compared.Detail, StringComparison.Ordinal);
        Assert.Equal("screen off after 5 min, sleep after 15 min, hibernation after 3 h", Of(rows, "Health_Idle").Value);
        Assert.Empty(Battery(Laptop() with { System = null }));
    });

    /// <summary>Too few hours in the log, or a change of yesterday: a sentence, no number.</summary>
    [Fact]
    public void TooLittleDataGivesNoNumber() => In("en", () =>
    {
        var laptop = Laptop();
        var log = laptop.Extras!.PowerHistory!;
        var fresh = laptop with { Extras = laptop.Extras with { OwnChanges = [new OwnChange(Now.AddDays(-1), "battery.boostOffDc", false)] } };
        var compared = Of(Battery(fresh), "Health_Compare");
        Assert.Equal(Loc.Instance["Health_TooLittleData"], compared.Value);
        Assert.StartsWith("battery.boostOffDc, changed ", compared.Detail, StringComparison.Ordinal);
        var empty = Battery(laptop with { Extras = laptop.Extras with { PowerHistory = new PowerHistory([], log.Since) } });
        Assert.Equal(Loc.Instance["Health_TooLittleData"], Of(empty, "Health_OnBattery").Value);
        Assert.Equal(Loc.Instance["Health_TooLittleData"], Of(empty, "Health_Compare").Value);
        Assert.DoesNotContain(empty, r => r.Label == Loc.Instance["Health_Wakes"] || r.Label == Loc.Instance["Health_Standby"]);
    });

    [Fact]
    public void ABatteryThatSaysNothingIsUnknownAndAnEarlierScanIsNamed() => In("de", () =>
    {
        var laptop = Laptop();
        Assert.Equal("Unbekannt", Of(Battery(laptop with { Battery = null }), "Health_BatteryCapacity").Value);
        var earlier = new ScanRecord
        {
            Time = new DateTimeOffset(Now.AddDays(-90)), Profile = "battery", Score = 90, Facts = new ScanFacts { Battery = new BatteryFact(47_000, New: 50_000) },
        };
        Assert.Contains("47,0 Wh am 24. September", Of(Battery(laptop, earlier), "Health_BatteryCapacity").Detail, StringComparison.Ordinal);
        // The battery of another scan was another one.
        var other = earlier with { Facts = new ScanFacts { Battery = new BatteryFact(47_000, New: 60_000) } };
        Assert.DoesNotContain("47,0", Of(Battery(laptop, other), "Health_BatteryCapacity").Detail, StringComparison.Ordinal);
    });

    /// <summary>The history is read once when the page loads; a later scan builds the rows from what was read.</summary>
    [Fact]
    public void WearNamesWhatAnEarlierScanRead() => SingleThread.Run(async () =>
    {
        var host = new FakePageHost { Profile = Laptop() };
        var reads = 0;
        var earlier = new ScanRecord
        {
            Time = DateTimeOffset.Now.AddDays(-60), Profile = "gaming", Score = 90, Facts = new ScanFacts { Drives = [new DriveFact("Example NVMe 500 GB", 5)] },
        };
        var page = new HealthViewModel(host)
        {
            History = () =>
            {
                reads++;
                return [earlier];
            },
        };
        await page.EnsureLoadedAsync();
        var text = Loc.Instance.Format("Health_WearBefore", 5, VisitText.Day(earlier.Time.LocalDateTime, DateTime.Now));
        Assert.EndsWith(text, page.Disks[1].More, StringComparison.Ordinal);
        host.Profile = Laptop();
        page.OnProfileChanged();
        Assert.EndsWith(text, page.Disks[1].More, StringComparison.Ordinal);
        Assert.Equal(1, reads);
    });

    [Fact]
    public void AnNvmeDriveShowsWhatItCountsOverItsLife() => In("en", () =>
    {
        var host = new FakePageHost { Profile = Laptop() };
        var page = new HealthViewModel(host);
        page.BuildDisks();
        page.BuildBattery();
        Assert.Null(page.Disks[0].More);
        Assert.Contains("Spare space left: 100 %", page.Disks[1].More, StringComparison.Ordinal);
        Assert.False(page.DisksEmpty);
        Assert.NotEmpty(page.Battery);
        host.Profile = null;
        page.BuildDisks();
        page.BuildBattery();
        Assert.True(page.DisksEmpty);
        Assert.Empty(page.Battery);
    });
}
