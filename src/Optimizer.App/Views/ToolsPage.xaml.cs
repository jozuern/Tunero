using System.Windows.Controls;

namespace Optimizer.App.Views;

public partial class ToolsPage : UserControl
{
    public ToolsPage()
    {
        InitializeComponent();
        RowFocus.Keep(PowerList);
    }
}
