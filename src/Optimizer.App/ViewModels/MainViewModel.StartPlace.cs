namespace Optimizer.App.ViewModels;

public sealed partial class MainViewModel
{
    private void WatchStartTables()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CurrentPage) or nameof(ServicesTab)) OnPropertyChanged(nameof(OpenStartTable));
        };
        Startup.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartupViewModel.OpenTable)) OnPropertyChanged(nameof(OpenStartTable));
        };
    }

    /// <summary>The table of the place Startup that is open, on either of its two pages: what "More" checks with VirusTotal. Null on the boot times.</summary>
    public StartTable? OpenStartTable => CurrentPage != Page.Services ? Startup.OpenTable
        : ServicesTab == ServicesViewModel.TabTasks ? ServicesPage.TaskTable : ServicesPage.ServiceTable;
}
