using System.Windows;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>The checklist of an import: what the file would do on this PC, to tick or leave out, before the usual confirmation.</summary>
public partial class ImportWindow : FluentWindow
{
    public ImportWindow(ImportChecklist checklist)
    {
        InitializeComponent();
        DataContext = checklist;
        Services.TextScale.ApplyTo(this, Root);
        Loaded += (_, _) => DialogFit.ToWorkArea(this);
        Loaded += (_, _) => IconButtonNames.Apply(this);
        DialogFit.StopWhileScrolling(ContentScroll);
        System.Windows.Automation.AutomationProperties.SetName(ContentScroll, Loc.Instance["Import_Title"]);
        // Nothing to go on with: the list of what was left out is all there is, and the one button closes.
        if (checklist.IsEmpty) CancelButton.Content = Loc.Instance["Common_Close"];
        // The checklist comes first in the Tab order; the focus starts on a button, so Enter answers and a screen reader reads
        // the dialog from there.
        Loaded += (_, _) => (checklist.CanContinue ? ContinueButton : CancelButton).Focus();
    }

    private void Continue_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
