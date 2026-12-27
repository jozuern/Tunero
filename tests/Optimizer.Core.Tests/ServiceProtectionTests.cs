using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// Which of Windows' own services can be changed and how: the protected ones never and with a reason, the others in
/// Expert mode with every start type, and an undo that puts back the start type, the delayed flag and whether the
/// service ran. The services are fakes; nothing is read from this PC.
/// </summary>
public class ServiceProtectionTests
{
    private static readonly SignatureInfo Microsoft = new(SignatureStatus.Signed, "Microsoft Windows", true);
    private static readonly SignatureInfo Vendor = new(SignatureStatus.Signed, "Vendor Inc.", false);
    private static readonly Facts Pc = new Facts().Set("os.build", 26300).Set("elevated", true);
    private static readonly ApplyOptions Expert = new() { ContinueWithoutRestorePoint = true, ExpertMode = true };
    private static readonly ApplyOptions Plain = new() { ContinueWithoutRestorePoint = true };

    private static ProtectedServiceCatalog Protected => CatalogData.Current.ProtectedServices;

    private static ServiceRow Windows(string name, ServiceStart start = ServiceStart.Automatic, bool running = true) =>
        new(name, name, null, start, running, null, @"C:\Windows\System32\x.dll", CatalogData.Current.Services.Find(name)) { Signature = Microsoft };

    private static ServiceConfig Service(string name, params string[] needs) => new(name, ServiceStart.Automatic, 0x20, DependsOn: needs);

    private static ServiceRow Read(string name, IReadOnlyList<ServiceConfig> configs) =>
        new ServiceFacts(configs, [], Protected).AddTo(Windows(name));

    // ---------------- what is protected ----------------

    [Fact]
    public void AProtectedServiceOffersNothingAndSaysWhy()
    {
        foreach (var name in new[] { "RpcSs", "WinDefend", "wuauserv", "EventLog", "PlugPlay", "Dhcp", "Schedule" })
        {
            var row = Windows(name);
            Assert.Empty(row.Choices(allowRisky: true));
            Assert.Null(ServiceManager.Change(row, ServiceStart.Disabled));
            Assert.Null(ServiceManager.Change(row, ServiceStart.Manual));
            Assert.NotEmpty(row.Protection!.Text("en"));
            Assert.NotEqual(row.Protection.Text("en"), row.Protection.Text("de"));
        }
    }

    /// <summary>Windows answers "the parameter is incorrect" to a delayed start in a group with a fixed order (seen with the Print Spooler).</summary>
    [Fact]
    public void ADelayedStartIsOfferedOnlyWhereWindowsTakesOne()
    {
        ServiceConfig[] configs = [new("Spooler", ServiceStart.Automatic, 0x110) { StartsInOrder = true }, new("MapsBroker", ServiceStart.AutomaticDelayed, 0x20)];
        var spooler = Read("Spooler", configs);
        Assert.True(spooler.NoDelayedStart);
        Assert.Equal([ServiceStart.Automatic, ServiceStart.Manual, ServiceStart.Disabled], spooler.Choices(allowRisky: true));
        Assert.Null(ServiceManager.Change(spooler, ServiceStart.AutomaticDelayed));
        Assert.NotNull(ServiceManager.Change(spooler, ServiceStart.Disabled));
        Assert.Equal(ServiceManager.StartTypes, Read("MapsBroker", configs).Choices(allowRisky: true));
        // What is set now stays in the list.
        Assert.Equal(ServiceManager.StartTypes, (spooler with { Start = ServiceStart.AutomaticDelayed }).Choices(allowRisky: true));
    }

