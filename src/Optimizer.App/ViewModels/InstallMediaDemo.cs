using System.IO;
using Optimizer.Core.Media;

namespace Optimizer.App.ViewModels;

/// <summary>
/// The install media page's developer switch --media-demo: a trimmed copy of Microsoft's catalog (embedded, read once)
/// and a build that only reports its stages. Nothing goes to the network, runs DISM or writes a file.
/// </summary>
internal static class InstallMediaDemo
{
    public sealed class Catalog : IMediaCatalogSource
    {
        public async Task<IReadOnlyList<EsdFile>> LoadAsync(string arch, IProgress<string>? p, CancellationToken ct)
        {
            foreach (var step in new[] { "search", "cab", "unpack" })
            {
                p?.Report(step);
                await Task.Delay(100, ct);
            }
            using var stream = typeof(InstallMediaDemo).Assembly.GetManifestResourceStream("MediaDemo.products.xml")
                               ?? throw new FileNotFoundException("MediaDemo.products.xml");
            using var reader = new StreamReader(stream);
            return MediaCatalog.ParseProducts(await reader.ReadToEndAsync(ct));
        }
    }

    /// <summary>Sample minutes per stage for the stage list of a finished sample build.</summary>
    public static readonly IReadOnlyDictionary<MediaStage, int> Minutes = new Dictionary<MediaStage, int>
    {
        [MediaStage.Download] = 21, [MediaStage.Check] = 1, [MediaStage.Unpack] = 12, [MediaStage.Apps] = 3,
        [MediaStage.Settings] = 1, [MediaStage.Shrink] = 2, [MediaStage.Compress] = 9, [MediaStage.Files] = 1, [MediaStage.Iso] = 4,
        [MediaStage.Verify] = 1,
    };

    /// <summary>
    /// The first run fails in Unpack with a sample DISM error, every later one succeeds. With <see cref="Freeze"/> the run
    /// stops in the middle of Apps (at half, on a sample package) and waits for Stop.
    /// </summary>
    public sealed class Build
    {
        private int _runs;

        public bool Freeze { get; init; }

        public Task<MediaBuildResult> RunAsync(MediaRequest request, IProgress<MediaProgress> progress, CancellationToken ct) =>
            RunAsync(request, progress, MediaStage.Download, ct);

        /// <summary>A resume of the sample saved build: the stages from Files on (the sample failure is in Unpack, so it always succeeds).</summary>
        public Task<MediaBuildResult> ResumeAsync(string folder, MediaRequest request, IProgress<MediaProgress> progress, CancellationToken ct) =>
            RunAsync(request, progress, MediaStage.Files, ct);

        private async Task<MediaBuildResult> RunAsync(MediaRequest request, IProgress<MediaProgress> progress, MediaStage from, CancellationToken ct)
        {
            var fail = _runs++ == 0 && !Freeze;
            // The stages a real build of this request begins, so the page's list turns every row (an own ISO has no download).
            foreach (var stage in MediaBuild.PlannedStages(request).Where(s => s >= from))
            {
                progress.Report(new MediaProgress(stage, null, null));
                if (Freeze && stage == MediaStage.Apps)
                {
                    progress.Report(new MediaProgress(stage, 50, "Microsoft.BingNews"));
                    await Task.Delay(Timeout.Infinite, ct);
                }
                for (var percent = 0; percent <= 100; percent += 25)
                {
                    if (!Freeze) await Task.Delay(150, ct);
                    progress.Report(new MediaProgress(stage, percent, stage == MediaStage.Unpack ? "install.wim" : null));
                    if (fail && stage == MediaStage.Unpack && percent == 50) throw Failure();
                }
            }
            progress.Report(new MediaProgress(MediaStage.Cleanup, null, null));
            await Task.Delay(300, ct);
            return Result(request.OutputIso);
        }
    }

    /// <summary>A sample result: a size and a SHA-256 that belong to no file (the demo writes none).</summary>
    public static MediaBuildResult Result(string iso) =>
        new(iso, 5_712_000_000, "5E3A9B1C7D2F4086A1B3C5D7E9F0123456789ABCDEF0123456789ABCDEF01234")
        {
            LogPath = Path.Combine(Optimizer.Core.Platform.DataPaths.Logs, "media-demo.log"),
        };

