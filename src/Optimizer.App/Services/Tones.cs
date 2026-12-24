using System.Media;

namespace Optimizer.App.Services;

/// <summary>
/// Windows' own notification sound, once or several times: what somebody hears who sees only the game. Silent when the
/// user's sound scheme has none.
/// </summary>
internal static class Tones
{
    /// <summary>Between two tones: a new one cuts off the one before.</summary>
    private static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(600);

    public static async Task PlayAsync(int count)
    {
        for (var i = 0; i < count; i++)
        {
            if (i > 0) await Task.Delay(Gap);
            SystemSounds.Asterisk.Play();
        }
    }
}
