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

    public ReportViewModel(ReportInput input, ProblemInput problem, ReportForm form, IDialogs dialogs, bool programNames = false)
    {
        _input = input;
        _problem = problem;
        _dialogs = dialogs;
        _programNames = programNames;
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

    partial void OnFormChanged(ReportFormChoice value) => Build();
    partial void OnEnglishChanged(bool value) => Build();
    partial void OnProgramNamesChanged(bool value) => Build();

    private ReportOptions Options => new(Language, ProgramNames);

    private void Build()
    {
        Status = null;
        (_card, _picture) = (IsPicture ? ReportBuilder.Card(_input, Options) : null, null);
        OnPropertyChanged(nameof(Picture));
        OnPropertyChanged(nameof(PictureText));
        if (IsPicture) return;
        Text = Form.Form switch
        {
            ReportForm.Problem => ProblemReport.Write(_input, _problem, Language),
            ReportForm.Short => ReportShort.Write(ReportBuilder.Build(_input, Options)),
            _ => ReportMarkdown.Write(ReportBuilder.Build(_input, Options)),
        };
    }

    /// <summary>The bytes of the file: what the window shows, and for the web page the same report as HTML.</summary>
    internal byte[] FileContent() => Form.Form switch
    {
        ReportForm.WebPage => System.Text.Encoding.UTF8.GetBytes(ReportHtml.Write(ReportBuilder.Build(_input, Options))),
        ReportForm.Picture => Png(Picture),
        // Notepad and every forum read both line ends, older tools of Windows only this one.
        _ => System.Text.Encoding.UTF8.GetBytes(Text.ReplaceLineEndings("\r\n")),
    };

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

    [RelayCommand]
    private void Copy()
    {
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
            var content = FileContent();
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