    /// <summary>A German 26H2 ISO with Home, Pro and Education (what the page shows for an own ISO).</summary>
    /// <param name="adds">The ISO also adds files to Windows, a script among them.</param>
    public static IsoInfo Iso(bool adds = false)
    {
        static WimImageInfo Image(int index, string edition, string name) =>
            new(index, name, edition, "x64", "10.0.26300.9711", 26300, "de-DE", ["de-DE"]);
        return new IsoInfo("install.wim", [Image(1, "Core", "Windows 11 Home"), Image(2, "Professional", "Windows 11 Pro"), Image(3, "Education", "Windows 11 Education")], HasBootWim: true)
        {
            Additions = adds
                ?
                [
                    new(@"sources\$OEM$\$$\Setup\Scripts\SetupComplete.cmd", true), new(@"sources\$OEM$\$1\Tools\debloat.ps1", true),
                    new(@"sources\$OEM$\$1\Drivers\Lan\e2f.inf", false), new(@"sources\$OEM$\$1\Drivers\Lan\e2f.sys", false), new(@"sources\$OEM$\$$\Web\Wallpaper\oem.jpg", false),
                ]
                : [],
        };
    }

    /// <summary>
    /// The apps of the sample ISO's images: what the 26300 Pro image held (PCO-Test, 2026-10-21), without frameworks, as
    /// full package names.
    /// </summary>
    public static IReadOnlyList<string> IsoApps() =>
    [
        .. new[]
        {
            "Clipchamp.Clipchamp", "MSTeams", "Microsoft.BingNews", "Microsoft.BingSearch", "Microsoft.BingWeather", "Microsoft.GamingApp", "Microsoft.GetHelp",
            "Microsoft.MicrosoftOfficeHub", "Microsoft.MicrosoftSolitaireCollection", "Microsoft.MicrosoftStickyNotes", "Microsoft.OutlookForWindows",
            "Microsoft.Paint", "Microsoft.PowerAutomateDesktop", "Microsoft.Todos", "Microsoft.Windows.DevHome", "Microsoft.Windows.Photos",
            "Microsoft.WindowsAlarms", "Microsoft.WindowsCalculator", "Microsoft.WindowsCamera", "Microsoft.WindowsFeedbackHub", "Microsoft.WindowsNotepad",
            "Microsoft.WindowsSoundRecorder", "Microsoft.WindowsStore", "Microsoft.Xbox.TCUI", "Microsoft.XboxGamingOverlay", "Microsoft.XboxIdentityProvider",
            "Microsoft.XboxSpeechToTextOverlay", "Microsoft.YourPhone", "Microsoft.ZuneMusic", "MicrosoftCorporationII.QuickAssist", "MicrosoftWindows.CrossDevice",
        }.Select(name => $"{name}_1.0.0.0_x64__8wekyb3d8bbwe"),
    ];

    /// <summary>A sample saved build: a stop after the Windows image was finished, with a size that belongs to no folder (the demo writes none).</summary>
    public static ResumableBuild Saved() =>
        new(@"C:\TuneroMedia.5e3a9b1c", new MediaCheckpoint(CheckpointKind.ImageReady, new string('0', 64), new string('0', 64), new string('0', 64), "26300",
            DateTimeOffset.Now.AddHours(-2)) { UiLanguage = "en-US" })
        {
            Bytes = 9_874_000_000,
        };

    /// <summary>A failure after the image was finished, which leaves the saved build: the drive filled up while the ISO was written.</summary>
    public static MediaBuildException IsoFailure() =>
        new(MediaStage.Iso, "Demo: the ISO could not be written.", key: MediaFailureKeys.NotEnoughSpace)
        {
            Left = MediaLeftover.SavedBuild,
            LogPath = Path.Combine(Optimizer.Core.Platform.DataPaths.Logs, "media-demo.log"),
        };

    /// <summary>What a DISM failure looks like on the page: stage, reason, DISM's code, the log, and that nothing is left.</summary>
    public static MediaBuildException Failure() =>
        new(MediaStage.Unpack, "Demo: DISM failed.", unchecked((int)0x800F081F), "Media_ImageCheckFailed")
        {
            Left = MediaLeftover.Deleted,
            LogPath = Path.Combine(Optimizer.Core.Platform.DataPaths.Logs, "media-demo.log"),
        };
}
