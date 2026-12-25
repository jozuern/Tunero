using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Hardware;
using Optimizer.Core.Hardware.Probes;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;
using Optimizer.Core.Profiles;
using Optimizer.Core.Startup;
using Xunit.Abstractions;
using static Optimizer.Core.Tests.FindingAssert;

namespace Optimizer.Core.Tests;

/// <summary>The group Protection: what Windows says about itself, updates, exclusions, ways back, autostart, remote control.</summary>
public class ProtectionTests(ITestOutputHelper output)
{
    private static readonly DateTime Today = new(2026, 12, 23, 12, 0, 0);

    private static HardwareProfile Pc(ProtectionInfo? protection, bool managed = false) =>
        new() { Os = TestData.Os(), Managed = new ManagedDeviceInfo(managed, false, false), Extras = new HardwareExtras { Protection = protection } };

    private static List<Finding> Results(IFindingCheck check, HardwareProfile pc)
    {
        var results = check.Evaluate(pc, CatalogData.Current).ToList();
        foreach (var f in results)
        {
            AssertRenders(f);
            Assert.Equal((FindingKind.Protection, (int?)null, FindingKind.Protection), (f.Kind, f.Impact, check.Kind));
        }
        return results;
    }

    private static Finding Result(IFindingCheck check, ProtectionInfo? protection, bool managed = false) => Assert.Single(Results(check, Pc(protection, managed)));

    private static IFindingCheck[] All => [new ProtectionCheck(), new UpdatesCheck(() => Today), new DefenderExclusionsCheck(), new RescueCheck(), new UnusualAutostartCheck(), new RemoteToolsCheck()];

    // ---------------- the group ----------------

    [Fact]
    public void WhatWasNotReadIsUnknown()
    {
        foreach (var check in All)
        {
            Assert.Equal(FindingStatus.Unknown, Assert.Single(Results(check, Pc(null))).Status);
            Assert.Equal(FindingStatus.Unknown, Assert.Single(Results(check, Pc(new ProtectionInfo()))).Status);
            Assert.Empty(check.Evaluate(new HardwareProfile { Os = TestData.Os() }, CatalogData.Current));
        }
    }

    [Fact]
    public void ProtectionShowsInEveryProfileWithoutARatingAndOutsideTheScore()
    {
        var problem = Result(new ProtectionCheck(), new ProtectionInfo { Health = new SecurityHealth(ProviderHealth.Poor, ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good) });
        foreach (var profile in CatalogData.Current.Profiles.Profiles)
        {
            var seen = Assert.Single(ProfileView.Findings(profile, [problem]));
            Assert.Null(seen.Impact);
            Assert.Equal(100, ReadinessScore.Compute([seen]));
        }
        Assert.True(IgnoredResults.CanIgnore(problem));
    }

    [Fact]
    public void FactsThatCanNameTheUserStayOutOfReports()
    {
        var exclusion = Result(new DefenderExclusionsCheck(), new ProtectionInfo { Defender = new DefenderInfo(true, true, [@"C:\Users\Anna"], [], []) });
        Assert.Contains(exclusion.Facts, f => f.Value.Contains("Anna", StringComparison.Ordinal));
        Assert.DoesNotContain(exclusion.ForReport().Facts, f => f.Value.Contains("Anna", StringComparison.Ordinal));
        Assert.DoesNotContain("Anna", IgnoredResults.Key(exclusion), StringComparison.Ordinal);
        var entry = Result(new UnusualAutostartCheck(), new ProtectionInfo { UnusualAutostarts = [new(StartupKind.LoadValue, "Load: anna.exe", "load:x")] });
        Assert.Empty(entry.ForReport().Facts);
    }

    // ---------------- Windows Security Center ----------------

