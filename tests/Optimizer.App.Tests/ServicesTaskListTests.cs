using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;

namespace Optimizer.App.Tests;

/// <summary>
/// The Scheduled tasks tab of Services &amp; tasks: with Show Windows tasks off a task is hidden only when everything it
/// runs is Windows' own, as the Startup page lists each program of a task on its own. The tasks are fakes and the
/// signatures come from a fake verifier (a file under C:\Windows is Microsoft's); nothing is read from this PC.
/// </summary>
public sealed class ServicesTaskListTests : IDisposable
{
    private static readonly SignatureInfo Microsoft = new(SignatureStatus.Signed, "Microsoft Windows", Catalog: true, MicrosoftRoot: true);
    private static readonly SignatureInfo Unsigned = new(SignatureStatus.Unsigned, null, Catalog: false);

    private const string Taskkill = @"C:\Windows\System32\taskkill.exe";
    private const string Planted = @"C:\Users\Public\x.exe";

    private static SignatureInfo Verify(string? file) => file?.StartsWith(@"C:\Windows\", StringComparison.OrdinalIgnoreCase) == true ? Microsoft : Unsigned;

    private readonly AppFixture _fx = new();

    public void Dispose() => _fx.Dispose();

    [Fact]
    public async Task ASecondProgramCannotHideBehindASignedFirstOne()
    {
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Updater", true, "Vendor", Taskkill, "/im foo.exe", false, false, null, [(Planted, null)]));
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Cleanup", true, "Vendor", Taskkill, "/im bar.exe", false, false, null));

        var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner) { ReadServices = () => [], VerifySignature = Verify };
        await page.EnsureLoadedAsync();

        // Only Windows' own program: in the group of Windows and Microsoft, closed at first. A second program of its own: among
        // those of others, with what needs a look.
        var row = Assert.Single(page.TaskTable.Rows.OfType<StartLine>());
        Assert.Equal("Updater", row.Name);
        Assert.Equal((Planted, $"\"{Planted}\""), (row.Entry!.Entry.ImagePath, row.Entry.Command));
        Assert.False(row.Row.IsWindows);
        Assert.Equal(Loc.Instance["Startup_TagUnsigned"], row.AttentionText);
        Assert.Equal((Loc.Instance["Startup_TagUnsigned"], Loc.Instance["Startup_TagUnsignedTip"]), (row.Entry.AttentionTags[0].Text, row.Entry.AttentionTags[0].Tip));
        // The location is the task's path, so Copy location copies it.
        Assert.Equal(@"\Updater", row.Row.Location);

        page.TaskTable.GroupCommand.Execute(page.TaskTable.Rows.OfType<StartGroup>().Last());
        Assert.Equal(["Updater", "Cleanup"], page.TaskTable.Names());
        // The search finds a task by its other programs too, and the details name them.
        page.TaskTable.Search = "taskkill";
        Assert.Equal(["Cleanup", "Updater"], page.TaskTable.Names());
        Assert.Contains(row.Row.Facts, f => f.Head == Loc.Instance["Start_FactAlsoRuns"] && f.Text.Contains("foo.exe", StringComparison.Ordinal));
    }

