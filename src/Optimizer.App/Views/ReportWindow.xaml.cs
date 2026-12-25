using System.ComponentModel;
using System.Windows.Media;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>Shows what a report holds, then copies or saves it (<see cref="ReportViewModel"/>).</summary>
public partial class ReportWindow : FluentWindow
{
    private readonly ReportViewModel _vm;

    public ReportWindow(ReportViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        InitializeComponent();
        Title = vm.Title;
        TextScale.ApplyTo(this, Root);
        Loaded += (_, _) =>
        {
            IconButtonNames.Apply(this);
            DialogFit.ToWorkArea(this);
            // The button most people open the window for: Enter takes it, and a screen reader starts at the end of what is read.
            (vm.SaveIsMain ? SaveButton : CopyButton).Focus();
        };
        // Escape closes it, as the other dialogs: bubbling, so a control that uses the key itself has it first.
        KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Escape || e.Handled) return;
            e.Handled = true;
            Close();
        };
        vm.PropertyChanged += OnChanged;
        Closed += (_, _) => vm.PropertyChanged -= OnChanged;
        ShowForm();
        ShowPage();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportViewModel.Form)) ShowForm();
        if (e.PropertyName is nameof(ReportViewModel.Text) or nameof(ReportViewModel.Form)) ShowPage();
    }

    /// <summary>One accent button: what this form is usually wanted for.</summary>
    private void ShowForm()
    {
        SaveButton.Appearance = _vm.SaveIsMain ? ControlAppearance.Primary : ControlAppearance.Secondary;
        CopyButton.Appearance = _vm.SaveIsMain ? ControlAppearance.Secondary : ControlAppearance.Primary;
    }

    /// <summary>The web page as it reads: the same words, drawn by the window itself. Links stay text here; they work in the file.</summary>
    private void ShowPage()
    {
        if (!_vm.IsWebPage)
        {
            PageViewer.Document = null;
            ContentText.ScrollToHome();
            return;
        }
        Brush Of(string key) => (Brush)FindResource(key);
        PageViewer.Document = MarkdownFlow.Render(_vm.Text, Of("TextFillColorPrimaryBrush"), Of("TextFillColorSecondaryBrush"), Of("ControlFillColorDefaultBrush"), Of("DividerStrokeColorDefaultBrush"));
    }
}
