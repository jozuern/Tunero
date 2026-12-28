using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Backup;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>
/// Small question dialog. The last button is the primary (accent) one; the result is the clicked index, or -1. Keep the
/// body to one or two sentences: what cannot be taken back goes into <see cref="WithWarning"/>, side notes into
/// <see cref="WithDetails"/>.
/// </summary>
public partial class MessageWindow : FluentWindow
{
    // The footer's padding, the widest the dialog grows for long button labels, the space a button needs around its
    // label (padding, border) and the gap between two buttons.
    private const double FooterPadding = 24;
    private const double WidestDialog = 720;
    private static readonly Thickness ButtonPadding = new(16, 5, 16, 6);
    private const double ButtonChrome = 2 * 16 + 2;
    private const double ButtonGap = 8;

    public MessageWindow(string title, string body, params string[] buttons)
    {
        InitializeComponent();
        Loaded += (_, _) => IconButtonNames.Apply(this);
        Loaded += (_, _) => DialogFit.ToWorkArea(this);
        DialogFit.StopWhileScrolling(ContentScroll);
        System.Windows.Automation.AutomationProperties.SetName(ContentScroll, title);
        TitleText.Text = title;
        Title = title;
        BodyText.Text = body;
        // The order of a Windows 11 content dialog: the primary (accent) button first, then the secondary one, Cancel last.
        // The callers list them the other way round (Cancel first, primary last). The buttons share the footer in equal
        // columns when every label fits on one line that way; otherwise each takes the width of its label, so no label
        // wraps, and the primary one also takes what is left, so the row still spans the footer and starts in line with
        // the text above it. Labels too long even for that widen the dialog (up to WidestDialog), and only beyond
        // that share equal columns and wrap. Every button keeps the height of the tallest.
        var widths = buttons.Select(b => LabelWidth(b) + ButtonChrome).ToList();
        // n buttons have n - 1 gaps between them.
        var row = widths.Sum() + (buttons.Length - 1) * ButtonGap;
        if (row > Width - 2 * FooterPadding)
            Width = Math.Min(WidestDialog, Math.Ceiling(row + 2 * FooterPadding));
        var footerWidth = Width - 2 * FooterPadding;
        // An equal column holds its button and up to a whole gap (4 px on each inner side).
        var equal = buttons.Length * (widths.Max() + ButtonGap) <= footerWidth || row > footerWidth;
        var wrap = row > footerWidth;
        for (var c = 0; c < buttons.Length; c++)
            Buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = equal || c == 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;
            var primary = i == buttons.Length - 1;
            var column = buttons.Length - 1 - i;
            // A wrapping label breaks between words only: its column is at least as wide as its longest word
            // ("Wiederherstellungspunkt"), and the other columns share the rest.
            if (wrap) Buttons.ColumnDefinitions[column].MinWidth = buttons[i].Split(' ').Max(LabelWidth) + ButtonChrome + ButtonGap;
            var b = new Wpf.Ui.Controls.Button
            {
                Content = wrap ? new System.Windows.Controls.TextBlock { Text = buttons[i], TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } : buttons[i],
                HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                VerticalAlignment = System.Windows.VerticalAlignment.Stretch,
                MinWidth = 96,
                Padding = ButtonPadding,
                Margin = new Thickness(column == 0 ? 0 : 4, 0, column == buttons.Length - 1 ? 0 : 4, 0),
                Appearance = primary ? Wpf.Ui.Controls.ControlAppearance.Primary : Wpf.Ui.Controls.ControlAppearance.Secondary,
            };
            Grid.SetColumn(b, column);
            b.Click += (_, _) =>
            {
                Result = index;
                DialogResult = true;
            };
            // In the order on screen, the primary button first: Tab follows the order of the children, not the columns,
            // so it ran from Cancel on the right to the left.
            Buttons.Children.Insert(0, b);
        }
        // After the button row decided the width: that width is in the units of the content, which the text size scales.
        Services.TextScale.ApplyTo(this, Root);
        // A button has the focus from the start, so Enter and Space answer and a screen reader lands on a choice. Not
        // IsDefault: a question that removes something (WithSafeFocus) must not take Enter from elsewhere either.
        Loaded += (_, _) =>
        {
            if (_question is null)
            {
                FocusedButton?.Focus();
                return;
            }
            InputBox.Focus();
            // After the focus: WPF-UI's box puts the caret at the end as it takes it, and the selection was gone.
            InputBox.SelectAll();
        };
        // Escape closes the dialog like the window's close button: no choice made (-1).
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            e.Handled = true;
            DialogResult = false;
        };
    }

    public int Result { get; private set; } = -1;

    private bool _safeFocus;

    /// <summary>
    /// The button that has the focus when the dialog opens: the primary one (first on screen), or with
    /// <see cref="WithSafeFocus"/> Cancel (last on screen), so Enter does not take what removes or risks something.
    /// </summary>
    internal Wpf.Ui.Controls.Button? FocusedButton =>
        (_safeFocus ? Buttons.Children.Cast<UIElement>().LastOrDefault() : Buttons.Children.Cast<UIElement>().FirstOrDefault()) as Wpf.Ui.Controls.Button;

    /// <summary>For a question whose primary choice removes or risks something: Cancel has the focus, not the primary button.</summary>
    public MessageWindow WithSafeFocus()
    {
        _safeFocus = true;
        return this;
    }

    /// <summary>A warning bar under the text, for what cannot be taken back.</summary>
    public MessageWindow WithWarning(string title, string message)
    {
        WarningBar.Title = title;
        WarningBar.Message = message;
        WarningBar.IsOpen = true;
        return this;
    }

    /// <summary>Side notes in small secondary text under the rest, such as what stays on the PC.</summary>
    public MessageWindow WithDetails(string text)
    {
        DetailsText.Text = text;
        DetailsText.Visibility = Visibility.Visible;
        return this;
    }

    private NameQuestion? _question;

    /// <summary>What is typed in the box of <see cref="WithInput"/>.</summary>
    internal string Input => InputBox.Text;

    /// <summary>
    /// A box for a name: it has the focus with the name selected, Enter answers from it, and the primary button is off while the
    /// name cannot be taken.
    /// </summary>
    public MessageWindow WithInput(NameQuestion question)
    {
        _question = question;
        InputArea.Visibility = Visibility.Visible;
        if (BodyText.Text.Length == 0) BodyText.Visibility = Visibility.Collapsed;
        else InputArea.Margin = new Thickness(0, 16, 0, 0);
        InputLabel.Text = question.Label;
        InputBox.MaxLength = Optimizer.Core.Setups.Setup.MaxNameLength;
        InputBox.TextChanged += (_, _) => Judge();
        InputBox.Text = question.Name;
        Judge();
        InputBox.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || Primary is not { IsEnabled: true }) return;
            e.Handled = true;
            Result = Buttons.Children.Count - 1;
            DialogResult = true;
        };
        return this;

        void Judge()
        {
            var check = question.Check(InputBox.Text);
            InputNote.Text = check.Note ?? "";
            if (Primary is { } primary) primary.IsEnabled = check.Allowed;
        }
    }

    private Wpf.Ui.Controls.Button? Primary => Buttons.Children.Cast<UIElement>().FirstOrDefault() as Wpf.Ui.Controls.Button;

    /// <summary>A link under the text to read more before the answer (it opens the browser); the question stays open.</summary>
    public MessageWindow WithLink(DialogLink link)
    {
        MoreLink.Content = link.Text;
        MoreLink.Visibility = Visibility.Visible;
        MoreLink.Click += (_, _) => link.Open();
        return this;
    }

    // Width of a button label in the body font, to decide whether the buttons fit in equal columns.
    private double LabelWidth(string text) =>
        new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Variable Text"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            14, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip).WidthIncludingTrailingWhitespace;

    public static int Show(Window? owner, string title, string body, params string[] buttons) =>
        Show(owner, new MessageWindow(title, body, buttons));

    public static int Show(Window? owner, MessageWindow w)
    {
        w.Owner = owner;
        return w.ShowDialog() == true ? w.Result : -1;
    }
}