    /// <summary>A lookup takes 15 seconds a file: its answers stay when the list is read again, and go with the file they were about.</summary>
    [Fact]
    public async Task WhatVirusTotalSaidStaysInANewList()
    {
        var folder = Optimizer.Core.Tests.TestFolders.Create("virustotal");
        try
        {
            var file = System.IO.Path.Combine(folder, "vendor.exe");
            System.IO.File.WriteAllText(file, "one");
            _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Vendor Task", true, "Vendor", file, null, false, false, null));
            _fx.Host.VirusTotalKey = "key";
            var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner)
            {
                ReadServices = () => [new ServiceRow("VendorUpdater", "Vendor Updater", null, ServiceStart.Automatic, true, null, file, null)], VerifySignature = Verify,
            };
            page.VirusTotal.LookUpFile = (_, _) => Task.FromResult<VirusTotalResult?>(new VirusTotalResult("00", VirusTotalVerdict.Malicious, 3, 0, 70));
            await page.EnsureLoadedAsync();
            await page.ServiceTable.LookUpAllCommand.ExecuteAsync(null);
            (string?, string?, bool, bool) Shown() => (page.ServiceTable.Named("Vendor Updater").VirusTotal, page.TaskTable.Named("Vendor Task").VirusTotal, page.ServiceTable.HasVirusTotal, page.TaskTable.HasVirusTotal);
            var said = Shown();
            Assert.EndsWith("(3/70)", said.Item1);
            Assert.EndsWith("(3/70)", said.Item2);

            await page.ReloadAsync();
            Assert.Equal(said, Shown());
            // The switch for risky changes in Settings, and a signature that was checked again, build the rows anew too.
            _fx.Host.ExpertMode = true;
            Assert.Equal(said, Shown());

            System.IO.File.WriteAllText(file, "another version");
            await page.ReloadAsync();
            Assert.Equal((null, null, false, false), Shown());
        }
        finally
        {
            Optimizer.Core.Tests.TestFolders.Delete(folder);
        }
    }

    /// <summary>Windows' own services and tasks stand in a closed group: a search goes through them as well.</summary>
    [Fact]
    public async Task ASearchFindsWindowsOwnServicesAndTasks()
    {
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Microsoft\Windows\Defrag\ScheduledDefrag", true, "Microsoft", Taskkill, null, false, false, null));
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Defrag of a vendor", true, "Vendor", Planted, null, false, false, null));
        var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner)
        {
            ReadServices = () =>
            [
                new ServiceRow("RpcSs", "Remote Procedure Call (RPC)", null, ServiceStart.Automatic, true, null, @"C:\Windows\System32\rpcss.dll", null) { Signature = Microsoft },
                new ServiceRow("VendorUpdater", "Vendor Updater", null, ServiceStart.Automatic, true, null, Planted, null) { Signature = Unsigned },
            ],
            VerifySignature = Verify,
        };
        await page.EnsureLoadedAsync();
        Assert.Equal([$"[{Loc.Instance["Start_GroupOthers"]}]", "Vendor Updater", $"[{Loc.Instance["Start_GroupMicrosoft"]}]"], page.ServiceTable.Listed());

        page.ServiceTable.Search = "remote procedure";
        Assert.Equal(["Remote Procedure Call (RPC)"], page.ServiceTable.Listed());
        page.TaskTable.Search = "defrag";
        Assert.Equal(["Defrag of a vendor", "ScheduledDefrag"], page.TaskTable.Listed());
    }

    /// <summary>
    /// Windows' own tasks have a switch in Expert mode, except the protected ones, and the rows follow when Expert mode is
    /// turned on or off in Settings.
    /// </summary>
    [Fact]
    public async Task WindowsTasksAreSwitchedInExpertMode()
    {
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Microsoft\Windows\Defrag\ScheduledDefrag", true, "Microsoft", Taskkill, null, false, false, null));
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Microsoft\Windows\Maps\MapsToastTask", true, "Microsoft", Taskkill, null, false, false, null));
        _fx.Host.ExpertMode = false;
        var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner) { ReadServices = () => [], VerifySignature = Verify };
        await page.EnsureLoadedAsync();
        StartLine maps = page.TaskTable.Named("MapsToastTask"), defrag = page.TaskTable.Named("ScheduledDefrag");
        Assert.Null(maps.Switch);
        Assert.Null(defrag.Switch);
        Assert.Equal(Loc.Instance["Startup_NeedsExpertTip"], maps.LockReason);
        var why = defrag.LockReason;
        Assert.NotEqual(Loc.Instance["Startup_NeedsExpertTip"], why);
        _fx.Host.ExpertMode = true;
        Assert.Equal((true, true, null, why), (maps.Switch is not null, defrag.Switch is null, maps.LockReason, defrag.LockReason));
        _fx.Host.ExpertMode = false;
    }

    /// <summary>The first action that needs a look decides; when none does, the first one (its file and its command).</summary>
    [Fact]
    public void TheActionThatNeedsALookDecides()
    {
        var task = new ScheduledTaskInfo(@"\Vendor\Two", true, "Vendor", null, null, true, false, null);
        static StartupScanner.TaskAction Action(string file, string suffix) => new($"\"{file}\"", file, suffix);

        var check = ServicesViewModel.CheckTask(task, [Action(Taskkill, ""), Action(Planted, "#2")], Verify);
        Assert.Equal((Planted, SignatureStatus.Unsigned), (check.Image, check.Signature.Status));
        check = ServicesViewModel.CheckTask(task, [Action(Taskkill, ""), Action(@"C:\Windows\System32\notepad.exe", "#2")], Verify);
        Assert.Equal((Taskkill, $"\"{Taskkill}\""), (check.Image, check.Command));
        // A script host is never Windows' own, whoever signed it.
        const string ps = @"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe";
        check = ServicesViewModel.CheckTask(task, [Action(Taskkill, ""), new StartupScanner.TaskAction($"{ps} -enc SQBFAFgA", ps, "#2")], Verify);
        Assert.Equal((ps, true), (check.Image, check.RunsScriptHost));
        // A COM handler the user's own registration replaces needs a look, even with a DLL Microsoft signed.
        const string dll = @"C:\Windows\System32\shell32.dll";
        check = ServicesViewModel.CheckTask(task, [Action(Taskkill, ""), new StartupScanner.TaskAction(dll, dll, "#com", UserOwnClass: true)], Verify);
        Assert.Equal((dll, true), (check.Image, check.UserOwnClass));
    }

    /// <summary>
    /// One of Windows' own tasks whose COM handler the signed-in user's own registration replaces (no administrator rights
    /// needed): among the tasks of others, marked Unusual, with the user's DLL. The same task on the machine's class stays in
    /// the group of Windows.
    /// </summary>
    [Fact]
    public async Task AWindowsTaskWhoseHandlerTheUserReplacedIsListed()
    {
        const string replaced = "{0358B920-0AC7-461F-98F4-58E32CD89148}", plain = "{0358B920-0AC7-461F-98F4-58E32CD8914A}";
        foreach (var id in new[] { replaced, plain })
            RegistryValue.Write(_fx.Pc.Registry, Hive.Machine, $@"SOFTWARE\Classes\CLSID\{id}\InprocServer32", "", "string", @"C:\Windows\System32\wininet.dll");
        RegistryValue.Write(_fx.Pc.Registry, Hive.User, $@"Software\Classes\CLSID\{replaced}\InprocServer32", "", "string", Planted);
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Microsoft\Windows\Wininet\CacheTask", true, "Microsoft", null, null, true, false, null, ComHandler: replaced));
        _fx.Pc.Tasks.Listed.Add(new ScheduledTaskInfo(@"\Microsoft\Windows\Wininet\Other", true, "Microsoft", null, null, true, false, null, ComHandler: plain));

        var page = new ServicesViewModel(_fx.Host, _fx.Services, _fx.Runner) { ReadServices = () => [], VerifySignature = Verify };
        await page.EnsureLoadedAsync();

        var row = Assert.Single(page.TaskTable.Lines, l => !l.Row.IsWindows);
        Assert.Equal(("CacheTask", @"\Microsoft\Windows\Wininet", Planted), (row.Name, row.Place, row.Entry!.Entry.ImagePath));
        Assert.Contains(Loc.Instance["Startup_TagUnusual"], row.AttentionText, StringComparison.Ordinal);
    }
}
