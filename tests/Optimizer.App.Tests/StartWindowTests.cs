using System.IO;
using Optimizer.App.Services;
using Optimizer.Core.Interop;
using Optimizer.Core.Platform;

namespace Optimizer.App.Tests;

/// <summary>
/// What a start shows before WPF draws anything: which starts have the small window, what is on it, and the message on a
/// Windows the app does not start on. The window itself is never opened here, only drawn into memory.
/// </summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class StartWindowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("tunero-start-").FullName;
    private readonly string _language = Loc.Instance.Language;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(_language);
        Directory.Delete(_folder, true);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(true, "--after-update")]
    [InlineData(true, "--installed-from", @"C:\Users\Test\Downloads\Tunero.exe")]
    [InlineData(true, "--perf", "times.txt")]
    [InlineData(false, "--uninstall")]
    [InlineData(false, "--apply", "changes.tunero.json")]
    [InlineData(false, "--undo-all")]
    [InlineData(false, "--report", "report.md")]
    [InlineData(false, "--screenshot", "page.png")]
    [InlineData(false, "--smoke", "smoke.txt")]
    public void OnlyAStartThatOpensTheWindowShowsIt(bool shown, params string[] args) => Assert.Equal(shown, StartWindow.Applies(args));

    private SplashLook Look(string? settings, params string[] args)
    {
        var file = Path.Combine(_folder, "settings.json");
        if (settings is not null) File.WriteAllText(file, settings);
        return StartWindow.Look(args, file, (key, language) => $"{key} {language}");
    }

    /// <summary>The language, theme and size of the window that follows, from the file the app itself writes.</summary>
    [Fact]
    public void ItLooksAsTheAppIsSetUp()
    {
        var saved = System.Text.Json.JsonSerializer.Serialize(new AppSettings { Language = "de", Theme = "Dark", TextSize = 130 });
        Assert.Equal(new SplashLook("Tunero", "Splash_Text de", true, 1.3), Look(saved));
        Assert.Equal(new SplashLook("Tunero", "Splash_Text en", false, 1.15), Look(saved, "--lang", "en", "--theme", "light", "--text-size", "115"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ not json")]
    [InlineData("[1]")]
    [InlineData("""{ "Language": 5, "Theme": null, "TextSize": "big" }""")]
    public void ASettingsFileThatCannotBeReadMeansTheDefaults(string? settings)
    {
        var look = Look(settings, "--theme", "Dark", "--text-size", "100");
        Assert.Equal(("Tunero", true, 1), (look.Title, look.Dark, look.TextScale));
    }

    /// <summary>Drawn in both themes and languages at the usual scalings: text is there, and the longer one still has its margin.</summary>
    [Theory]
    [InlineData("en", true, 1)]
    [InlineData("de", false, 1.25)]
    [InlineData("de", true, 2)]
    public void ItIsDrawnWithoutAWindow(string language, bool dark, double scale)
    {
        Loc.Instance.SetLanguage(language);
        var (width, height, pixels) = SplashWindow.Render(new SplashLook("Tunero", Loc.Instance["Splash_Text"], dark), scale);
        Assert.Equal((400 * scale, width * height * 4), (width, pixels.Length));
        int Colors(int fromX, int toX) => Enumerable.Range(0, height).SelectMany(y => Enumerable.Range(fromX, toX - fromX).Select(x => BitConverter.ToInt32(pixels, (y * width + x) * 4) & 0xFFFFFF)).Distinct().Count();
        Assert.True(Colors(0, width) > 5, "no text");
        var margin = (int)(16 * scale);
        Assert.Equal((1, 1), (Colors(0, margin), Colors(width - margin, width)));
    }

    private static BuildInfo Os(int build, string version, string product) => new(build, 1, version, "Core", product, CpuArchitecture.X64, false, null);

    [Theory]
    [InlineData(19045, "22H2", "Windows 10 Home", "Windows 10 22H2")]
    [InlineData(17763, "", "Windows 10 Pro", "Windows 10 (Build 17763)")]
    [InlineData(22631, "23H2", "Windows 10 Home", "Windows 11 23H2")]
    [InlineData(20348, "21H2", "Windows Server 2022 Standard", "Windows Server 2022 Standard")]
    public void WindowsIsCalledWhatPeopleKnow(int build, string version, string product, string name) => Assert.Equal(name, Os(build, version, product).Name);

    /// <summary>Which Windows is there, which one is needed and where to look; the address is one the app may open.</summary>
    [Theory]
    [InlineData("en", "https://support.microsoft.com/en-us/")]
    [InlineData("de", "https://support.microsoft.com/de-de/")]
    public void OnWindows10TheMessageLeadsToMicrosoftsCheck(string language, string address)
    {
        Loc.Instance.SetLanguage(language);
        var notice = OsGateNotice.For(OsGateResult.BlockedTooOld, Os(19045, "22H2", "Windows 10 Home"));
        Assert.Contains("Windows 11 25H2", notice.Text, StringComparison.Ordinal);
        Assert.Contains("Windows 10 22H2", notice.Text, StringComparison.Ordinal);
        Assert.EndsWith(Loc.Instance["Gate_Nothing"], notice.Text, StringComparison.Ordinal);
        Assert.Equal(Loc.Instance["Gate_OpenCheck"], notice.Button);
        Assert.StartsWith(address, notice.Target, StringComparison.Ordinal);
        Assert.True(DeElevatedLauncher.IsLink(notice.Target!));
    }

    [Fact]
    public void OnAnOlderWindows11ItLeadsToWindowsUpdate()
    {
        var notice = OsGateNotice.For(OsGateResult.BlockedTooOld, Os(22631, "23H2", "Windows 10 Home"));
        Assert.Contains("Windows 11 23H2", notice.Text, StringComparison.Ordinal);
        Assert.Equal((Loc.Instance["Gate_OpenUpdate"], "ms-settings:windowsupdate"), (notice.Button, notice.Target));
    }

    /// <summary>Microsoft's check is for Windows 10 PCs, and no update turns a server or an ARM64 PC into a PC Tunero runs on.</summary>
    [Fact]
    public void WithoutANextStepThereIsNoButton()
    {
        var server = OsGateNotice.For(OsGateResult.BlockedTooOld, Os(20348, "21H2", "Windows Server 2022 Standard"));
        Assert.Equal((null, null), (server.Button, server.Target));
        Assert.DoesNotContain(Loc.Instance["Gate_StepCheck"], server.Text, StringComparison.Ordinal);
        var arm = OsGateNotice.For(OsGateResult.BlockedArchitecture, Os(26200, "25H2", "Windows 10 Home"));
        Assert.Equal((Loc.Instance["Gate_Arch"], null, null), (arm.Text, arm.Button, arm.Target));
    }
}