/// <summary>IDialogs implementation for the view model.</summary>
/// <param name="documentsFolder">Where the file dialogs open: the signed-in user's Documents (null: this process's own).</param>
public sealed class Dialogs(Func<string?>? documentsFolder = null) : IDialogs
{
    /// <summary>The window in front: the sheet of a change that runs, else the main one.</summary>
    private static Window? Owner => ConfirmWindow.OpenSheet ?? Application.Current.MainWindow;

    private string StartFolder => documentsFolder?.Invoke() ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public ConfirmResult? ConfirmApply(ConfirmRequest request)
    {
        var w = new ConfirmWindow(request) { Owner = Owner };
        return w.ShowDialog() == true ? new ConfirmResult(w.Acknowledged) : null;
    }

    public Task<ConfirmResult?> AskInSheetAsync(ConfirmRequest request) =>
        request.Sheet is null ? Task.FromResult(ConfirmApply(request)) : new ConfirmWindow(request) { Owner = Owner }.AskAsync();

    public RestorePointChoice AskRestorePoint(bool protectionOn) =>
        MessageWindow.Show(Owner, RestorePointDialog(protectionOn)) switch
        {
            2 => RestorePointChoice.Enable,
            1 => RestorePointChoice.Continue,
            _ => RestorePointChoice.Cancel,
        };