    [Theory]
    [InlineData(0, 0, ProviderHealth.Good)]
    [InlineData(0, 2, ProviderHealth.Poor)]
    [InlineData(0, 3, ProviderHealth.Snooze)]
    [InlineData(1, 2, ProviderHealth.Unknown)] // S_FALSE: the service does not run, and "poor" is only its placeholder
    [InlineData(unchecked((int)0x80004005), 0, ProviderHealth.Unknown)]
    public void AStoppedSecurityCenterIsUnknownNotUnprotected(int result, int health, ProviderHealth expected) =>
        Assert.Equal(expected, SecurityCenter.From(result, health));

    [Theory]
    [InlineData(ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Good, FindingStatus.Ok, null)]
    [InlineData(ProviderHealth.Poor, ProviderHealth.Good, ProviderHealth.Good, FindingStatus.Problem, "antivirus")]
    [InlineData(ProviderHealth.Snooze, ProviderHealth.Good, ProviderHealth.Good, FindingStatus.Problem, "antivirus")]
    [InlineData(ProviderHealth.Good, ProviderHealth.Poor, ProviderHealth.Good, FindingStatus.Problem, "firewall")]
    [InlineData(ProviderHealth.Good, ProviderHealth.Good, ProviderHealth.Poor, FindingStatus.Problem, "uac")]
    [InlineData(ProviderHealth.Good, ProviderHealth.Poor, ProviderHealth.Poor, FindingStatus.Problem, "several")]
    [InlineData(ProviderHealth.Unknown, ProviderHealth.Good, ProviderHealth.Good, FindingStatus.Unknown, null)]
    [InlineData(ProviderHealth.NotMonitored, ProviderHealth.Good, ProviderHealth.Good, FindingStatus.Unknown, null)]
    public void ProtectionIsWindowsOwnVerdict(ProviderHealth antivirus, ProviderHealth firewall, ProviderHealth uac, FindingStatus status, string? variant)
    {
        var f = Result(new ProtectionCheck(), new ProtectionInfo { Health = new SecurityHealth(antivirus, firewall, uac, ProviderHealth.Good) });
        Assert.Equal((status, variant, 4), (f.Status, f.Variant, f.Facts.Count));
    }

    // ---------------- updates ----------------

    private static UpdateHistoryInfo Updates(int daysAgo, int? pausedFor = null, int installedDaysAgo = 400) =>
        new(Today.AddDays(-daysAgo), Today.AddDays(-installedDaysAgo), Today.AddHours(-3), pausedFor is { } d ? Today.AddDays(d) : null);

    [Theory]
    [InlineData(10, null, FindingStatus.Ok, null)]
    [InlineData(44, null, FindingStatus.Ok, null)] // one update a month, plus Tunero's own week of delay
    [InlineData(45, null, FindingStatus.Info, "old")]
    [InlineData(90, null, FindingStatus.Problem, "old")]
    [InlineData(10, -5, FindingStatus.Ok, null)] // a pause that is over
    [InlineData(10, 35, FindingStatus.Info, "paused")]
    [InlineData(80, 7, FindingStatus.Info, "paused")]
    [InlineData(95, 7, FindingStatus.Problem, "old")] // the pause alone would be fine
    [InlineData(95, 4000, FindingStatus.Problem, "pausedLong")]
    [InlineData(10, 4000, FindingStatus.Problem, "pausedLong")]
    public void UpdatesAreJudgedByTheLastCumulativeOne(int daysAgo, int? pausedFor, FindingStatus status, string? variant)
    {
        var f = Result(new UpdatesCheck(() => Today), new ProtectionInfo { Updates = Updates(daysAgo, pausedFor) });
        Assert.Equal((status, variant), (f.Status, f.Variant));
    }

    [Fact]
    public void ANewWindowsHasMissedNothingAndAnOrganizationDecidesItself()
    {
        // Installed yesterday from an image that is four months old.
        Assert.Equal(FindingStatus.Ok, Result(new UpdatesCheck(() => Today), new ProtectionInfo { Updates = Updates(120, installedDaysAgo: 1) }).Status);
        Assert.Equal(FindingStatus.Info, Result(new UpdatesCheck(() => Today), new ProtectionInfo { Updates = Updates(120) }, managed: true).Status);
        Assert.Equal(FindingStatus.Unknown, Result(new UpdatesCheck(() => Today), new ProtectionInfo { Updates = new(null, null, null, null) }).Status);
        Assert.Contains("120 days", DocStore.Summary(DocStore.Get(UpdatesCheck.Id, "en")!, Result(new UpdatesCheck(() => Today), new ProtectionInfo { Updates = Updates(120) })), StringComparison.Ordinal);
    }

