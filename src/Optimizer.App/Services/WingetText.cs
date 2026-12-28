using Optimizer.Core.Apps;

namespace Optimizer.App.Services;

/// <summary>
/// What a run of winget that failed says to the person: a missing connection in words, with the way to the page that helps, and
/// winget's code or its own line for everything else.
/// </summary>
internal static class WingetText
{
    /// <param name="key">The text for any other code, which it takes as {0}: "Install failed (winget code {0}).".</param>
    public static string Failed(string key, int code) =>
        Winget.IsNoConnection(code) ? NoConnection : Loc.Instance.Format(key, $"0x{code:X8}");

    /// <param name="key">The text for any other error, which takes its message as {0}.</param>
    public static string Failed(string key, Exception error) =>
        error is WingetException { NoConnection: true } ? NoConnection : Loc.Instance.Format(key, error.Message);

    public static string NoConnection => Loc.Instance["Apps_NoConnection"];
}
