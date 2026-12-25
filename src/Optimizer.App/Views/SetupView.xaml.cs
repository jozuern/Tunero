using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Optimizer.App.Views;

public partial class SetupView : UserControl
{
    public SetupView()
    {
        InitializeComponent();
        // The largest picture in the file: left to itself, an image shows a smaller one stretched.
        Icon.Source = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/app.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth);
        // The screen covers the window: the keyboard starts on Install, not on a control under it.
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) Dispatcher.BeginInvoke(() => InstallButton.Focus(), DispatcherPriority.Input);
        };
    }

    private void StartMenu_Click(object sender, MouseButtonEventArgs e) => StartMenuBox.IsChecked = StartMenuBox.IsChecked != true;
}
