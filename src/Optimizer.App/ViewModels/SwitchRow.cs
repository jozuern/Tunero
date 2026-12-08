using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Network;
using Optimizer.Core.Tweaks;

namespace Optimizer.App.ViewModels;

/// <summary>A row with a switch that runs an engine tweak (startup entries, tasks, features). Same pattern as tweak rows.</summary>
public abstract partial class SwitchRow : ObservableObject
{
    private bool _switch;

    protected SwitchRow(bool isOn)
    {
        IsOn = isOn;
        _switch = isOn;
    }

    public bool IsOn { get; protected set; }

    private bool _canToggle = true;

    public bool CanToggle
    {
        get => _canToggle;
        protected set => SetProperty(ref _canToggle, value);
    }

    public bool SwitchState
    {
        get => _switch;
        set
        {
            if (value == _switch) return;
            _switch = value;
            OnPropertyChanged();
            if (value != IsOn) RunAsync(value).Forget("switch");
        }
    }

    private async Task RunAsync(bool on)
    {
        try
        {
            // Return from the binding setter before the confirmation opens: a modal dialog inside the setter keeps the
            // switch's click (and a screen reader's toggle call) waiting until the dialog closes.
            await Task.Yield();
            if (await ToggleAsync(on)) IsOn = on;
        }
        finally
        {
            _switch = IsOn;
            OnPropertyChanged(nameof(SwitchState));
        }
    }

    /// <summary>Returns true when the change was written.</summary>
    protected abstract Task<bool> ToggleAsync(bool on);
}
