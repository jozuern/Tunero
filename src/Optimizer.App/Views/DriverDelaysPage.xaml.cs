using System.Windows.Controls;

namespace Optimizer.App.Views;

public partial class DriverDelaysPage : UserControl
{
    public DriverDelaysPage()
    {
        InitializeComponent();
        RowFocus.Keep(Table);
    }
}
