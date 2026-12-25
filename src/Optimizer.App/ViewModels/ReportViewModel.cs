using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;
using Optimizer.Core.Reports;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

/// <summary>What the report window can make. <see cref="Problem"/> is the file for help with Tunero itself and stands alone.</summary>
public enum ReportForm { Short, WebPage, Markdown, Picture, Problem }

/// <summary>One entry of the window's "Format" list.</summary>
public sealed record ReportFormChoice(ReportForm Form, string Name);

/// <summary>
/// The report window: shows exactly what would leave the PC, then copies it or saves it where the user chooses. All words
/// come from <see cref="ReportBuilder"/> (Core), which decides what may be in them; this class only picks the form.
/// </summary>
public sealed partial class ReportViewModel : ObservableObject
{
    private readonly ReportInput _input;
    private readonly ProblemInput _problem;
    private readonly IDialogs _dialogs;

    /// <summary>The picture names its game although nobody ticked the box: true until the user uses the box.</summary>
    private bool _pictureNamesItsGame;

    private int _build;

    /// <param name="pictureNamesItsGame">
    /// Opened from a benchmark: its picture is about that game and names it (the picture has room for no other name). The other
    /// forms list programs as well, so for them the box is off until the user ticks it.
    /// </param>
    public ReportViewModel(ReportInput input, ProblemInput problem, ReportForm form, IDialogs dialogs, bool pictureNamesItsGame = false)
    {
        _input = input;
        _problem = problem;
        _dialogs = dialogs;
        _pictureNamesItsGame = pictureNamesItsGame;
        _programNames = pictureNamesItsGame && form == ReportForm.Picture;
        Forms = [.. new[] { ReportForm.Short, ReportForm.WebPage, ReportForm.Markdown, ReportForm.Picture }.Select(f => new ReportFormChoice(f, Loc.Instance[$"Report_Form{f}"]))];
        _form = form == ReportForm.Problem ? new ReportFormChoice(form, "") : Forms.First(f => f.Form == form);
        Build();
    }

    internal Func<string, bool> CopyText { get; init; } = ClipboardText.TryCopy;
    internal Func<BitmapSource, bool> CopyPicture { get; init; } = ClipboardText.TryCopy;

    internal Action<string?> Say { get; init; } = Announcer.Say;

