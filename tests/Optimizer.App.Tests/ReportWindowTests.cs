using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Findings;
using Optimizer.Core.Hardware;
using Optimizer.Core.History;
using Optimizer.Core.Logging;
using Optimizer.Core.Measure;
using Optimizer.Core.Platform;
using Optimizer.Core.Reports;
using Optimizer.Core.Tests;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>
/// Sharing a result: which command opens which form, what the window shows, copies and saves, and the picture. What may be
/// in a report is tested with <see cref="ReportBuilder"/>. No window opens, and files go to a test folder only.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ReportWindowTests : IDisposable
{
    private readonly string _folder = TestFolders.Create("report-window");

    public void Dispose() => TestFolders.Delete(_folder);

    private static Finding Note(string id, params (string, string)[] values) => new()
    {
        Id = id, Kind = FindingKinds.FromId(id), Status = FindingStatus.Info, Impact = 1, Params = values.ToDictionary(v => v.Item1, v => v.Item2),
    };

    private static SavedBenchmark Runs(string title, double before, double after)
    {
        var day = new DateTime(2026, 12, 20, 20, 0, 0, DateTimeKind.Local);
        SavedRun Run(double fps) => new(day, new FrameStats(6000, 60, fps, fps * 0.7, 1000 / fps, null));
        RunSet Set(int id, double fps) => new(id, [Run(fps), Run(fps + 0.3), Run(fps - 0.3)]);
        return new SavedBenchmark("example.exe", day, [Set(1, before), Set(2, after)]) { Title = title, Before = 1, After = 2 };
    }

    private static ReportInput Input => new()
    {
        Profile = new HardwareProfile { Os = new BuildInfo(26300, 1000, "26H2", "Professional", "Windows 11 Pro", CpuArchitecture.X64, false, null) }, Now = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Local), AppVersion = "2.0.0",
        Findings = [Note("F14.overlays", ("overlays", "Discord"))], Benchmark = Runs("Example Game", 100, 110),
    };

    private static ReportViewModel Window(ReportForm form, FakeDialogs dialogs, List<string>? copied = null, List<string?>? said = null) =>
        new(Input, new ProblemInput(), form, dialogs)
        {
            CopyText = text => { copied?.Add(text); return copied is not null; },
            CopyPicture = _ => throw new InvalidOperationException("no picture is copied here"),
            Say = text => said?.Add(text),
        };

    // ---------------- Which command opens what ----------------

    /// <summary>A result can be shared once there is one; what is wrong with Tunero can be reported before, too.</summary>
    [Fact]
    public void ACommandOpensItsFormOnceThePcWasScanned() => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture();
        var commands = new[] { (window.Vm.CopyResultCommand, ReportForm.Short), (window.Vm.SaveReportCommand, ReportForm.WebPage), (window.Vm.SharePictureCommand, ReportForm.Picture) };
        Assert.All(commands, c => Assert.False(c.Item1.CanExecute(null)));
        await window.Vm.SaveProblemReportCommand.ExecuteAsync(null);
        var problem = Assert.Single(window.App.Dialogs.Reports);
        Assert.True(problem.IsProblem);
        Assert.Contains("26300", problem.Text, StringComparison.Ordinal);

        window.Scan.Findings = _ => [Note("F14.overlays", ("overlays", "Discord"))];
        await window.Vm.ScanAsync();
        await window.Settled();
        foreach (var (command, form) in commands)
        {
            Assert.True(command.CanExecute(null));
            await command.ExecuteAsync(null);
            Assert.Equal(form, window.App.Dialogs.Reports[^1].Form.Form);
            // Names of programs and games only when they are asked for.
            Assert.False(window.App.Dialogs.Reports[^1].ProgramNames);
        }
        Assert.Contains("Overlay and capture programs running", window.App.Dialogs.Reports[1].Text, StringComparison.Ordinal);
    });

    /// <summary>The benchmark card shares its own game, by name: that is what the picture is about.</summary>
    [Fact]
    public void ThePictureOfABenchmarkNamesItsGame() => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture { Benchmark = Runs("Another Game", 60, 61) };
        await window.Vm.ScanAsync();
        await window.Settled();
        await window.Vm.ShowReportAsync(ReportForm.Picture, Runs("Example Game", 100, 110));
        Assert.Contains("Example Game", window.App.Dialogs.Reports[0].PictureText, StringComparison.Ordinal);
        await window.Vm.SharePictureCommand.ExecuteAsync(null);
        Assert.DoesNotContain("Another Game", window.App.Dialogs.Reports[1].PictureText, StringComparison.Ordinal);
        Assert.Contains("A 60.0, B 61.0", window.App.Dialogs.Reports[1].PictureText, StringComparison.Ordinal);
    });

    /// <summary>
    /// Only its picture: the other forms list programs too, so from the benchmark as from everywhere they name none until the
    /// user ticks the box.
    /// </summary>
    [Fact]
    public void FromTheBenchmarkTheOtherFormsNameNoProgram() => SingleThread.Run(async () =>
    {
        var input = Input with { History = [new ProgramUninstalledRecord { Time = new DateTimeOffset(Input.Now.AddDays(-1)), Name = "Some Program" }] };
        ReportViewModel FromBenchmark() => new(input, new ProblemInput(), ReportForm.Picture, new FakeDialogs(), pictureNamesItsGame: true);
        async Task ChooseAsync(ReportViewModel w, ReportForm form)
        {
            w.Form = w.Forms.First(f => f.Form == form);
            await w.Built;
        }
        var window = FromBenchmark();
        await window.Built;
        Assert.True(window.ProgramNames);
        Assert.Contains("Example Game", window.PictureText, StringComparison.Ordinal);
        foreach (var form in new[] { ReportForm.Short, ReportForm.WebPage, ReportForm.Markdown })
        {
            await ChooseAsync(window, form);
            Assert.False(window.ProgramNames);
            Assert.DoesNotContain("Some Program", window.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("Example Game", window.Text, StringComparison.Ordinal);
        }
        Assert.DoesNotContain("Some Program", Encoding.UTF8.GetString(await window.FileContentAsync()), StringComparison.Ordinal);
        await ChooseAsync(window, ReportForm.Picture);
        Assert.Contains("Example Game", window.PictureText, StringComparison.Ordinal);

        // The user's own choice stays, whichever it is.
        window.ProgramNames = false;
        await ChooseAsync(window, ReportForm.Markdown);
        await ChooseAsync(window, ReportForm.Picture);
        Assert.DoesNotContain("Example Game", window.PictureText, StringComparison.Ordinal);
        window.ProgramNames = true;
        await ChooseAsync(window, ReportForm.Markdown);
        Assert.True(window.ProgramNames);
        Assert.Contains("Some Program", window.Text, StringComparison.Ordinal);
    });

    /// <summary>
    /// The content is put together beside the window's thread, whatever asks for it, and the last choice wins: a copy made right
    /// after the box was cleared has no names in it.
    /// </summary>
    [Fact]
    public void TheWindowStaysFreeWhileTheContentIsMade() => SingleThread.Run(async () =>
    {
        var (here, builds, copied) = (Environment.CurrentManagedThreadId, 0, new List<string>());
        var input = Input with
        {
            CanFix = _ =>
            {
                Assert.NotEqual(here, Environment.CurrentManagedThreadId);
                Interlocked.Increment(ref builds);
                return false;
            },
        };
        var window = new ReportViewModel(input, new ProblemInput(), ReportForm.Short, new FakeDialogs()) { CopyText = t => { copied.Add(t); return true; }, Say = _ => { } };
        await window.Built;
        Assert.True(builds > 0);
        window.ProgramNames = true;
        window.English = true;
        window.ProgramNames = false;
        await window.CopyCommand.ExecuteAsync(null);
        Assert.DoesNotContain("Example Game", Assert.Single(copied), StringComparison.Ordinal);
        Assert.Equal(copied[0], window.Text.ReplaceLineEndings("\r\n"));
        window.Form = window.Forms.First(f => f.Form == ReportForm.WebPage);
        var before = builds;
        Assert.StartsWith("<!DOCTYPE html>", Encoding.UTF8.GetString(await window.FileContentAsync()), StringComparison.Ordinal);
        Assert.True(builds > before);
    });

    /// <summary>The log on the clipboard has no folder and no name in it, like the problem report; the file on the PC keeps both.</summary>
    [Fact]
    public void TheCopiedLogLeavesNamesOut() => SingleThread.Run(async () =>
    {
        using var window = new WindowFixture();
        var (user, file) = ("Erika Mustermann", Path.Combine(window.App.ProfileFolder, "Documents", "letter.txt"));
        Log.Warn("probe", $"could not read {file} of {user}");
        await window.Vm.CopyLogCommand.ExecuteAsync(null);
        var copied = Assert.Single(window.Copied);
        Assert.Contains("probe: could not read", copied, StringComparison.Ordinal);
        Assert.DoesNotContain(user, copied, StringComparison.Ordinal);
        Assert.DoesNotContain("letter.txt", copied, StringComparison.Ordinal);
        Assert.DoesNotContain(window.App.ProfileFolder, copied, StringComparison.OrdinalIgnoreCase);
    });

    // ---------------- The window ----------------

    [Fact]
    public async Task TheTextFollowsTheFormAndTheNames()
    {
        var window = Window(ReportForm.Short, new FakeDialogs());
        await window.Built;
        Assert.NotEqual("", window.Text);
        Assert.DoesNotContain("Example Game", window.Text, StringComparison.Ordinal);
        window.ProgramNames = true;
        await window.Built;
        Assert.Contains("Example Game", window.Text, StringComparison.Ordinal);
        window.Form = window.Forms.First(f => f.Form == ReportForm.Markdown);
        await window.Built;
        Assert.StartsWith("# ", window.Text, StringComparison.Ordinal);
        Assert.True(window.IsText && window.CanCopy && window.SaveIsMain);
        window.Form = window.Forms.First(f => f.Form == ReportForm.WebPage);
        Assert.True(window.IsWebPage && !window.IsText && !window.CanCopy);
        // The file is the web page; the window shows its words.
        Assert.StartsWith("<!DOCTYPE html>", Encoding.UTF8.GetString(await window.FileContentAsync()), StringComparison.Ordinal);
    }

    /// <summary>For an English forum from a German window: the whole text, not only its headings.</summary>
    [Fact]
    public async Task AGermanWindowCanWriteTheReportInEnglish()
    {
        var before = Loc.Instance.Language;
        try
        {
            Loc.Instance.SetLanguage("de");
            var window = Window(ReportForm.Markdown, new FakeDialogs());
            await window.Built;
            Assert.True(window.OffersEnglish);
            Assert.Contains("Bericht für diesen PC", window.Text, StringComparison.Ordinal);
            window.English = true;
            await window.Built;
            Assert.Contains("Report for this PC", window.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("Bericht", window.Text, StringComparison.Ordinal);
            Assert.Equal("Ergebnis teilen", window.Title);
        }
        finally
        {
            Loc.Instance.SetLanguage(before);
        }
        Assert.Equal(before != "en", Window(ReportForm.Short, new FakeDialogs()).OffersEnglish);
    }

    [Fact]
    public async Task CopySaysWhetherItWorked()
    {
        var (copied, said) = (new List<string>(), new List<string?>());
        var window = Window(ReportForm.Short, new FakeDialogs(), copied, said);
        await window.CopyCommand.ExecuteAsync(null);
        Assert.Equal(window.Text.ReplaceLineEndings("\r\n"), Assert.Single(copied));
        Assert.Equal((InfoBarSeverity.Success, Loc.Instance["Report_Copied"]), (window.StatusSeverity, window.Status));
        Assert.Equal([window.Status], said);
        // What it said was about the text before.
        window.ProgramNames = true;
        Assert.False(window.HasStatus);

        window = Window(ReportForm.Short, new FakeDialogs());
        await window.CopyCommand.ExecuteAsync(null);
        Assert.Equal((InfoBarSeverity.Warning, Loc.Instance["Log_CopyFailed"]), (window.StatusSeverity, window.Status));
    }

    [Theory]
    [InlineData(ReportForm.Short, ".txt")]
    [InlineData(ReportForm.WebPage, ".html")]
    [InlineData(ReportForm.Markdown, ".md")]
    [InlineData(ReportForm.Problem, ".txt")]
    public async Task SaveWritesWhatTheWindowShowsWhereTheUserChose(ReportForm form, string extension)
    {
        var chosen = Path.Combine(_folder, "chosen" + extension);
        var dialogs = new FakeDialogs { SaveFile = chosen };
        var window = Window(form, dialogs);
        await window.SaveCommand.ExecuteAsync(null);
        var (name, _, asked, _) = Assert.Single(dialogs.SaveRequests);
        Assert.Equal(extension, asked);
        Assert.EndsWith("-2026-12-25" + extension, name, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.MachineName, name, StringComparison.OrdinalIgnoreCase);
        Assert.Equal([chosen], Directory.GetFiles(_folder));
        Assert.Equal(await window.FileContentAsync(), await File.ReadAllBytesAsync(chosen));
        if (form != ReportForm.WebPage) Assert.Equal(window.Text, (await File.ReadAllTextAsync(chosen)).ReplaceLineEndings("\n"));
        Assert.Equal((InfoBarSeverity.Success, Loc.Instance.Format("Report_Saved", "chosen" + extension)), (window.StatusSeverity, window.Status));
    }

    [Fact]
    public async Task ACanceledOrFailedSaveLeavesNoFile()
    {
        var window = Window(ReportForm.Markdown, new FakeDialogs { SaveFile = null });
        await window.SaveCommand.ExecuteAsync(null);
        Assert.False(window.HasStatus);
        window = Window(ReportForm.Markdown, new FakeDialogs { SaveFile = Path.Combine(_folder, "no such folder", "report.md") });
        await window.SaveCommand.ExecuteAsync(null);
        Assert.Equal(InfoBarSeverity.Error, window.StatusSeverity);
        Assert.Empty(Directory.GetFileSystemEntries(_folder));
    }

    // ---------------- The picture ----------------

    [Fact]
    public void ThePictureIsAPngOfItsSize() => InWindowThread(() =>
    {
        var window = Window(ReportForm.Picture, new FakeDialogs());
        window.Built.Wait();
        var bytes = window.FileContentAsync().Result;
        using var stream = new MemoryStream(bytes);
        var picture = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        Assert.IsType<PngBitmapDecoder>(picture);
        Assert.Equal((ShareCard.Width, ShareCard.Height), (picture.Frames[0].PixelWidth, picture.Frames[0].PixelHeight));
        // No words in the file besides the picture: neither text nor camera data.
        var chunks = Encoding.Latin1.GetString(bytes);
        Assert.All(new[] { "tEXt", "zTXt", "iTXt", "eXIf" }, name => Assert.DoesNotContain(name, chunks, StringComparison.Ordinal));
        // Something was drawn: more than the background's color.
        var pixels = new byte[ShareCard.Width * 3];
        new FormatConvertedBitmap(picture.Frames[0], PixelFormats.Bgr24, null, 0).CopyPixels(new Int32Rect(0, 65, ShareCard.Width, 1), pixels, pixels.Length, 0);
        Assert.True(pixels.Chunk(3).Select(p => (p[0], p[1], p[2])).Distinct().Count() > 10);
    });

    /// <summary>The longest words in both languages stay inside their card: a picture cannot scroll.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("de")]
    public void EveryWordOfThePictureHasRoom(string language) => InWindowThread(() =>
    {
        var benchmark = Runs("The Very Long Adventures of an Example Hero: Complete Edition with Every Expansion", 99.4, 141.7);
        var (before, after) = (new MeasureContext { GraphicsCard = "NVIDIA GeForce RTX 5070 Ti Laptop GPU", GraphicsDriver = "610.47", Windows = "26200.6584", Width = 1920, Height = 1080, RefreshHz = 60, MemoryMts = 4800, PowerPlan = "Balanced", Changes = ["gpu.gameMode"], GameFile = new DateTime(2026, 12, 1) },
            new MeasureContext { GraphicsCard = "AMD Radeon RX 9070 XT", GraphicsDriver = "26.12.1", Windows = "26300.10253", Width = 3840, Height = 2160, RefreshHz = 240, MemoryMts = 6000, PowerPlan = "Tunero", GameFile = new DateTime(2026, 12, 19) });
        benchmark = benchmark with { Sets = [benchmark.Sets[0] with { Runs = [.. benchmark.Sets[0].Runs.Select(r => r with { Context = before })] }, benchmark.Sets[1] with { Runs = [.. benchmark.Sets[1].Runs.Select(r => r with { Context = after })] }] };
        var card = ReportBuilder.Card(Input with { Benchmark = benchmark }, new ReportOptions(language, ProgramNames: true)) with
        {
            Parts = ["Intel Core Ultra 9 285K", "NVIDIA GeForce RTX 5070 Ti Laptop GPU", "128 GB DDR5, 6000 MT/s", "3840 x 2160 at 240 Hz"],
            Freed = language == "de" ? "Bereinigungen haben 128,4 GB freigegeben" : "Cleanups freed 128.4 GB",
        };
        Assert.NotNull(card.Measured?.Differs);
        Assert.True(HasRoom(ShareCardView.Lay(card)) > 15);
        // Without a benchmark the other cards have more of it.
        Assert.True(HasRoom(ShareCardView.Lay(card with { Measured = null })) > 8);
    });

    /// <summary>Nothing was measured: no empty box about it, and the two numbers fill the picture side by side.</summary>
    [Fact]
    public void ThePictureWithoutABenchmarkHasNoEmptyBox() => InWindowThread(() =>
    {
        var view = ShareCardView.Lay(ReportBuilder.Card(Input with { Benchmark = null }, new ReportOptions("en")));
        Assert.Equal(Visibility.Collapsed, view.MeasuredCard.Visibility);
        Rect At(FrameworkElement card) => card.TransformToAncestor(view).TransformBounds(new Rect(card.RenderSize));
        var (found, changed) = (At(view.FoundCard), At(view.ChangedCard));
        Assert.Equal((found.Top, found.Bottom), (changed.Top, changed.Bottom));
        Assert.Equal(found.Width, changed.Width, 1.0);
        Assert.Equal(16, changed.Left - found.Right, 1.0);
        Assert.Equal(ShareCard.Width - 48, changed.Right, 1.0);
    });

    /// <summary>Every text stays inside its card; how many there are.</summary>
    private static int HasRoom(ShareCardView view)
    {
        var texts = Texts(view).Where(t => t.Text.Length > 0 && Shows(t, view)).ToList();
        foreach (var text in texts)
        {
            var frame = Parent<Border>(text) as FrameworkElement ?? view;
            var place = text.TransformToAncestor(frame).TransformBounds(new Rect(text.RenderSize));
            Assert.True(place.Left >= 0 && place.Top >= 0 && place.Right <= frame.ActualWidth + 0.5 && place.Bottom <= frame.ActualHeight + 0.5, $"\"{text.Text}\" at {place} in {frame.ActualWidth} x {frame.ActualHeight}");
        }
        return texts.Count;

        static bool Shows(FrameworkElement at, DependencyObject root)
        {
            for (DependencyObject? up = at; up is not null && up != root; up = VisualTreeHelper.GetParent(up))
                if (up is UIElement { Visibility: not Visibility.Visible }) return false;
            return true;
        }
    }

    private static IEnumerable<System.Windows.Controls.TextBlock> Texts(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.TextBlock text) yield return text;
            foreach (var below in Texts(child)) yield return below;
        }
    }

    private static DependencyObject? Parent<T>(DependencyObject child) where T : DependencyObject
    {
        for (var at = VisualTreeHelper.GetParent(child); at is not null; at = VisualTreeHelper.GetParent(at))
            if (at is T) return at;
        return null;
    }

    /// <summary>WPF draws only on a thread of its own kind; nothing is shown.</summary>
    private static void InWindowThread(Action test)
    {
        Exception? error = null;
        var sta = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        sta.SetApartmentState(ApartmentState.STA);
        sta.Start();
        sta.Join();
        if (error is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
    }
}
