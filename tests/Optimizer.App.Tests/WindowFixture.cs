using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Hardware;
using Optimizer.Core.Media;
using Optimizer.Core.Tweaks;
using Optimizer.Core.Updates;

namespace Optimizer.App.Tests;

/// <summary>
/// The window's view model on fakes: the services of <see cref="AppFixture"/>, a <see cref="FakeScanSource"/> that detects
/// the chosen tweaks through the engine on the fake PC, and a <see cref="WindowSystem"/> whose every member stays in memory.
/// Nothing on this PC is read, started or changed, and no window opens. Use it in <see cref="SingleThread.Run"/> (the view
/// model lives on one thread, as with the dispatcher) and in the change gate collection.
/// </summary>
internal sealed class WindowFixture : IDisposable
{
    /// <param name="tweaks">The catalog tweaks this PC has; only they are detected, listed and recommended.</param>
    public WindowFixture(params string[] tweaks) : this(system => system, tweaks)
    {
    }

    /// <param name="change">Replaces members of the fake system, for a test about one of them.</param>
    /// <param name="tweaks">The catalog tweaks this PC has.</param>
    public WindowFixture(Func<WindowSystem, WindowSystem> change, params string[] tweaks) : this(change, SecondStart(), tweaks)
    {
    }

    /// <param name="settings">What this start finds, for a test about a first start or an update.</param>
    public WindowFixture(Func<WindowSystem, WindowSystem> change, AppSettings settings, params string[] tweaks)
    {
        Settings = settings;
        var known = tweaks.Select(id => TweakCatalog.Current.Get(id) ?? throw new ArgumentException($"no tweak {id}")).ToList();
        Scan.Detect = facts => App.Services.Engine.DetectAll(known, facts);
        Scan.BaseFacts.Set("anticheat.strict", false);
        Scan.TakenBack = () => Optimizer.Core.History.TakenBack.Of(App.Services.History.ReadActions(), App.Services.History.Account);
        Vm = new MainViewModel(Settings, App.Services, App.Dialogs, change(new WindowSystem
        {
            Scan = Scan,
            Install = new InstallFacts(null, isPublishedExe: false, elevated: true, () => null, App.Services.Elevation),
            Setup = new SetupChecks(@"C:\Nowhere\Tunero.exe", _ => false, () => null, _ => false, _ => { }),
            InstallSteps = _ => new InstallService.Steps(() => throw new NotSupportedException(), _ => { }, _ => { }),
            CheckRelease = () => Task.FromResult(new ReleaseCheckResult(ReleaseCheckStatus.NoRelease)),
            Update = new UpdateSteps { Download = (_, _) => throw new NotSupportedException() },
            Launch = new Launch
            {
                Start = _ => throw new NotSupportedException(),
                OpenAsUser = (link, _, _) =>
                {
                    Links.Add(link);
                    return true;
                },
            },
            FindProgram = program => Programs.GetValueOrDefault(program),
            OtherCopyRuns = () => false,
            PawnIoInstalled = () => false,
            MediaCatalog = new NoCatalog(),
            MediaBuild = (_, _, _) => throw new NotSupportedException(),
            Media = _ => new InstallMediaSystem(),
            CleanMediaLeftovers = _ => Task.CompletedTask,
            CopyText = text =>
            {
                Copied.Add(text);
                return true;
            },
            CopyPicture = picture =>
            {
                CopiedPictures.Add(picture);
                return true;
            },
            LastBenchmark = () => Benchmark,
            OlderLogs = () => [],
            OpenRegistryKey = (hive, path) =>
            {
                RegistryKeys.Add($"{hive} {path}");
                return true;
            },
            Say = text => Said.Add(text ?? ""),
            Now = () => Now,
            SignedInAt = () => SignedInAt,
            Restart = () => Restarts++,
            SignOut = () => SignOuts++,
        }));
    }

    public AppFixture App { get; } = new();
    public FakeScanSource Scan { get; } = new();

    public AppSettings Settings { get; }

    /// <summary>A second start on this Windows version: nothing about the first one is shown.</summary>
    private static AppSettings SecondStart() => new() { Profile = "gaming", LastSeenWindowsVersion = "26300.1000", IntroSeen = true, MovedPagesSeen = true };

    public MainViewModel Vm { get; }

    /// <summary>What screen readers were told, in order.</summary>
    public List<string> Said { get; } = [];

    public List<string> Links { get; } = [];

    public List<System.Windows.Media.Imaging.BitmapSource> CopiedPictures { get; } = [];

    /// <summary>The benchmark of the game measured last.</summary>
    public Optimizer.Core.Measure.SavedBenchmark? Benchmark { get; set; }

    /// <summary>How often the window restarted the PC.</summary>
    public int Restarts { get; private set; }
    public int SignOuts { get; private set; }

    public List<string> RegistryKeys { get; } = [];

    /// <summary>What was put on the clipboard, in order.</summary>
    public List<string> Copied { get; } = [];

    /// <summary>The makers' programs this PC has.</summary>
    public Dictionary<Optimizer.Core.Findings.GuideProgram, ProgramStart> Programs { get; } = [];

    /// <summary>The window's clock.</summary>
    public DateTime Now { get; set; } = new(2026, 12, 23, 18, 0, 0);

    /// <summary>When the account signed in; null: Windows does not say.</summary>
    public DateTimeOffset? SignedInAt { get; set; }

    /// <summary>Waits until the scans asked for so far are over and what follows them has run.</summary>
    public async Task Settled()
    {
        await SingleThread.Until(() => !ChangeGate.Instance.Busy && Vm.ScanInProgress.IsCompleted, "the change and its rescan");
        await Task.Delay(1);
    }

    public void Dispose()
    {
        Vm.Release();
        App.Dispose();
    }

    private sealed class NoCatalog : IMediaCatalogSource
    {
        public Task<IReadOnlyList<EsdFile>> LoadAsync(string arch, IProgress<string>? p, CancellationToken ct) => throw new NotSupportedException();
    }
}

/// <summary>The rows of "To do" by what they are about.</summary>
internal static class TodoRows
{
    /// <summary>The results the user acts on, as far as the list shows them.</summary>
    public static IReadOnlyList<FindingItemViewModel> Steps(this MainViewModel vm) => [.. vm.Todos.Where(r => r.Kind == TodoKind.OwnStep).Select(r => r.Result!)];

    /// <summary>The row for what Tunero can improve; null when there is nothing.</summary>
    public static TodoRow? SettingsRow(this MainViewModel vm) => vm.Todos.SingleOrDefault(r => r.IsSettings);
}
