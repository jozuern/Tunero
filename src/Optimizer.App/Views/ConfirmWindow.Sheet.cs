using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>The window as a <see cref="ChangeSheet"/>: its rows, the way from the question to the result, and its end.</summary>
public partial class ConfirmWindow
{
    /// <summary>The sheet that is open over the main window: the next question belongs to it.</summary>
    internal static ConfirmWindow? OpenSheet { get; private set; }

    /// <summary>
    /// Asks and stays open: the answer comes back while the window goes on with the sheet. The main window takes no input
    /// until this one is closed, as with every dialog; without a message loop of its own the changes run on as usual.
    /// </summary>
    internal Task<ConfirmResult?> AskAsync()
    {
        _answer = new TaskCompletionSource<ConfirmResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Show();
        _sheet!.Open();
        OpenSheet = this;
        if (Owner is not null && new WindowInteropHelper(Owner).Handle is var handle && handle != IntPtr.Zero)
        {
            _ownerOff = handle;
            EnableWindow(handle, false);
        }
        return _answer.Task;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        // Before this window goes: with its owner still off, Windows would bring another program to the front.
        if (_ownerOff != IntPtr.Zero) EnableWindow(_ownerOff, true);
        _ownerOff = IntPtr.Zero;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _progress?.Stop();
        if (OpenSheet == this) OpenSheet = null;
        if (_answer is null) return;
        _sheet!.NoteClosed();
        _answer.TrySetResult(null);
    }

