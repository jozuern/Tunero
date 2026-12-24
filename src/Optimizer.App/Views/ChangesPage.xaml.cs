using System.Windows.Controls;

namespace Optimizer.App.Views;

public partial class ChangesPage : UserControl
{
    public ChangesPage()
    {
        InitializeComponent();
        RowFocus.Keep(ActiveList);
        // The picker turns into the running search and back, each step with other buttons.
        RowFocus.KeepWithin([Picker, RunningSearch]);
    }
}