    [Fact]
    public void TheProtectedServicesAreCompleteEntries()
    {
        var groups = Protected.Groups;
        Assert.Equal(groups.Count, groups.Select(g => g.Id).Distinct(StringComparer.Ordinal).Count());
        var names = groups.SelectMany(g => g.Services).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (var g in groups.Append(Protected.Advised))
        {
            Assert.NotEmpty(g.Services);
            Assert.False(string.IsNullOrWhiteSpace(g.En) || string.IsNullOrWhiteSpace(g.De), g.Id);
            Assert.All(g.Sources, s => Assert.StartsWith("https://learn.microsoft.com/", s, StringComparison.Ordinal));
            Assert.NotEmpty(g.Sources);
        }
        // A note about a protected service would never be read, and what is advised is not protected.
        Assert.DoesNotContain(names, n => CatalogData.Current.Services.Find(n) is not null);
        Assert.Empty(names.Intersect(Protected.Advised.Services, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>What a protected service needs to start is protected with it, through every step, by what this PC has registered.</summary>
    [Fact]
    public void WhatAProtectedServiceNeedsIsProtectedToo()
    {
        ServiceConfig[] configs = [Service("Dhcp", "VpnFilter", "Afd"), Service("VpnFilter", "VpnCore") with { DisplayName = "VPN Filter" }, Service("VpnCore"), Service("Other", "Dhcp")];
        var protections = ServiceProtections.Of(configs, Protected);
        Assert.Equal("\"Dhcp\" needs this service, and that one is protected.", protections["VpnFilter"].Text("en"));
        Assert.Equal("„VPN Filter“ braucht diesen Dienst, und der ist geschützt.", protections["VpnCore"].Text("de"));
        // Needing a protected service protects nothing.
        Assert.False(protections.ContainsKey("Other"));

        // Another vendor's service too: without it the network does not start.
        var row = new ServiceFacts(configs, [], Protected)
            .AddTo(new ServiceRow("VpnFilter", "VPN Filter", null, ServiceStart.Automatic, true, null, @"C:\Program Files\Vpn\f.exe", null) { Signature = Vendor });
        Assert.Null(ServiceManager.Change(row, ServiceStart.Disabled));
    }

    [Fact]
    public void ServicesWindowsGuardsItselfAreProtected()
    {
        var protections = ServiceProtections.Of([Service("ThirdPartyAntivirus") with { LaunchProtected = 3 }, Service("Critical") with { ErrorControl = 3 }, Service("Usual"),
            new ServiceConfig("disk", ServiceStart.Boot, 0x1, ErrorControl: 3)], Protected);
        Assert.Equal("Windows does not let other programs change this service.", protections["ThirdPartyAntivirus"].Text("en"));
        Assert.Contains("restarts the PC", protections["Critical"].Text("en"), StringComparison.Ordinal);
        Assert.False(protections.ContainsKey("Usual"));
        Assert.False(protections.ContainsKey("disk"));
    }

    // ---------------- what can be chosen ----------------

    [Fact]
    public async Task AWindowsServiceNeedsExpertMode()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["RemoteRegistry"] = ServiceStart.Automatic;
        var row = Windows("RemoteRegistry");
        Assert.Empty(row.Choices(allowRisky: false));
        Assert.Equal([ServiceStart.Automatic, ServiceStart.AutomaticDelayed, ServiceStart.Manual, ServiceStart.Disabled], row.Choices(allowRisky: true));

        var off = ServiceManager.Change(row, ServiceStart.Disabled)!;
        Assert.Equal(Risk.Expert, off.Risk);
        var refused = await fx.Engine.ApplyAsync(off, Pc, Plain);
        Assert.Equal((ApplyOutcome.Blocked, "block.expertMode"), (refused.Outcome, refused.Blocks!.Single().ReasonKey));
        Assert.Equal(ServiceStart.Automatic, fx.Services.Start["RemoteRegistry"]);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(off, Pc, Expert)).Outcome);
        Assert.Equal(ServiceStart.Disabled, fx.Services.Start["RemoteRegistry"]);
    }

    /// <summary>One the catalog explains goes to Manual without Expert mode, as before; every other start type is a risky change.</summary>
    [Fact]
    public void AnExplainedWindowsServiceGoesToManualWithoutExpertMode()
    {
        var spooler = Windows("Spooler");
        Assert.Equal([ServiceStart.Manual], spooler.Choices(allowRisky: false));
        Assert.Equal(Risk.Moderate, ServiceManager.Change(spooler, ServiceStart.Manual)!.Risk);
        Assert.Equal(Risk.Expert, ServiceManager.Change(spooler, ServiceStart.Disabled)!.Risk);
        // A tweak of the catalog is the better way for these two.
        Assert.Empty(Windows("SysMain").Choices(allowRisky: false));
        Assert.Equal(Risk.Expert, ServiceManager.Change(Windows("SysMain"), ServiceStart.Manual)!.Risk);
        // Its file cannot be checked: still Windows' own by its name.
        Assert.Equal([ServiceStart.Manual], (spooler with { File = null, Signature = null }).Choices(allowRisky: false));
    }