    private void AttachSheet(ChangeSheet sheet, ConfirmRequest request)
    {
        LooksText.Text = sheet.Looks ?? "";
        LooksPanel.Visibility = sheet.Looks is null || NothingToDo.IsOpen ? Visibility.Collapsed : Visibility.Visible;
        GoneNote.Message = StillGone.Message = sheet.Gone ?? "";
        GoneNote.IsOpen = StillGone.IsOpen = sheet.Gone is not null;
        if (GoneNote.IsOpen) NoteBars.Visibility = Visibility.Visible;
        if (sheet.IsBatch) ShowRows(sheet, request);
        sheet.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(sheet.State): GoTo(sheet); break;
                case nameof(sheet.StopCommand): ShowStop(sheet); break;
                case nameof(sheet.Message): (MessageBar.Message, MessageBar.IsOpen) = (sheet.Message ?? "", sheet.Message is not null); break;
                // After an undo from here the result reads anew.
                case nameof(sheet.Outcome): ShowOutcome(sheet); break;
                default: break;
            }
        };
        sheet.CloseAsked += (_, _) => Close();
    }

    /// <summary>The rows with their ticks, in place of the names and the table of a question alone.</summary>
    private void ShowRows(ChangeSheet sheet, ConfirmRequest request)
    {
        ItemsPanel.Visibility = ShowChangesButton.Visibility = Visibility.Collapsed;
        ChangesHeader.Visibility = ColumnHeader.Visibility = ChangesSeparator.Visibility = ChangeList.Visibility = Visibility.Collapsed;
        RowsHead.Visibility = Visibility.Visible;
        FillRows(sheet);
        NameValuesButton(sheet);
        // Without a tick there is nothing to do, and nothing is done by Enter alone where a row asks something of its own.
        void Go()
        {
            if (request.Primary is null) ApplyButton.Content = sheet.Primary;
            ApplyButton.IsEnabled = _canApply && sheet.CanGo;
        }
        Go();
        sheet.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(sheet.CanGo) && sheet.IsQuestion) Go();
        };
        if (sheet.GoesWithoutTicks || sheet.Rows.Any(r => r.Asks is not null)) ApplyButton.IsDefault = false;
    }

    /// <summary>The texts are the first item, then every row under its heading.</summary>
    private void FillRows(ChangeSheet sheet)
    {
        // The values belong to the question: "now" and "new" are no longer true once a change is made, and the Changes page has them.
        if (!sheet.IsQuestion) sheet.ShowsValues = false;
        while (ContentList.Items.Count > 1) ContentList.Items.RemoveAt(ContentList.Items.Count - 1);
        string? group = null;
        foreach (var row in sheet.IsDone ? sheet.Results : sheet.Shown)
        {
            // "Only if you tick it" is about the ticks; what a setup turned on and took back stays apart to the end.
            var heading = sheet is { IsQuestion: false, Setup: null } ? null : row.Group is not null && sheet.IsDone && row.Mark == RowMark.Failed ? row.MarkText : row.Group;
            if (heading is not null && heading != group) ContentList.Items.Add(new SheetGroup(group = heading));
            ContentList.Items.Add(row);
        }
    }

    private void NameValuesButton(ChangeSheet sheet) => RowValuesButton.Content = Loc.Instance[sheet.ShowsValues ? "Sheet_HideValues" : "Sheet_ShowValues"];

    private void RowValues_Click(object sender, RoutedEventArgs e)
    {
        _sheet!.ShowsValues = !_sheet.ShowsValues;
        NameValuesButton(_sheet);
        DialogFit.ToWorkArea(this);
    }

    /// <summary>A click on the words of a row is a click on its check box, as in every list with ticks.</summary>
    private void Words_Click(object sender, MouseButtonEventArgs e)
    {
        if (_sheet is { IsQuestion: true } && _answer?.Task.IsCompleted != true && (sender as FrameworkElement)?.DataContext is SheetRow { Mark: RowMark.None } row) row.IsTicked = !row.IsTicked;
    }

    // ---------------- from the question to the result ----------------

    private void GoTo(ChangeSheet sheet)
    {
        if (sheet.IsRunning)
        {
            _progress = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher) { Interval = ShowProgressAfter };
            _progress.Tick += (_, _) => ShowProgress(sheet);
            _progress.Start();
        }
        else if (sheet.IsDone) ShowResult(sheet);
    }

    /// <summary>The changes are being made: also at once for the pictures of the developer switches.</summary>
    internal void ShowProgress(ChangeSheet sheet)
    {
        _progress?.Stop();
        if (!sheet.IsRunning || RunPanel.IsVisible) return;
        Title = TitleText.Text = sheet.RunningTitle;
        QuestionPanel.Visibility = Visibility.Collapsed;
        RunPanel.Visibility = Visibility.Visible;
        FillRows(sheet);
        ContentScroll.ScrollToTop();
        ApplyButton.Visibility = CancelButton.Visibility = Visibility.Collapsed;
        ShowStop(sheet);
        FooterText.Text = Loc.Instance["Sheet_Background"];
        // Enter and Esc were for the question.
        ApplyButton.IsDefault = CancelButton.IsCancel = false;
        if (StopButton.IsVisible) StopButton.Focus();
        else if (ContentScroll.Focusable) ContentScroll.Focus();
        // A line that comes and goes with a slow change must not make the window jump: from here on it only grows.
        UpdateLayout();
        KeepHeight(this, null);
        SizeChanged += KeepHeight;
        Announcer.Say(sheet.RunningTitle);
    }

    private void KeepHeight(object sender, SizeChangedEventArgs? e) => MinHeight = Math.Max(MinHeight, Math.Min(ActualHeight, MaxHeight));

    private void ShowStop(ChangeSheet sheet) => StopButton.Visibility = sheet is { IsRunning: true, StopCommand: not null } && RunPanel.IsVisible ? Visibility.Visible : Visibility.Collapsed;

    private void ShowResult(ChangeSheet sheet)
    {
        _progress?.Stop();
        SizeChanged -= KeepHeight;
        MinHeight = 0;
        QuestionPanel.Visibility = RunPanel.Visibility = TitleText.Visibility = Visibility.Collapsed;
        ResultHead.Visibility = ResultPanel.Visibility = Visibility.Visible;
        FillRows(sheet);
        ApplyButton.Visibility = CancelButton.Visibility = StopButton.Visibility = Visibility.Collapsed;
        ApplyButton.IsDefault = CancelButton.IsCancel = false;
        DoneButton.Visibility = Visibility.Visible;
        DoneButton.IsDefault = DoneButton.IsCancel = true;
        ShowOutcome(sheet);
        ContentScroll.ScrollToTop();
        UpdateLayout();
        DialogFit.ToWorkArea(this);
        DoneButton.Focus();
    }

    /// <summary>The result, and again after an undo from here.</summary>
    private void ShowOutcome(ChangeSheet sheet)
    {
        Title = sheet.Headline;
        var brush = sheet.IsGood ? "SystemFillColorSuccessBrush" : sheet.HasTrouble ? "SystemFillColorCautionBrush" : "TextFillColorSecondaryBrush";
        ResultGround.SetResourceReference(BackgroundProperty, brush);
        ResultMark.SetResourceReference(ForegroundProperty, brush);
        ResultMark.Symbol = sheet.IsGood ? SymbolRegular.Checkmark24 : sheet.HasTrouble ? SymbolRegular.Warning24 : SymbolRegular.Info24;
        // "Later" also says that waiting is fine: nobody has to stop working because of a setting.
        WaitBar.Message = sheet.WaitText is not { } wait ? "" : sheet.OffersRestart ? $"{wait}. {Loc.Instance["Sheet_WaitLater"]}" : $"{wait}.";
        WaitBar.IsOpen = sheet.WaitText is not null;
        var leaves = sheet.OffersRestart || sheet.OffersSignOut;
        LeaveButton.Content = Loc.Instance[sheet.OffersRestart ? "Restart_Now" : "SignOut_Now"];
        LeaveButton.Visibility = leaves ? Visibility.Visible : Visibility.Collapsed;
        DoneButton.Content = Loc.Instance[leaves ? "Sheet_Later" : sheet.HasTrouble ? "Common_Close" : "Sheet_Close"];
        DoneButton.Appearance = leaves ? ControlAppearance.Secondary : ControlAppearance.Primary;
        UndoAllButton.Visibility = sheet.ShowsUndo ? Visibility.Visible : Visibility.Collapsed;
        FooterText.Text = "";
        Announcer.Say(sheet.Outcome);
    }

    // ---------------- the buttons ----------------

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        // A question alone ends with its answer.
        if (_answer is null)
        {
            DialogResult = true;
            return;
        }
        ApplyButton.IsEnabled = CancelButton.IsEnabled = AntiCheatAck.IsEnabled = AllRows.IsEnabled = false;
        _answer.TrySetResult(new ConfirmResult(Acknowledged));
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        // A dialog that waits for its answer closes by itself (IsCancel).
        if (_answer is not null) Close();
    }

    private void Done_Click(object sender, RoutedEventArgs e) => Close();

    private void Leave_Click(object sender, RoutedEventArgs e)
    {
        if (_sheet is not { } sheet) return;
        (sheet.OffersRestart ? sheet.Restart : sheet.SignOut)?.Invoke();
    }

    /// <summary>The second press of a double click on "Change 5 settings" must not press the button that stands there with the result.</summary>
    private void Footer_Press(object sender, MouseButtonEventArgs e) => e.Handled = e.ClickCount > 1 && _answer is not null;

    /// <summary>Nor must a key that is held down.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.IsRepeat && e.Key is Key.Enter or Key.Space && _answer is not null) e.Handled = true;
        base.OnPreviewKeyDown(e);
    }

    /// <summary>The first tick of a list where nothing is decided by Enter alone, else the button Enter presses.</summary>
    private void FocusStart()
    {
        if (_sheet is not { IsBatch: true, IsQuestion: true } || ApplyButton.IsDefault) StartButton.Focus();
        else if (_sheet.OffersAll) AllRows.Focus();
        else if (ContentList.Items.OfType<SheetRow>().FirstOrDefault(r => r.CanTick) is { } row && ContentList.ItemContainerGenerator.ContainerFromItem(row) is FrameworkElement line)
            line.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        else CancelButton.Focus();
    }

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnableWindow(IntPtr window, [MarshalAs(UnmanagedType.Bool)] bool enable);
}
