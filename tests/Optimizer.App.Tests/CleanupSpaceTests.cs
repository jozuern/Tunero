using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Cleanup;
using Optimizer.Core.History;
using Optimizer.Core.Platform;
using Optimizer.Core.Tests;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// The head of the Cleanup page (free space, the goal), where else the space is, and the two categories that hold files of
/// the user's own. Categories, sizes, the drive and the deleting are fakes: nothing of this PC is measured or cleaned.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class CleanupSpaceTests : IDisposable
{
    private const long Gb = 1L << 30;

    private readonly AppFixture _app = new();
    private readonly AppSettings _settings = new();
    private readonly List<string> _cleaned = [];
    private readonly List<string> _removed = [];
    private readonly List<(string File, string? Arguments)> _opened = [];
    private readonly Dictionary<string, CleanupScan> _scans = [];
    private DriveRow? _drive = new(@"C:\", 500 * Gb, 30 * Gb);
    private PreviousWindowsOutcome _outcome = PreviousWindowsOutcome.Removed;
    private bool _opens = true;
    private int _saved;

    public void Dispose() => _app.Dispose();

    /// <summary>A category with its bytes on C: and, for the Recycle Bin of a second drive, on D:.</summary>
    private void Category(string id, long onC, long onD = 0, int files = 10, int media = 0, int own = 0)
    {
        var category = id == PreviousWindows.CategoryId ? PreviousWindows.Category(@"C:\Windows")
            : new CleanupCategory(id, [@"C:\nowhere\" + id], DefaultSelected: id != CleanupEngine.RecycleBinId);
        _scans[id] = new CleanupScan(category, onC + onD, onC + onD == 0 ? 0 : files, [])
        {
            ByDrive = new Dictionary<string, long> { [@"C:\"] = onC, [@"D:\"] = onD }, Media = media, OwnFiles = own,
        };
    }

    private CleanupViewModel Page() => new(_app.Host, _app.Services, _app.Dialogs)
    {
        Settings = _settings,
        SaveSettings = () => _saved++,
        ReadCategories = () => _scans.Values.Select(s => s.Category).ToList(),
        Scan = c => _scans[c.Id],
        Clean = c =>
        {
            _cleaned.Add(c.Id);
            return new CleanupResult(c.Id, _scans[c.Id].Bytes, 1, 0);
        },
        RemovePrevious = folder =>
        {
            _removed.Add(folder);
            return _outcome;
        },
        ReadSystemDrive = () => _drive,
        CountOldFiles = (_, _) => new OldFiles(3 * Gb, 12),
        OpenAsUser = (file, arguments) =>
        {
            _opened.Add((System.IO.Path.GetFileName(file), arguments));
            return _opens;
        },
    };

    private static void Tick(CleanupViewModel page, string id, bool on = true)
    {
        page.Rows.Single(r => r.Category.Id == id).Checked = on;
        page.SelectionChangedCommand.Execute(null);
    }

    /// <summary>
    /// "I need 50 GB": the page says how far that is, whether the ticked boxes are enough, and counts only what they free on
    /// the Windows drive. The goal is kept for the next start.
    /// </summary>
    [Fact]
    public void TheGoalFollowsTheSelection() => SingleThread.Run(async () =>
    {
        Category("cleanup.windowsTemp", 5 * Gb);
        Category(CleanupEngine.RecycleBinId, 20 * Gb, onD: 100 * Gb);
        var page = Page();
        await page.EnsureLoadedAsync();
        Assert.Equal(Loc.Instance.Format("Cleanup_FreeOf", CleanupViewModel.Size(30 * Gb), CleanupViewModel.Size(500 * Gb), "C:"), page.FreeText);
        Assert.Null(page.GoalText);
        Assert.Equal("0", page.Goal);
        Assert.True(page.IsLow);
        // 500 GB and more cannot be free on this drive.
        Assert.Equal(["0", "10", "20", "50", "100", "200"], page.Goals.Select(g => g.Key));

        page.Goal = "50";
        Assert.Equal((50, 1), (_settings.SpaceGoalGb, _saved));
        Assert.Equal(CleanupViewModel.GoalLine(30 * Gb, 50 * Gb, 5 * Gb), page.GoalText);
        Assert.Equal(Loc.Instance.Format("Cleanup_GoalShort", CleanupViewModel.Size(20 * Gb), CleanupViewModel.Size(5 * Gb), CleanupViewModel.Size(15 * Gb)), page.GoalText);

        Tick(page, CleanupEngine.RecycleBinId);
        Assert.Equal(25 * Gb, page.SelectedHere);
        Assert.Equal(Loc.Instance.Format("Cleanup_GoalEnough", CleanupViewModel.Size(20 * Gb)), page.GoalText);
        // The total counts both drives.
        Assert.Equal(Loc.Instance.Format("Cleanup_Total", CleanupViewModel.Size(125 * Gb), CleanupViewModel.Size(125 * Gb)), page.TotalText);

        // The box writes null when its options change (a language switch): no choice of the user.
        page.Goal = null;
        Assert.Equal(("50", 1), (page.Goal, _saved));

        _drive = new DriveRow(@"C:\", 500 * Gb, 80 * Gb);
        await page.ReloadAsync();
        Assert.Equal(Loc.Instance.Format("Cleanup_GoalReached", 50L), page.GoalText);
        Assert.False(page.IsLow);

        page.Goal = "0";
        Assert.Null(page.GoalText);
        Assert.Equal(0, page.GoalBytes);
    });

    /// <summary>A goal from a larger drive stays in the settings and shows as none; without a readable drive the head is left out.</summary>
    [Fact]
    public void AGoalTheDriveCannotHoldIsNotShown() => SingleThread.Run(async () =>
    {
        _settings.SpaceGoalGb = 1000;
        Category("cleanup.windowsTemp", 5 * Gb);
        var page = Page();
        await page.EnsureLoadedAsync();
        Assert.Equal(("0", null, 1000), (page.Goal, page.GoalText, _settings.SpaceGoalGb));

        _drive = null;
        await page.ReloadAsync();
        Assert.Null(page.FreeText);
        Assert.Null(page.GoalText);
        Assert.False(page.IsLow);
    });

    /// <summary>The largest first, and each row's bar against the largest.</summary>
    [Fact]
    public void TheRowsStandInTheOrderOfWhatTheyBring() => SingleThread.Run(async () =>
    {
        Category("cleanup.windowsTemp", 1 * Gb);
        Category("cleanup.browserCache", 4 * Gb);
        Category("cleanup.thumbnails", 0);
        var page = Page();
        await page.EnsureLoadedAsync();
        Assert.Equal([("cleanup.browserCache", 1.0), ("cleanup.windowsTemp", 0.25), ("cleanup.thumbnails", 0)], page.Rows.Select(r => (r.Category.Id, r.Share)));
    });

    /// <summary>
    /// The question before the Recycle Bin says that everything in it is gone, with the number of files and of pictures, and
    /// no longer that pictures and documents are not touched: that sentence stood above a bin full of deleted photos.
    /// </summary>
    [Theory]
    [InlineData(1, 0, "Cleanup_BinOne")]
    [InlineData(1, 1, "Cleanup_BinOneMedia")]
    [InlineData(1234, 0, "Cleanup_BinFiles")]
    [InlineData(1234, 1, "Cleanup_BinFilesOneMedia")]
    [InlineData(1234, 500, "Cleanup_BinFilesMedia")]
    public void TheQuestionSaysWhatIsInTheRecycleBin(int files, int media, string key)
    {
        Category(CleanupEngine.RecycleBinId, 5 * Gb, files: files, media: media);
        Category("cleanup.windowsTemp", 1 * Gb);
        var bin = Row(CleanupEngine.RecycleBinId);
        var temp = Row("cleanup.windowsTemp");
        var text = CleanupViewModel.ConfirmText([temp, bin]);
        Assert.StartsWith(Loc.Instance.Format("Cleanup_ConfirmBin", Loc.Instance.Format(key, files, media)), text);
        Assert.DoesNotContain("not touched", text);
        Assert.EndsWith(CleanupViewModel.ConfirmList([temp, bin]), text);
        // Without the bin the promise holds and is said.
        Assert.Equal(Loc.Instance.Format("Cleanup_ConfirmText", CleanupViewModel.ConfirmList([temp])), CleanupViewModel.ConfirmText([temp]));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, "Cleanup_ConfirmPreviousOwnOne")]
    [InlineData(40, "Cleanup_ConfirmPreviousOwn")]
    public void TheQuestionSaysWhatThePreviousWindowsIsFor(int own, string? key)
    {
        Category(PreviousWindows.CategoryId, 25 * Gb, own: own);
        var row = Row(PreviousWindows.CategoryId);
        var text = CleanupViewModel.ConfirmText([row]);
        Assert.StartsWith(Loc.Instance["Cleanup_ConfirmPrevious"], text);
        Assert.Contains(@"C:\Windows.old", text);
        if (key is null) Assert.DoesNotContain("Copy", text);
        else Assert.Contains(Loc.Instance.Format(key, own), text);
        Assert.Equal(Loc.Instance.Format("Cleanup_SizeAbout", CleanupViewModel.Size(25 * Gb)), row.SizeText);
        Assert.False(row.Selected);
    }

    /// <summary>
    /// Files moved to the bin since the page was read are gone for good after a click on Clean: the question counts them, and
    /// opening the page again does too. Emptied in Explorer meanwhile, there is nothing to ask about.
    /// </summary>
    [Fact]
    public void TheQuestionCountsWhatIsInTheBinNow() => SingleThread.Run(async () =>
    {
        Category(CleanupEngine.RecycleBinId, 1 * Gb, files: 3);
        Category("cleanup.windowsTemp", 2 * Gb);
        var page = Page();
        await page.OpenAsync();
        Tick(page, CleanupEngine.RecycleBinId);
        Tick(page, "cleanup.windowsTemp", on: false);
        Category(CleanupEngine.RecycleBinId, 20 * Gb, files: 503, media: 500);
        _app.Dialogs.Answer = false;
        await page.CleanCommand.ExecuteAsync(null);
        Assert.Contains(Loc.Instance.Format("Cleanup_BinFilesMedia", 503, 500), Assert.Single(_app.Dialogs.AskedTexts));
        Assert.Equal((CleanupEngine.RecycleBinId, 20 * Gb), (page.Rows[0].Category.Id, page.Rows[0].Bytes));
        Assert.Equal(Loc.Instance.Format("Cleanup_Total", CleanupViewModel.Size(20 * Gb), CleanupViewModel.Size(22 * Gb)), page.TotalText);
        Assert.False(page.IsLoading);

        Category(CleanupEngine.RecycleBinId, 0);
        await page.CleanCommand.ExecuteAsync(null);
        Assert.Single(_app.Dialogs.AskedTexts);
        Assert.Empty(_cleaned);
        Assert.False(page.CleanCommand.CanExecute(null));

        Category(CleanupEngine.RecycleBinId, 5 * Gb, files: 7);
        await page.OpenAsync();
        Assert.Equal((5 * Gb, true), (page.Rows[0].Bytes, page.CleanCommand.CanExecute(null)));
    });

    private CleanupRow Row(string id)
    {
        var row = new CleanupRow(_scans[id].Category, "en");
        row.SetScan(_scans[id]);
        return row;
    }

    /// <summary>Windows removes the old installation, after everything else and never by the cleanup itself.</summary>
    [Fact]
    public void ThePreviousWindowsIsLeftToWindows() => SingleThread.Run(async () =>
    {
        Category(PreviousWindows.CategoryId, 25 * Gb);
        Category("cleanup.windowsTemp", 1 * Gb);
        var page = Page();
        await page.EnsureLoadedAsync();
        Assert.False(page.Rows[0].Checked);
        Tick(page, PreviousWindows.CategoryId);
        await page.CleanCommand.ExecuteAsync(null);

        Assert.Equal(["cleanup.windowsTemp"], _cleaned);
        Assert.Equal([@"C:\Windows.old"], _removed);
        Assert.Equal((Loc.Instance.Format("Cleanup_Done", CleanupViewModel.Size(26 * Gb), 0), InfoBarSeverity.Success), Assert.Single(_app.Host.Results));
        // The history gets both areas.
        var entry = Assert.Single(_app.Services.History.Read().OfType<CleanupRecord>());
        Assert.Equal(["cleanup.windowsTemp", PreviousWindows.CategoryId], entry.Areas);
        // And names them as the page does.
        Assert.Equal(Loc.Instance.Format("Past_CleanedBytes", ByteSize.Format(26 * Gb), $"{page.Rows.Single(r => r.Category.Id == "cleanup.windowsTemp").Title}, {page.Rows.Single(r => r.Category.Id == PreviousWindows.CategoryId).Title}"),
            HistoryText.Of(entry, Loc.Instance.Language));
    });

    /// <summary>When it stays, the result says so and where to go; what was not freed is not counted as freed.</summary>
    [Theory]
    [InlineData(PreviousWindowsOutcome.StillThere, "Cleanup_PreviousStillThere")]
    [InlineData(PreviousWindowsOutcome.NotAvailable, "Cleanup_PreviousNotAvailable")]
    [InlineData(PreviousWindowsOutcome.OtherDrive, "Cleanup_PreviousOtherDrive")]
    public void APreviousWindowsThatStaysIsSaid(PreviousWindowsOutcome outcome, string key) => SingleThread.Run(async () =>
    {
        _outcome = outcome;
        Category(PreviousWindows.CategoryId, 25 * Gb);
        Category("cleanup.windowsTemp", 1 * Gb);
        var page = Page();
        await page.EnsureLoadedAsync();
        Tick(page, PreviousWindows.CategoryId);
        await page.CleanCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance.Format("Cleanup_Done", CleanupViewModel.Size(1 * Gb), 0) + " " + Loc.Instance[key], InfoBarSeverity.Warning), Assert.Single(_app.Host.Results));

        // Alone: only why it is still there, not "0 KB freed".
        _app.Host.Results.Clear();
        Tick(page, "cleanup.windowsTemp", on: false);
        await page.CleanCommand.ExecuteAsync(null);
        Assert.Equal((Loc.Instance[key], InfoBarSeverity.Warning), Assert.Single(_app.Host.Results));
    });

    /// <summary>A look into the bin or the old Windows starts Explorer as the user; a failure is said.</summary>
    [Fact]
    public void TheRecycleBinCanBeOpenedFirst()
    {
        Category(CleanupEngine.RecycleBinId, 5 * Gb);
        Category("cleanup.windowsTemp", 1 * Gb);
        var page = Page();
        Assert.Null(Row("cleanup.windowsTemp").LookText);
        var bin = Row(CleanupEngine.RecycleBinId);
        Assert.Equal(Loc.Instance["Cleanup_LookBin"], bin.LookText);
        page.LookCommand.Execute(bin);
        Assert.Equal([("explorer.exe", "shell:RecycleBinFolder")], _opened);
        Assert.Empty(_app.Host.Results);
        _opens = false;
        page.LookCommand.Execute(bin);
        Assert.Equal((Loc.Instance.Format("Explorer_Failed", bin.Title), InfoBarSeverity.Warning), Assert.Single(_app.Host.Results));
    }

    /// <summary>Where else the space is: the largest programs by name, old downloads, and Storage. Nothing there is deleted.</summary>
    [Fact]
    public void ThePageNamesTheOtherPlaces() => SingleThread.Run(async () =>
    {
        void Program(string name, int kb)
        {
            var path = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{name}";
            RegistryValue.Write(_app.Pc.Registry, Hive.Machine, path, "DisplayName", "string", name);
            RegistryValue.Write(_app.Pc.Registry, Hive.Machine, path, "UninstallString", "string", @"C:\x\uninstall.exe");
            RegistryValue.Write(_app.Pc.Registry, Hive.Machine, path, "EstimatedSize", "dword", kb.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        Program("Small", 200 * 1024);
        Program("Large", 40 * 1024 * 1024);
        Program("Larger", 90 * 1024 * 1024);
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(_app.ProfileFolder, "Downloads"));
        Category("cleanup.windowsTemp", 1 * Gb);
        var page = Page();
        await page.EnsureLoadedAsync();
        Assert.Equal(new[] { "Cleanup_PlacePrograms", "Cleanup_PlaceDownloads", "Cleanup_PlaceStorage" }.Select(k => Loc.Instance[k]), page.Elsewhere.Select(p => p.Title));
        Assert.Equal(Loc.Instance.Format("Cleanup_PlaceProgramsLargest", $"Larger ({CleanupViewModel.Size(90 * Gb)}), Large ({CleanupViewModel.Size(40 * Gb)})"), page.Elsewhere[0].Text);
        Assert.Equal(Loc.Instance.Format("Cleanup_PlaceDownloadsText", CleanupViewModel.Size(3 * Gb), 12), page.Elsewhere[1].Text);

        page.Elsewhere[1].Command.Execute(null);
        Assert.Equal(("explorer.exe", $"\"{System.IO.Path.Combine(_app.ProfileFolder, "Downloads")}\""), Assert.Single(_opened));
        Assert.Empty(_cleaned);
    });

    /// <summary>The bar: a small selection on a large drive stays visible, and nothing leaves the bar.</summary>
    [Fact]
    public void TheBarShowsUseSelectionAndGoal()
    {
        Assert.Equal((60, 80, 50), SpaceBar.Layout(100, 100, 20, 20, 50));
        Assert.Equal((77, 80, null), SpaceBar.Layout(100, 1_000_000, 200_000, 1, 0));
        Assert.Equal((0, 2, null), SpaceBar.Layout(100, 100, 98, 50, 100));
        Assert.Equal((0, 0, null), SpaceBar.Layout(100, 0, 0, 5, 5));
    }
}
