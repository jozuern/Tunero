using Optimizer.Core.Profiles;

namespace Optimizer.App.Services;

/// <summary>A usage profile's name in the UI language, for the window and the command line alike.</summary>
public static class ProfileNames
{
    public static string Of(UsageProfile profile) => Loc.Instance[$"Profile_{profile.Id}"];
}