    [Theory]
    [InlineData("Steam Client Service")]
    [InlineData("EasyAntiCheat")]
    [InlineData("AMD External Events Utility")]
    public void AnotherVendorsServiceTakesEveryStartType(string name)
    {
        var row = new ServiceRow(name, name, null, ServiceStart.Manual, false, null, @"C:\Program Files\Vendor\x.exe", CatalogData.Current.Services.Find(name)) { Signature = Vendor };
        Assert.Equal(4, row.Choices(allowRisky: false).Count);
        Assert.False(row.IsWindows);
        Assert.NotEmpty(row.Note!.Text("de"));
        // The note says what stops working, so the change is not called safe.
        Assert.Equal(Risk.Moderate, ServiceManager.Change(row, ServiceStart.Automatic)!.Risk);
    }

    // ---------------- who needs it ----------------

    [Fact]
    public void DependentsAreNamedRunningOnesFirst()
    {
        ServiceConfig[] configs =
        [
            Service("Http") with { Type = 0x1 },
            Service("Spooler", "Http") with { DisplayName = "Print Spooler" },
            new ServiceConfig("Fax", ServiceStart.Manual, 0x10, DependsOn: ["Spooler"]) { DisplayName = "Fax" },
            Service("Auto", "http") with { DisplayName = "Starts by itself" },
            new ServiceConfig("CDPUserSvc", ServiceStart.Automatic, 0x60, DependsOn: ["Http"]) { DisplayName = "Zz per user" },
            new ServiceConfig("CDPUserSvc_1a2b3", ServiceStart.Automatic, 0xe0, DependsOn: ["Http"]) { DisplayName = "Zz per user_1a2b3" },
        ];
        var running = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Spooler", "CDPUserSvc_1a2b3" };
        var dependents = new ServiceDependencies(configs, running.Contains).Of("HTTP");
        Assert.Equal(["Print Spooler", "Zz per user", "Starts by itself", "Fax"], dependents.Select(d => d.DisplayName));
        Assert.Equal([true, true, false, false], dependents.Select(d => d.Running));
        Assert.Equal("What does not work without it: Print Spooler, Zz per user, Starts by itself, Fax.", ServiceDependencies.Text(dependents, "en"));
        Assert.Equal("Was ohne ihn nicht funktioniert: Print Spooler, Zz per user und 2 weitere.", ServiceDependencies.Text(dependents, "de", shown: 2));
        Assert.Null(ServiceDependencies.Text([], "en"));
        Assert.Equal(4, new ServiceFacts(configs, running, Protected).AddTo(Windows("Http")).Dependents.Count);
    }

    [Fact]
    public void OnlyTurningAServiceOffWarnsAboutWhatNeedsIt()
    {
        using var fx = new EngineFixture();
        fx.Services.Registered.AddRange([Service("TermService"), Service("UmRdpService", "TermService") with { DisplayName = "Port redirector" }]);
        var warnings = ServiceManager.Warnings(new ServiceAction { Name = "TermService", StartType = ServiceStart.Disabled }, fx.Services, "en");
        Assert.Equal(["What does not work without it: Port redirector.", Protected.Advised.En], warnings);
        // On Manual, Windows starts it when the other one needs it.
        Assert.Empty(ServiceManager.Warnings(new ServiceAction { Name = "TermService", StartType = ServiceStart.Manual }, fx.Services, "en"));
    }

    // ---------------- per-user services ----------------

