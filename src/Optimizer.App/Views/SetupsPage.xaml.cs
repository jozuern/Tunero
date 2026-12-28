using System.Windows.Controls;

namespace Optimizer.App.Views;

public partial class SetupsPage : UserControl
{
    public SetupsPage()
    {
        InitializeComponent();
        RowFocus.Keep(OwnList);
        RowFocus.Keep(StarterList);
    }
}