    [Fact]
    public void PackageTimesAndPausesAreReadAsWindowsWritesThem()
    {
        var at = new DateTime(2026, 12, 22, 2, 37, 55, DateTimeKind.Utc);
        var (high, low) = ((int)(at.ToFileTimeUtc() >> 32), unchecked((int)at.ToFileTimeUtc()));
        Assert.Equal(at.ToLocalTime(), ProtectionProbe.InstallTime(112, high, low));
        Assert.Equal(at.ToLocalTime(), ProtectionProbe.InstallTime(80, high, low));
        Assert.Null(ProtectionProbe.InstallTime(64, 0, 0)); // staged: no time yet
        Assert.Null(ProtectionProbe.InstallTime(112, null, null));
        Assert.Equal(new DateTime(2038, 1, 19, 3, 14, 7, DateTimeKind.Utc), ProtectionProbe.ParsePause("2038-01-19T03:14:07Z")!.Value.ToUniversalTime());
        Assert.Null(ProtectionProbe.ParsePause(null));
        Assert.Null(ProtectionProbe.ParsePause("soon"));
    }

    /// <summary>Months without an update are the problem, not the pause of a week that was just set: the page says both.</summary>
    [Fact]
    public void ALateUpdateIsNamedAlsoWhileUpdatesArePaused()
    {
        var f = Result(new UpdatesCheck(() => Today), new ProtectionInfo { Updates = Updates(95, 7) });
        var en = DocStore.RenderFinding(DocStore.Get(UpdatesCheck.Id, "en")!, f, Labels.Current);
        Assert.Contains("for 95 days", en, StringComparison.Ordinal);
        Assert.Contains("paused until 2026-12-30", en, StringComparison.Ordinal);
        var de = DocStore.RenderFinding(DocStore.Get(UpdatesCheck.Id, "de")!, f, Labels.Current);
        Assert.Contains("seit 95 Tagen", de, StringComparison.Ordinal);
        Assert.Contains("bis 2026-12-30 pausiert", de, StringComparison.Ordinal);
        var notPaused = DocStore.RenderFinding(DocStore.Get(UpdatesCheck.Id, "en")!, Result(new UpdatesCheck(() => Today), new ProtectionInfo { Updates = Updates(95) }), Labels.Current);
        Assert.DoesNotContain("paused until", notPaused, StringComparison.Ordinal);
    }

    // ---------------- exclusions ----------------

    private static string Expand(string text) => text
        .Replace("%SystemDrive%", "C:", StringComparison.OrdinalIgnoreCase).Replace("%SystemRoot%", @"C:\Windows", StringComparison.OrdinalIgnoreCase)
        .Replace("%windir%", @"C:\Windows", StringComparison.OrdinalIgnoreCase).Replace("%ProgramFiles%", @"C:\Program Files", StringComparison.OrdinalIgnoreCase);