    /// <summary>
    /// Windows makes an instance with another name at each sign-in from the template: the row has the name without that
    /// number, and the change goes to the template, where nothing runs that could be stopped.
    /// </summary>
    [Fact]
    public void APerUserServiceIsChangedInItsTemplate()
    {
        ServiceConfig[] configs = [new("cbdhsvc", ServiceStart.AutomaticDelayed, 0x60, HasStartTrigger: true), new("cbdhsvc_133537", ServiceStart.AutomaticDelayed, 0xe0)];
        var row = new ServiceFacts(configs, [], Protected).AddTo(Windows("cbdhsvc_133537", ServiceStart.AutomaticDelayed) with { DisplayName = "Clipboard User Service_133537" });
        Assert.Equal(("Clipboard User Service", true, true), (row.DisplayName, row.PerUser, row.HasStartTrigger));
        var change = ServiceManager.Change(row, ServiceStart.Disabled)!;
        var action = Assert.IsType<ServiceAction>(Assert.Single(change.Actions));
        Assert.Equal(("cbdhsvc", false, true), (action.Name, action.StopNow, change.SignOut));
        Assert.Equal(ServiceManager.ChangeId("cbdhsvc"), change.Id);
        // Changed: the instance keeps its start type until the next sign-in, and the row says what was chosen.
        var after = new ServiceFacts([configs[0] with { Start = ServiceStart.Disabled }, configs[1]], [], Protected).AddTo(Windows("cbdhsvc_133537", ServiceStart.AutomaticDelayed));
        Assert.Equal(ServiceStart.Disabled, after.Start);
        Assert.NotNull(ServiceManager.Change(after, ServiceStart.AutomaticDelayed));
        // A protected one is known by its template.
        Assert.NotNull(Read("WpnUserService_133537", [new("WpnUserService", ServiceStart.Automatic, 0x60), new("WpnUserService_133537", ServiceStart.Automatic, 0xe0)]).Protection);
    }

    // ---------------- undo ----------------

