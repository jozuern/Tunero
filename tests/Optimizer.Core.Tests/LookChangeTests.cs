using Optimizer.Core.Docs;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>Which changes make Windows look different (<see cref="LookChange"/>), and that none of the catalog is forgotten.</summary>
public class LookChangeTests
{
    private static TweakDefinition T(string id) => TweakCatalog.Current.Get(id) ?? throw new InvalidOperationException(id);

    [Fact]
    public void EveryEntryIsATweakOfTheCatalog() =>
        Assert.All(LookChange.Ids, id => Assert.NotNull(TweakCatalog.Current.Get(id)));

    [Fact]
    public void SeveralChangesNameEachPartOnceInAFixedOrder()
    {
        Assert.Equal([LookArea.Taskbar, LookArea.Start, LookArea.ContextMenu, LookArea.Explorer],
            LookChange.Of([T("explorer.compactView"), T("explorer.classicContextMenu"), T("personalize.startAllPins"), T("personalize.taskbarLeft"), T("personalize.clockSeconds")]));
        Assert.Empty(LookChange.Of([T("gpu.gameMode"), T("privacy.telemetryOff")]));
    }

    /// <summary>Setting a tweak back to the Windows default changes the same part again.</summary>
    [Fact]
    public void TheWindowsDefaultOfATweakLooksDifferentToo()
    {
        var back = WindowsDefaults.Build(TweakCatalog.Current.Visible.First(t => LookChange.Ids.Contains(t.Id) && WindowsDefaults.Offers(t)))!;
        Assert.NotEmpty(LookChange.Of(back));
    }

    /// <summary>
    /// A tweak whose everyday title names the taskbar, Start, a right-click menu or File Explorer is in the list or here,
    /// with the reason: a new one asks for a decision instead of surprising somebody.
    /// </summary>
    private static readonly Dictionary<string, string> LooksTheSame = new()
    {
        ["explorer.endTask"] = "an entry more in a menu nobody opens for it",
        ["explorer.preloadOff"] = "only when File Explorer is loaded",
        ["explorer.syncProviderNotificationsOff"] = "advertising that is not there most of the time",
        ["focus.startAccountNotificationsOff"] = "advertising that is not there most of the time",
        ["focus.taskbarFlashingOff"] = "a symbol that no longer flashes",
        ["privacy.webSearchOff"] = "other results, and only while somebody searches",
    };

    [Fact]
    public void ATweakThatNamesAPartOfWindowsIsInTheList()
    {
        string[] parts = ["taskbar", "Start menu", "right-click menu", "File Explorer", " Start"];
        var named = TweakCatalog.Current.Visible.Where(t => PlainTexts.Of(t.Id, "en") is { } p && parts.Any(x => p.Title.Contains(x, StringComparison.Ordinal))).Select(t => t.Id).ToList();
        Assert.True(named.Count > 20, $"only {named.Count} titles name a part of Windows");
        Assert.Empty(named.Except(LookChange.Ids).Except(LooksTheSame.Keys));
        Assert.Empty(LooksTheSame.Keys.Intersect(LookChange.Ids));
    }
}