    [Theory]
    [InlineData(@"C:", true)]
    [InlineData(@"C:\", true)]
    [InlineData(@"C:\*", true)]
    [InlineData(@"D:\", true)]
    [InlineData(@"C:\Users", true)]
    [InlineData(@"C:\Users\Anna", true)]
    [InlineData(@"c:\users\anna\appdata\local\temp\", true)]
    [InlineData(@"C:\Users\*\AppData\Local\Temp", true)]
    [InlineData(@"C:\Temp\*", true)]
    [InlineData(@"C:\Windows", true)]
    [InlineData(@"%windir%\Temp", true)]
    [InlineData(@"C:\Program Files", true)]
    [InlineData(@"C:\Program Files\Java", true)]
    [InlineData(@"C:\Program Files (x86)\Steam", false)]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Game", false)]
    [InlineData(@"C:\Users\Anna\Documents\Mods", false)]
    [InlineData(@"C:\Users\Anna\AppData\Local\Temp\one.tmp", false)]
    [InlineData(@"C:\Temperature", false)]
    [InlineData("", false)]
    public void FoldersAreComparedWithMicrosoftsList(string folder, bool avoid) =>
        Assert.Equal(avoid, CatalogData.Current.DefenderExclusions.AvoidsFolder(folder, Expand));

    [Fact]
    public void FileTypesAndProgramsAreComparedWithMicrosoftsList()
    {
        var list = CatalogData.Current.DefenderExclusions;
        Assert.All(new[] { "exe", ".EXE", "*.dll", "*", "ps1" }, e => Assert.True(list.AvoidsExtension(e), e));
        Assert.All(new[] { "pak", ".log", "ucas" }, e => Assert.False(list.AvoidsExtension(e), e));
        Assert.All(new[] { "powershell.exe", @"C:\Windows\System32\cmd.exe", @"%windir%\System32\mshta.exe", @"C:\*\java.exe" }, p => Assert.True(list.AvoidsProcess(p, Expand), p));
        // A game's own Java, named with its folder.
        Assert.All(new[] { @"C:\Games\Minecraft\runtime\java.exe", "game.exe", @"D:\Tools\code.exe" }, p => Assert.False(list.AvoidsProcess(p, Expand), p));
    }

    [Fact]
    public void OnlyRiskyExclusionsAreAProblem()
    {
        var f = Result(new DefenderExclusionsCheck(), new ProtectionInfo { Defender = new DefenderInfo(true, true, [@"D:\Games\Foo", @"D:\"], ["exe"], ["foo.exe"]) });
        Assert.Equal(FindingStatus.Problem, f.Status);
        Assert.Equal([@"D:\", ".exe", "2"], f.Facts.Select(x => x.Value));
        Assert.Equal(FindingStatus.Ok, Result(new DefenderExclusionsCheck(), new ProtectionInfo { Defender = new DefenderInfo(true, true, [@"D:\Games\Foo"], [], []) }).Status);
        // Not shown to this account: unknown, not "none". Another antivirus program: nothing to say.
        Assert.Equal(FindingStatus.Unknown, Result(new DefenderExclusionsCheck(), new ProtectionInfo { Defender = new DefenderInfo(true, false, [], [], []) }).Status);
        Assert.Empty(Results(new DefenderExclusionsCheck(), Pc(new ProtectionInfo { Defender = new DefenderInfo(false, false, [], [], []) })));
    }

    [Fact]
    public void ASentenceInPlaceOfTheListIsNoExclusion()
    {
        var hidden = ProtectionProbe.Defender(true, name => name == "ExclusionPath" ? ["N/A: Must be an administrator to view exclusions"] : null);
        Assert.False(hidden.ExclusionsRead);
        Assert.Empty(hidden.Folders);
        Assert.True(ProtectionProbe.Defender(true, _ => null).ExclusionsRead);
        Assert.False(ProtectionProbe.Defender(true, null).ExclusionsRead);
    }

    // ---------------- ways back ----------------

    [Fact]
    public void OnlyAMissingRecoveryEnvironmentIsAProblem()
    {
        Assert.Equal(FindingStatus.Ok, Result(new RescueCheck(), new ProtectionInfo { Rescue = new RescueInfo(true, false, []) }).Status);
        Assert.Equal(FindingStatus.Problem, Result(new RescueCheck(), new ProtectionInfo { Rescue = new RescueInfo(false, true, null) }).Status);
        Assert.Equal(FindingStatus.Unknown, Result(new RescueCheck(), new ProtectionInfo { Rescue = new RescueInfo(null, true, null) }).Status);
        var copies = Result(new RescueCheck(), new ProtectionInfo { Rescue = new RescueInfo(true, true, [Today.AddDays(-2), Today]) });
        Assert.Contains(copies.Facts, f => f is { LabelKey: "fact.newestDriveCopy", Value: "2026-12-23 12:00" });
    }

    [Theory]
    [InlineData("<WindowsRE version=\"2.0\"><InstallState state=\"1\"/></WindowsRE>", true)]
    [InlineData("<WindowsRE version=\"2.0\"><InstallState state=\"0\"/></WindowsRE>", false)]
    [InlineData("<WindowsRE version=\"2.0\"/>", null)]
    [InlineData("not a file of reagentc", null)]
    public void TheRecoveryEnvironmentIsReadFromItsSettings(string xml, bool? on) => Assert.Equal(on, ProtectionProbe.RecoveryEnvironmentOn(xml));

    /// <summary>Turning System Protection on never lowers a limit point-in-time restore uses too.</summary>
    [Fact]
    public void ALargerSpaceForRestorePointsStays()
    {
        Assert.False(RestorePointService.KeepsLimit((2, 100), 5));
        Assert.True(RestorePointService.KeepsLimit((5, 100), 5));
        Assert.True(RestorePointService.KeepsLimit((ulong.MaxValue, 100), 5)); // "UNBOUNDED"
        Assert.False(RestorePointService.KeepsLimit(null, 5));
    }

    // ---------------- autostart ----------------

    private static StartupEntry Entry(StartupKind kind, string name, string? file, bool suspicious, bool? enabled = true) =>
        new(kind, name, file, file, "place", Hive.Machine, enabled, $"{kind}:{name}") { Suspicious = suspicious };

    [Fact]
    public void AValidSignatureExplainsAReplacedProgramOrComponent()
    {
        SignatureInfo Verify(string? file) => file switch
        {
            @"C:\Tools\procexp64.exe" => new(SignatureStatus.Signed, "Microsoft Corporation", false),
            @"C:\Apps\shell.dll" => new(SignatureStatus.Signed, "Some Company", false),
            @"C:\Apps\changed.exe" => new(SignatureStatus.Invalid, null, false),
            _ => new(SignatureStatus.Unsigned, null, false),
        };
        var found = ProtectionProbe.Unusual(
        [
            Entry(StartupKind.ImageHijack, "taskmgr.exe", @"C:\Tools\procexp64.exe", true),
            Entry(StartupKind.ImageHijack, "notepad.exe", @"C:\Apps\shell.dll", true),
            Entry(StartupKind.ShellExtension, "signed", @"C:\Apps\shell.dll", true),
            Entry(StartupKind.ShellExtension, "unsigned", @"C:\Apps\x.dll", true),
            Entry(StartupKind.ShellExtension, "unsigned but off", @"C:\Apps\x.dll", true, enabled: false),
            Entry(StartupKind.StartupFolder, "script but off", @"C:\Apps\x.cmd", true, enabled: false),
            Entry(StartupKind.Winlogon, "Shell", @"C:\Tools\procexp64.exe", true, enabled: null), // has no switch
            Entry(StartupKind.RunKey, "changed", @"C:\Apps\changed.exe", false),
            Entry(StartupKind.RunKey, "changed but off", @"C:\Apps\changed.exe", false, enabled: false),
            Entry(StartupKind.RunKey, "without signature", @"C:\Apps\x.exe", false),
        ], Verify);
        Assert.Equal(["notepad.exe", "unsigned", "Shell", "changed"], found.Select(f => f.Name));
        var f = Result(new UnusualAutostartCheck(), new ProtectionInfo { UnusualAutostarts = found });
        Assert.Equal((FindingStatus.Info, 4), (f.Status, f.Facts.Count));
        Assert.Equal(FindingStatus.Ok, Result(new UnusualAutostartCheck(), new ProtectionInfo { UnusualAutostarts = [] }).Status);
    }

    /// <summary>The scan's shorter list of places finds every entry the Startup page would mark.</summary>
    [Fact]
    public void TheScanReadsEveryPlaceWithMarkedEntries()
    {
        using var registry = new SandboxRegistry();
        void Set(Hive hive, string path, string name, string value) => RegistryValue.Write(registry, hive, path, name, "string", value);
        Set(Hive.Machine, StartupScanner.Winlogon, "Shell", "evil.exe");
        Set(Hive.Machine, StartupScanner.Ifeo + @"\notepad.exe", "Debugger", @"C:\x\d.exe");
        Set(Hive.Machine, StartupScanner.SilentProcessExit + @"\notepad.exe", "MonitorProcess", @"C:\x\m.exe");
        Set(Hive.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows", "AppInit_DLLs", @"C:\x\a.dll");
        RegistryValue.Write(registry, Hive.Machine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows", "LoadAppInit_DLLs", "dword", "1");
        Set(Hive.User, @"Software\Microsoft\Windows NT\CurrentVersion\Windows", "Load", @"C:\x\l.exe");
        Set(Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager", "Execute", "native");
        Set(Hive.Machine, @"SYSTEM\CurrentControlSet\Control\Session Manager\AppCertDlls", "x", @"C:\x\c.dll");
        Set(Hive.Machine, @"SOFTWARE\Microsoft\Command Processor", "AutoRun", @"C:\x\r.cmd");
        Set(Hive.User, @"Software\Classes\exefile\shell\open\command", "", @"C:\x\e.exe");
        var scanner = new StartupScanner(registry, new FakeTasks(), null) { CommonStartupFolder = @"C:\does-not-exist" };
        static List<string> Marked(IEnumerable<StartupEntry> entries) => [.. entries.Where(e => e.Suspicious).Select(e => e.Key).Order(StringComparer.Ordinal)];
        var all = Marked(scanner.ScanAll(includeServicesAndDrivers: false, includeWmi: false));
        Assert.True(all.Count >= 9, string.Join("\n", all));
        Assert.Equal(all, Marked(scanner.ScanMarkable(includeWmi: false)));
    }

    [Fact]
    public void EveryPlaceHasAName()
    {
        foreach (var kind in Enum.GetValues<StartupKind>())
            Assert.All(DocStore.Languages, l => Assert.True(Labels.Current.Has(l, UnusualAutostartCheck.LabelFor(kind)), $"{kind} ({l})"));
        var many = Enumerable.Range(1, 8).Select(i => new UnusualAutostart(StartupKind.WmiConsumer, $"n{i}", $"k{i}")).ToList();
        Assert.Equal("3", Result(new UnusualAutostartCheck(), new ProtectionInfo { UnusualAutostarts = many }).Facts[^1].Value);
    }

    // ---------------- remote control ----------------

    private static List<RemoteToolPresence> Remote(string[] files, string[] programs, SignatureInfo signature) =>
        ProtectionProbe.RemoteTools(CatalogData.Current.RemoteTools, files.Select(f => new ProtectionProbe.SeenFile(f, true)), programs, _ => signature);

    [Fact]
    public void ARemoteToolNeedsItsMakersSignatureOrIsNotConfirmed()
    {
        SignatureInfo By(string? publisher) => new(publisher is null ? SignatureStatus.Unsigned : SignatureStatus.Signed, publisher, false);
        string[] anydesk = [@"C:\Users\Anna\Downloads\AnyDesk.exe"];
        Assert.Equal(("anydesk", true, true), Assert.Single(Remote(anydesk, [], By("AnyDesk Software GmbH"))) is var a ? (a.Id, a.Confirmed, a.StartsWithWindows == true) : default);
        Assert.False(Assert.Single(Remote(anydesk, [], By(null))).Confirmed);
        // Another maker's program with that file name is another program.
        Assert.Empty(Remote(anydesk, [], By("Somebody Else Inc.")));
        Assert.Null(Assert.Single(Remote([], ["TeamViewer"], By(null))).StartsWithWindows);
        Assert.Empty(Remote([@"C:\Windows\System32\svchost.exe"], ["TightVNC", "Steam"], By(null)));
    }

    /// <summary>The makers of these programs also make others, without remote control of this PC, that share a file or a name.</summary>
    [Fact]
    public void AnotherProgramOfTheSameMakerIsNoRemoteTool()
    {
        var goTo = new SignatureInfo(SignatureStatus.Signed, "LogMeIn, Inc.", false);
        // Hamachi, a VPN for games on the local network, comes with LogMeIn's error reporter.
        Assert.Empty(Remote([@"C:\Program Files (x86)\LogMeIn Hamachi\x64\LMIGuardianSvc.exe", @"C:\Program Files (x86)\LogMeIn Hamachi\x64\hamachi-2.exe"], ["LogMeIn Hamachi"], goTo));
        // LogMeIn Client controls other PCs from this one.
        Assert.Empty(Remote([], ["LogMeIn Client"], goTo));
        Assert.Equal("logmein", Assert.Single(Remote([@"C:\Program Files (x86)\LogMeIn\x64\LogMeIn.exe"], [], goTo)).Id);
        Assert.Equal("logmein", Assert.Single(Remote([], ["LogMeIn"], goTo)).Id);
    }

    /// <summary>A program signed by somebody else is dropped, so every spelling the cited pages show has to be known.</summary>
    [Theory]
    [InlineData("tightvnc", @"C:\Program Files\TightVNC\tvnserver.exe", "GlavSoft LLC.")] // 2.7.10
    [InlineData("tightvnc", @"C:\Program Files\TightVNC\tvnserver.exe", "GlavSoft OOO")] // 2.8.85
    [InlineData("nomachine", @"C:\Program Files\NoMachine\bin\nxservice64.exe", "NoMachine S.\u00E0 r.l")]
    [InlineData("nomachine", @"C:\Program Files\NoMachine\bin\nxservice64.exe", "NoMachine S.a.r.l.")]
    public void ASignerIsKnownInEverySpelling(string id, string file, string signer)
    {
        var tool = Assert.Single(Remote([file], [], new SignatureInfo(SignatureStatus.Signed, signer, false)));
        Assert.Equal((id, true, true), (tool.Id, tool.Confirmed, tool.StartsWithWindows == true));
    }

    [Fact]
    public void EveryRemoteToolIsItsOwnNote()
    {
        var results = Results(new RemoteToolsCheck(), Pc(new ProtectionInfo { RemoteTools = [new("anydesk", "AnyDesk", true, true), new("rustdesk", "RustDesk", false, null)] }));
        Assert.Equal(["P.remoteTools#anydesk", "P.remoteTools#rustdesk"], results.Select(r => r.Key));
        Assert.All(results, r => Assert.Equal(FindingStatus.Info, r.Status));
        // Ignoring one leaves the other: the next one can be the caller's.
        Assert.Single(IgnoredResults.Without(results, [IgnoredResults.Key(results[0])]));
        Assert.Contains("Only the file name fits", DocStore.RenderFinding(DocStore.Get(RemoteToolsCheck.Id, "en")!, results[1], Labels.Current), StringComparison.Ordinal);
    }

    [Fact]
    public void TheListOfRemoteToolsIsUsable()
    {
        var tools = CatalogData.Current.RemoteTools.Entries;
        Assert.Equal(tools.Count, tools.Select(t => t.Id).Distinct().Count());
        foreach (var t in tools)
        {
            Assert.True(t.Sources.Count > 0 && t.Sources.All(s => s.StartsWith("https://", StringComparison.Ordinal)), t.Id);
            Assert.False(t.IsFile("explorer.exe") || t.IsProgram("Steam") || t.IsPublisher("Microsoft Corporation"), t.Id);
            Assert.True(t.Program is null || t.Program.StartsWith('^'), t.Id);
        }
        Assert.True(tools.Single(t => t.Id == "anydesk").IsFile("AnyDesk-1a2b.exe"));
    }

    // ---------------- the quick rescan ----------------

    /// <summary>
    /// What was solved in Windows Security, in Windows Update or on another page of this app is read again: with the last
    /// result the problem stayed listed until a full scan.
    /// </summary>
    [Theory]
    [InlineData(StaleParts.Current, "")]
    [InlineData(StaleParts.Current | StaleParts.Programs, "defender, remote tools")]
    [InlineData(StaleParts.Outside, "defender, updates, drive copies, remote tools")]
    public void AQuickRescanReadsWhatCanHaveChanged(StaleParts stale, string more)
    {
        var last = new ProtectionInfo
        {
            Defender = new DefenderInfo(true, true, [@"C:\"], [], []), Updates = Updates(10, 20), RemoteTools = [new("anydesk", "AnyDesk", true, true)],
            Rescue = new RescueInfo(true, false, [Today]),
        };
        // Security Center, the ways back (this app turns System Protection on) and the autostart entries: every time.
        List<string> expected = ["security center", "recovery", "unusual autostart", .. more.Split(", ", StringSplitOptions.RemoveEmptyEntries)];
        var parts = new NothingRead();
        var now = ProtectionProbe.Start(CatalogData.Current, () => null, () => true, last, parts, stale)();
        Assert.Equal(expected.Order(StringComparer.Ordinal), parts.Asked.Order(StringComparer.Ordinal));
        // What was not asked for is the last result.
        Assert.Equal(expected.Contains("defender") ? null : last.Defender, now.Defender);
        Assert.Equal(expected.Contains("updates") ? null : last.Updates, now.Updates);
        Assert.Equal(expected.Contains("remote tools") ? null : last.RemoteTools, now.RemoteTools);

        var full = new NothingRead();
        ProtectionProbe.Start(CatalogData.Current, () => null, () => true, null, full);
        Assert.Equal(7, full.Asked.Count);
    }

    /// <summary>Notes the parts asked for and reads none of them.</summary>
    private sealed class NothingRead : IPartRunner
    {
        public List<string> Asked { get; } = [];

        public Func<T?> Run<T>(string part, Func<T?> read) where T : class
        {
            Asked.Add(part);
            return () => null;
        }
    }

    // ---------------- this PC ----------------

    /// <summary>Reads this PC (nothing is written) and prints what the group says about it.</summary>
    [Fact]
    [Trait("Category", "Hardware")]
    public void ReadsThisPc()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var elevation = ElevationInfo.Read();
        var info = Read(null);
        output.WriteLine($"{watch.ElapsedMilliseconds} ms in all");
        foreach (var f in All.SelectMany(c => c.Evaluate(Pc(info), CatalogData.Current)))
        {
            output.WriteLine($"{f.Status} {f.Key} {f.Subject} {f.Variant}");
            foreach (var fact in f.Facts) output.WriteLine($"    {fact.LabelKey}: {fact.Value}");
        }
        Assert.NotNull(info.Updates);
        Assert.NotNull(info.UnusualAutostarts);
        Assert.NotNull(info.RemoteTools);

        // What the quick rescans read again costs, with the signatures and connections of the first read still known.
        var solved = info with { Defender = new DefenderInfo(true, true, [@"C:\"], [], []) };
        foreach (var stale in new[] { StaleParts.Current, StaleParts.Current | StaleParts.Programs, StaleParts.Outside | StaleParts.Programs })
        {
            output.WriteLine($"--- {stale}");
            watch.Restart();
            var again = Read(solved, stale);
            output.WriteLine($"{watch.ElapsedMilliseconds} ms in all");
            Assert.Equal(stale == StaleParts.Current, again.Defender == solved.Defender);
        }

        ProtectionInfo Read(ProtectionInfo? last, StaleParts stale = StaleParts.None) => ProtectionProbe.Start(CatalogData.Current,
            () => elevation.SessionUserSid ?? elevation.ProcessUserSid, () => elevation.IsElevated, last, new Timed(output), stale)();
    }

    private sealed class Timed(ITestOutputHelper output) : IPartRunner
    {
        public Func<T?> Run<T>(string part, Func<T?> read) where T : class
        {
            var running = Task.Run(() =>
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var result = read();
                output.WriteLine($"{part}: {watch.ElapsedMilliseconds} ms");
                return result;
            });
            return () => running.Result;
        }
    }
}
