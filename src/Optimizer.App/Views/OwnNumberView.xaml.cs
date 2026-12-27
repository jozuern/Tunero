using System.Windows.Controls;

namespace Optimizer.App.Views;

public partial class OwnNumberView : UserControl
{
    public OwnNumberView()
    {
        InitializeComponent();
        // After a change Apply is off: the keyboard stays with the field and goes back to its box.
        RowFocus.KeepWithin([Field]);
    }
}