    /// <summary>
    /// No restore point came of it (also rendered by the --message-shot developer switch). With System Protection off the
    /// question offers to turn it on; with it on, Windows refused to create one, and only Continue and Cancel are left.
    /// </summary>
    public static MessageWindow RestorePointDialog(bool protectionOn) => protectionOn
        ? new MessageWindow(Loc.Instance["Rp_FailedTitle"], Loc.Instance["Rp_FailedText"], Loc.Instance["Confirm_Cancel"], Loc.Instance["Rp_Continue"])
        : new MessageWindow(Loc.Instance["Rp_AskTitle"], Loc.Instance["Rp_AskText"], Loc.Instance["Confirm_Cancel"], Loc.Instance["Rp_Continue"], Loc.Instance["Rp_Enable"]);

    public bool ConfirmExpertMode() => MessageWindow.Show(Owner, ExpertDialog()) == 1;

    /// <summary>The Expert mode question (also rendered by the --message-shot developer switch). Cancel has the focus.</summary>
    public static MessageWindow ExpertDialog() =>
        new MessageWindow(Loc.Instance["Expert_ConfirmTitle"], Loc.Instance["Expert_ConfirmText"], Loc.Instance["Confirm_Cancel"], Loc.Instance["Expert_ConfirmButton"])
            .WithWarning(Loc.Instance["Expert_ConfirmWarningTitle"], Loc.Instance["Expert_ConfirmWarning"])
            .WithSafeFocus();

    public bool Ask(string title, string text, string primary, bool focusPrimary = false, DialogLink? link = null)
    {
        var dialog = new MessageWindow(title, text, Loc.Instance["Confirm_Cancel"], primary);
        if (link is not null) dialog.WithLink(link);
        return MessageWindow.Show(Owner, focusPrimary ? dialog : dialog.WithSafeFocus()) == 1;
    }

    public string? AskName(NameQuestion question)
    {
        var dialog = NameDialog(question);
        return MessageWindow.Show(Owner, dialog) == 1 ? dialog.Input : null;
    }

    /// <summary>The question for a name (also rendered by the --message-shot developer switch).</summary>
    public static MessageWindow NameDialog(NameQuestion question) =>
        new MessageWindow(question.Title, question.Text ?? "", Loc.Instance["Confirm_Cancel"], question.Primary).WithInput(question);

    public void ShowReport(ReportViewModel report) => new ReportWindow(report) { Owner = Owner }.ShowDialog();

    public void ShowScript(ScriptViewModel script) => new ScriptWindow(script) { Owner = Owner }.ShowDialog();

