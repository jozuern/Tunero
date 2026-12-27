using System.ComponentModel;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Wpf.Ui.Controls;

namespace Optimizer.App.Views;

/// <summary>Shows a script, then copies or saves it (<see cref="ScriptViewModel"/>).</summary>
public partial class ScriptWindow : FluentWindow
{
    public ScriptWindow(ScriptViewModel vm)
    {
        DataContext = vm;
        InitializeComponent();
        Title = vm.Title;
        TextScale.ApplyTo(this, Root);
        Loaded += (_, _) =>
        {
            IconButtonNames.Apply(this);
            DialogFit.ToWorkArea(this);
            // Enter copies, what most people open the window for; with nothing to copy the choices above come first.
            if (!CopyButton.Focus()) PowerShell.Focus();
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
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScriptViewModel.Text)) ScriptText.ScrollToHome();
    }
}