    /// <summary>The newest change goes back first: what needs the older one can only start once that is back too.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ServicesThatNeedEachOtherAllRunAgainAfterTheUndo(bool everything)
    {
        using var fx = new EngineFixture();
        fx.Services.Registered.AddRange([Service("TermService"), Service("UmRdpService", "TermService")]);
        foreach (var name in new[] { "TermService", "UmRdpService" }) (fx.Services.Start[name], fx.Services.Running[name]) = (ServiceStart.Manual, true);
        var session = new ChangeSession(fx.Engine, fx.RestorePoints, fx.ChangeLock);
        var off = new[] { "TermService", "UmRdpService" }.Select(n => ServiceManager.Change(Windows(n, ServiceStart.Manual), ServiceStart.Disabled)!).ToList();
        foreach (var t in off) Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Pc, Expert)).Outcome);
        Assert.Equal((false, false), (fx.Services.Running["TermService"], fx.Services.Running["UmRdpService"]));

        var undone = everything ? await session.UndoAllAsync() : await session.UndoSetAsync([off[1], off[0]]);
        Assert.Equal(0, undone.Failed);
        Assert.Equal((true, true), (fx.Services.Running["TermService"], fx.Services.Running["UmRdpService"]));
    }

    [Fact]
    public async Task UndoPutsBackTheStartTypeTheDelayedFlagAndTheRunningService()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["TermService"] = ServiceStart.Manual;
        fx.Services.Running["TermService"] = true;
        // Windows keeps the flag for a service on Manual (BITS), and setting Automatic clears it.
        fx.Services.Delayed["TermService"] = true;

        var off = ServiceManager.Change(Windows("TermService", ServiceStart.Manual), ServiceStart.Disabled)!;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(off, Pc, Expert)).Outcome);
        Assert.Equal((ServiceStart.Disabled, false), (fx.Services.Start["TermService"], fx.Services.Running["TermService"]));
        var on = ServiceManager.Change(Windows("TermService", ServiceStart.Disabled), ServiceStart.Automatic)!;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(on, Pc, Expert)).Outcome);
        Assert.False(fx.Services.Delayed["TermService"]);

        Assert.True(fx.Engine.Revert(fx.Engine.Resolve(on.Id)!).Success);
        Assert.Equal((ServiceStart.Manual, true, true), (fx.Services.Start["TermService"], fx.Services.Running["TermService"], fx.Services.Delayed["TermService"]));
        Assert.Null(fx.Store.Get(on.Id));
    }

    /// <summary>Set to Automatic, Windows started it at the next restart: undo stops it, since it did not run before.</summary>
    [Fact]
    public async Task UndoStopsWhatTheChangeMadeWindowsStart()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["TermService"] = ServiceStart.Disabled;
        fx.Services.Running["TermService"] = false;
        var on = ServiceManager.Change(Windows("TermService", ServiceStart.Disabled), ServiceStart.Automatic)!;
        await fx.Engine.ApplyAsync(on, Pc, Expert);
        // As in Windows' own list, the new start type starts nothing.
        Assert.False(fx.Services.Running["TermService"]);
        fx.Services.Running["TermService"] = true;
        Assert.True(fx.Engine.Revert(on).Success);
        Assert.Equal((ServiceStart.Disabled, false), (fx.Services.Start["TermService"], fx.Services.Running["TermService"]));
    }

    /// <summary>A service that does not stop (another one needs it) is off from the next restart on, and undo still puts the start type back.</summary>
    [Fact]
    public async Task AServiceThatDoesNotStopIsTurnedOffAllTheSame()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["TermService"] = ServiceStart.Automatic;
        fx.Services.Running["TermService"] = true;
        fx.Services.Stubborn.Add("TermService");
        var off = ServiceManager.Change(Windows("TermService"), ServiceStart.Disabled)!;
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(off, Pc, Expert)).Outcome);
        Assert.True(fx.Services.Running["TermService"]);
        fx.Services.Running["TermService"] = false;
        Assert.True(fx.Engine.Revert(off).Success);
        Assert.Equal(ServiceStart.Automatic, fx.Services.Start["TermService"]);
    }

    /// <summary>Backups of earlier versions say nothing about running or the flag: only the start type is put back.</summary>
    [Fact]
    public void AnOriginalWithoutTheRunningStateRestoresTheStartTypeOnly()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["Svc"] = ServiceStart.Disabled;
        fx.Services.Running["Svc"] = false;
        new ServiceAction { Name = "Svc", StartType = ServiceStart.Disabled }.Restore(fx.Context, new StoredValue(true, "service", "Automatic"));
        Assert.Equal((ServiceStart.Automatic, false), (fx.Services.Start["Svc"], fx.Services.Running["Svc"]));
    }

    // ---------------- refused by Windows ----------------

    [Fact]
    public async Task ARefusalOfWindowsIsSaidInTheWindowsLanguage()
    {
        using var fx = new EngineFixture();
        var refusing = new RefusingServices();
        var engine = new TweakEngine(fx.ContextWith(services: refusing), fx.Store, fx.RestorePoints, "test", 26300);
        var result = await engine.ApplyAsync(ServiceManager.Change(Windows("TermService"), ServiceStart.Disabled)!, Pc, Expert);
        Assert.Equal(ApplyOutcome.Failed, result.Outcome);
        Assert.Equal("Windows does not allow changes to this service.", result.Error);
        Assert.Equal("Windows lässt Änderungen an diesem Dienst nicht zu.", result.ErrorIn("de"));
    }

    // ---------------- this PC, read only ----------------

    [Fact]
    [Trait("Category", "Hardware")]
    public void TheServicesOfThisPcAreReadWithTheirFacts()
    {
        var services = new Platform.SystemServiceManager();
        var configs = services.Configs();
        Assert.Contains(configs, c => c.IsDriver);
        var dhcp = configs.Single(c => c.Name.Equals("Dhcp", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(dhcp.DependsOn!);

        var rows = ServiceManager.List(services, CatalogData.Current.Services);
        Assert.All(rows, r => Assert.False(r.DisplayName.StartsWith('@') || r.Description?.StartsWith('@') == true, $"{r.DisplayName}: {r.Description}"));
        var drivers = new Startup.StartupScanner(new Platform.SystemRegistryRoots(null), new Platform.SystemTaskScheduler(), null).ServicesAndDrivers().ToList();
        Assert.All(drivers, d => Assert.False(d.Name.StartsWith('@'), d.Name));
        Assert.All(rows.Where(r => Protected.Find(r.Name) is not null), r => Assert.Empty(r.Choices(allowRisky: true)));
        Assert.NotEmpty(rows.Single(r => r.Name.Equals("Http", StringComparison.OrdinalIgnoreCase) || r.Name.Equals("RpcSs", StringComparison.OrdinalIgnoreCase)).Dependents);
        // Per-user services lose the number of this sign-in in their name.
        Assert.All(rows.Where(r => r.PerUser), r => Assert.DoesNotMatch("_[0-9a-f]{4,}$", r.DisplayName));
        Assert.NotNull(services.IsRunning("RpcSs"));
        Assert.NotNull(services.IsDelayed("BITS"));
    }

    private sealed class RefusingServices : IServiceManager
    {
        public ServiceStart? GetStartType(string name) => ServiceStart.Automatic;
        public void SetStartType(string name, ServiceStart start) => throw new ChangeRefusedException(TargetText.Of("refused.service"));
    }
}