    public string? PickSaveFile(string defaultName, string filterName, string extension, string? folder = null, string? title = null)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = title ?? "",
            FileName = defaultName,
            Filter = $"{filterName} (*{extension})|*{extension}",
            DefaultExt = extension,
            AddExtension = true,
            OverwritePrompt = true,
            InitialDirectory = folder ?? StartFolder,
        };
        // Over the window it was opened from: the report window is one of its own.
        var owner = Application.Current.Windows.OfType<ReportWindow>().FirstOrDefault(w => w.IsVisible) ?? Owner;
        return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
    }

    public string? PickOpenFile(string filterName, string extension)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = $"{filterName} (*{extension})|*{extension}",
            CheckFileExists = true,
            InitialDirectory = StartFolder,
        };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }

    public bool PickImport(ViewModels.ImportChecklist checklist) => new ImportWindow(checklist) { Owner = Owner }.ShowDialog() == true;

    public UninstallChoice ConfirmUninstall(BackupCounts backups, string dataFolder, bool pawnIoInstalled)
    {
        var dialog = UninstallDialog(backups, dataFolder, pawnIoInstalled);
        if (backups.Own == 0)
            return MessageWindow.Show(Owner, dialog) == 1 ? UninstallChoice.Keep : UninstallChoice.Cancel;
        return MessageWindow.Show(Owner, dialog) switch
        {
            2 => UninstallChoice.UndoFirst,
            1 => UninstallChoice.Keep,
            _ => UninstallChoice.Cancel,
        };
    }

    /// <summary>
    /// The uninstall question: what goes in one sentence, the backups that go with the data folder as a warning
    /// (<see cref="UninstallWarning"/>), what stays as details (the PawnIO driver only when it is on the PC). Buttons: Cancel, Uninstall, and with
    /// active changes Undo and uninstall (primary); Cancel has the focus, since the data folder goes. Also rendered by the
    /// --message-shot developer switch.
    /// </summary>
    public static MessageWindow UninstallDialog(BackupCounts backups, string dataFolder, bool pawnIoInstalled)
    {
        // Undo reaches only this account's changes: without any, the button would do nothing.
        var dialog = backups.Own == 0
            ? new MessageWindow(Loc.Instance["Uninstall_Title"], Loc.Instance["Uninstall_Text"], Loc.Instance["Confirm_Cancel"], Loc.Instance["Uninstall_Button"])
            : new MessageWindow(Loc.Instance["Uninstall_Title"], Loc.Instance["Uninstall_Text"],
                    Loc.Instance["Confirm_Cancel"], Loc.Instance["Uninstall_Keep"], Loc.Instance["Uninstall_UndoFirst"]);
        if (UninstallWarning(backups) is var (title, text)) dialog.WithWarning(title, text);
        return dialog.WithDetails(UninstallDetails(dataFolder, pawnIoInstalled)).WithSafeFocus();
    }

    /// <summary>
    /// What cannot be undone after the uninstall, a line for each kind there is: this account's active changes, the changes
    /// of other Windows accounts and the backups Tunero cannot read. Null without any backup.
    /// </summary>
    internal static (string Title, string Text)? UninstallWarning(BackupCounts backups)
    {
        var lines = new List<string>();
        if (backups.Own > 0) lines.Add(Loc.Instance["Uninstall_Warning"]);
        if (backups.OtherAccounts > 0) lines.Add(Loc.Instance.Format("Uninstall_WarningOthers", backups.OtherAccounts, AccountNames(backups)));
        if (backups.Unreadable > 0) lines.Add(Loc.Instance.Format("Uninstall_WarningUnreadable", backups.Unreadable, UnreadableNames(backups)));
        if (lines.Count == 0) return null;
        return (backups.Own > 0 ? Loc.Instance.Format("Uninstall_WarningTitle", backups.Own) : Loc.Instance["Uninstall_WarningBackups"], string.Join("\n", lines));
    }

    /// <summary>"Anna (9), Ben (2)": the accounts by the name people see at sign-in, without the PC's or the domain's.</summary>
    private static string AccountNames(BackupCounts backups) => Short(backups.Accounts, a =>
        $"{(a.Name is { } name ? name[(name.LastIndexOf('\\') + 1)..] : Loc.Instance["Uninstall_UnknownAccount"])} ({a.Count})");

    /// <summary>The changes behind the unreadable files, as the Changes page names them; a file no tweak of this version belongs to by its name.</summary>
    private static string UnreadableNames(BackupCounts backups) => Short(backups.UnreadableFiles, u =>
        TweakCatalog.Current.Get(u.TweakId) is { } t ? ChangeRunner.TitleOf(t, Loc.Instance.Language) : System.IO.Path.GetFileName(u.File));

    /// <summary>The first five names, then how many more there are: a warning, not a list to scroll.</summary>
    private static string Short<T>(IReadOnlyList<T> items, Func<T, string> name)
    {
        const int shown = 5;
        var names = string.Join(", ", items.Take(shown).Select(name));
        return items.Count > shown ? Loc.Instance.Format("Activity_AndMore", names, items.Count - shown) : names;
    }

    /// <summary>
    /// The data folder, which goes with the app, on a line of its own and first: under "Stays on the PC" it read as one more
    /// thing that stays. Then what does stay, with the PawnIO driver only when it is installed (an option of the Performance page).
    /// </summary>
    internal static string UninstallDetails(string dataFolder, bool pawnIoInstalled) =>
        Loc.Instance.Format("Uninstall_DataFolder", dataFolder) + "\n"
        + Loc.Instance["Uninstall_Details"] + (pawnIoInstalled ? " " + Loc.Instance["Uninstall_DetailsPawnIo"] : "");
}