    public IReadOnlyList<ReportFormChoice> Forms { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsText), nameof(IsWebPage), nameof(IsPicture), nameof(CanCopy), nameof(SaveIsMain), nameof(Hint))]
    private ReportFormChoice _form;

    /// <summary>The report in English although the window is in another language: for a forum or a chat.</summary>
    [ObservableProperty] private bool _english;

    [ObservableProperty] private bool _programNames;

    /// <summary>The text as it is copied and saved; for the web page the same words as Markdown, which the window can show.</summary>
    [ObservableProperty] private string _text = "";

    private ShareCard? _card;
    private BitmapSource? _picture;

    /// <summary>The picture, drawn when the window first asks for it; null for the other forms.</summary>
    public BitmapSource? Picture => _picture ??= _card is { } card ? Views.ShareCardView.Render(card) : null;

    /// <summary>All words of the picture, for a screen reader.</summary>
    public string PictureText => _card?.Text ?? "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string? _status;

    [ObservableProperty] private InfoBarSeverity _statusSeverity;

    public bool HasStatus => Status is not null;

    public bool IsProblem => Form.Form == ReportForm.Problem;
    public bool IsReport => !IsProblem;
    public bool IsText => Form.Form is ReportForm.Short or ReportForm.Markdown or ReportForm.Problem;
    public bool IsWebPage => Form.Form == ReportForm.WebPage;
    public bool IsPicture => Form.Form == ReportForm.Picture;

    /// <summary>A web page is a file: its source on the clipboard helps nobody.</summary>
    public bool CanCopy => !IsWebPage;

    /// <summary>The one accent button: copying for the short text, saving for everything else.</summary>
    public bool SaveIsMain => Form.Form != ReportForm.Short;

    /// <summary>The window is not in English: "In English" is a choice.</summary>
    public bool OffersEnglish => Loc.Instance.Language != "en";

    public string Title => Loc.Instance[IsProblem ? "Report_ProblemTitle" : "Report_Title"];

    public string Intro => Loc.Instance[IsProblem ? "Report_ProblemIntro" : "Report_Intro"];

    /// <summary>What the chosen form is for.</summary>
    public string Hint => Loc.Instance[$"Report_Hint{Form.Form}"];

    private string Language => English ? "en" : Loc.Instance.Language;

    partial void OnFormChanged(ReportFormChoice value)
    {
        // The words of the form before are none of this one.
        Text = "";
        if (_pictureNamesItsGame && ProgramNames != IsPicture)
        {
#pragma warning disable MVVMTK0034 // Through the property it would count as the user's own choice and build twice.
            _programNames = IsPicture;
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(ProgramNames));
        }
        Build();
    }

    partial void OnEnglishChanged(bool value) => Build();

    partial void OnProgramNamesChanged(bool value)
    {
        _pictureNamesItsGame = false;
        Build();
    }

    private ReportOptions Options => new(Language, ProgramNames);

    /// <summary>
    /// The content being put together, for whoever needs it whole. Never on the window's thread: every text goes through the
    /// names of this PC, which takes a tenth of a second or more with hundreds of games and a long history.
    /// </summary>
    internal Task Built { get; private set; } = Task.CompletedTask;

    private void Build()
    {
        Status = null;
        Built = BuildAsync();
        Built.Forget("report");
    }

    private async Task BuildAsync()
    {
        var build = ++_build;
        var (form, options) = (Form.Form, Options);
        var (card, text) = await Task.Run(() => form switch
        {
            ReportForm.Picture => (ReportBuilder.Card(_input, options), ""),
            ReportForm.Problem => ((ShareCard?)null, ProblemReport.Write(_input, _problem, options.Language)),
            ReportForm.Short => (null, ReportShort.Write(ReportBuilder.Build(_input, options))),
            _ => (null, ReportMarkdown.Write(ReportBuilder.Build(_input, options))),
        });
        // Another choice was made meanwhile: its content comes, and this one must not take its place.
        if (build != _build) return;
        (_card, _picture) = (card, null);
        OnPropertyChanged(nameof(Picture));
        OnPropertyChanged(nameof(PictureText));
        Text = text;
    }

    /// <summary>What is copied or saved is what the choices say now, also right after one of them.</summary>
    private async Task WhenBuiltAsync()
    {
        for (Task? waited = null; waited != Built;) await (waited = Built);
    }

    /// <summary>The bytes of the file: what the window shows, and for the web page the same report as HTML.</summary>
    internal async Task<byte[]> FileContentAsync()
    {
        await WhenBuiltAsync();
        var (form, options, text) = (Form.Form, Options, Text);
        if (form == ReportForm.Picture) return Png(Picture);
        return await Task.Run(() => System.Text.Encoding.UTF8.GetBytes(form == ReportForm.WebPage ? ReportHtml.Write(ReportBuilder.Build(_input, options))
            // Notepad and every forum read both line ends, older tools of Windows only this one.
            : text.ReplaceLineEndings("\r\n")));
    }

    private static byte[] Png(BitmapSource? picture)
    {
        if (picture is null) return [];
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    internal string Extension => Form.Form switch { ReportForm.WebPage => ".html", ReportForm.Markdown => ".md", ReportForm.Picture => ".png", _ => ".txt" };

    // Concurrent: a command that is off while it runs takes the focus off its button.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task CopyAsync()
    {
        await WhenBuiltAsync();
        var done = IsPicture ? Picture is { } picture && CopyPicture(picture) : CopyText(Text.ReplaceLineEndings("\r\n"));
        Show(Loc.Instance[done ? "Report_Copied" : "Log_CopyFailed"], done ? InfoBarSeverity.Success : InfoBarSeverity.Warning);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        // Without the PC's name, which the other exports have: this file is made to be given away.
        var name = $"{Loc.Instance[IsProblem ? "Report_FileProblem" : "Report_File"]}-{_input.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}{Extension}";
        if (_dialogs.PickSaveFile(name, Loc.Instance[$"Report_Type{Form.Form}"], Extension) is not { } path) return;
        try
        {
            var content = await FileContentAsync();
            await Task.Run(() => SafeDelete.WriteReplacing(path, content));
            Log.Info("report", $"saved: {Form.Form}", new { bytes = content.Length });
            Show(Loc.Instance.Format("Report_Saved", Path.GetFileName(path)), InfoBarSeverity.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("report", $"not saved: {ex.Message}");
            Show(ex is LinkedFolderException linked ? Loc.Instance.Format("Export_LinkedFolder", linked.Folder) : Loc.Instance.Format("Result_Error", ex.Message), InfoBarSeverity.Error);
        }
    }

    private void Show(string text, InfoBarSeverity severity)
    {
        StatusSeverity = severity;
        Status = text;
        Say(text);
    }
}
