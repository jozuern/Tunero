using System.IO;
using System.Text.Json;
using Microsoft.Win32;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;

namespace Optimizer.App.Services;

/// <summary>Which starts show the small window of the first second (<see cref="SplashWindow"/>), and in which language and theme.</summary>
internal static class StartWindow
{
    /// <summary>
    /// The window for this start, or null. Only for a plain start that opens the main window: never for a command line
    /// run, a report or Windows' Uninstall button, nor on a Windows the app does not start on, whose message comes instead.
    /// </summary>
    /// <param name="text">A text of the resources in a language ("en" or "de").</param>
    public static SplashWindow? Show(string[] args, Func<string, string, string> text)
    {
        if (!Applies(args)) return null;
        var os = BuildInfo.Read();
        if (OsGateNotice.Blocks(OsGate.Evaluate(os.Build, os.NativeArchitecture))) return null;
        return SplashWindow.Show(() => Look(args, AppSettings.FilePath, text), offScreen: IsMeasured(args));
    }

    /// <summary>--perf measures the start as a user sees it, so it has this window too.</summary>
    internal static bool Applies(string[] args) => (SingleInstance.Applies(args) && !SingleInstance.IsUninstall(args)) || IsMeasured(args);

    private static bool IsMeasured(string[] args) => new App.CliArgs(args).Value("--perf") is not null;

    /// <summary>
    /// The settings file is read by hand here: only three values are needed, and the serializer's first use would take
    /// longer than drawing the window. A file that cannot be read means the defaults, as in <see cref="AppSettings.Load()"/>.
    /// </summary>
    internal static SplashLook Look(string[] args, string settingsFile, Func<string, string, string> text)
    {
        string? language = null, theme = null;
        var textSize = 0;
        try
        {
            if (File.Exists(settingsFile))
            {
                using var settings = JsonDocument.Parse(File.ReadAllBytes(settingsFile));
                language = Read(settings, nameof(AppSettings.Language)) is { ValueKind: JsonValueKind.String } l ? l.GetString() : null;
                theme = Read(settings, nameof(AppSettings.Theme)) is { ValueKind: JsonValueKind.String } t ? t.GetString() : null;
                textSize = Read(settings, nameof(AppSettings.TextSize)) is { ValueKind: JsonValueKind.Number } s && s.TryGetInt32(out var percent) ? percent : 0;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Said once, by the load that follows.
        }
        var cli = new App.CliArgs(args);
        language = cli.Value("--lang") ?? language ?? System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        theme = cli.Value("--theme") ?? theme;
        if (int.TryParse(cli.Value("--text-size"), out var asked)) textSize = asked;
        var dark = string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase) || (!string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) && WindowsIsDark());
        return new SplashLook("Tunero", text("Splash_Text", language == "de" ? "de" : "en"), dark, TextScale.For(textSize, TextScale.WindowsPercent(null)));
    }

    private static JsonElement? Read(JsonDocument settings, string name) =>
        settings.RootElement.ValueKind == JsonValueKind.Object && settings.RootElement.TryGetProperty(name, out var value) ? value : null;

    private static bool WindowsIsDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is 0;
    }
}
