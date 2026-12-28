using System.Text.RegularExpressions;
using Optimizer.Core.Apps;
using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings.Checks;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;
using Optimizer.Core.Tools;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>What every tweak and check means in everyday words (Data/plain.json, Docs/PlainTexts.cs).</summary>
public sealed partial class PlainTextTests
{
    /// <summary>
    /// Abbreviations a text may use: those people say themselves (PC, USB, PIN, SMS, KI and AI, MB, WLAN), the names of
    /// makers and keys, and the few that have no other word and stand on the box or in the menu somebody has to look for
    /// (SSD, BIOS, VPN, HDR, G-SYNC, DLSS, Resizable BAR). Everything else gets words.
    /// </summary>
    private static readonly HashSet<string> KnownShortWords =
        ["PC", "USB", "PIN", "SMS", "KI", "AI", "MB", "WLAN", "NVIDIA", "AMD", "F8", "SSD", "BIOS", "VPN", "HDR", "SYNC", "DLSS", "BAR"];

    /// <summary>The kinds of tweak built at run time: an id as the app builds it, and the entry with its words.</summary>
    private static readonly (string Id, string Entry)[] Built =
    [
        ("fix.refreshRate.DISPLAY1", "fix.refreshRate"),
        (RuntimeFixes.GpuPreferenceDoc, "fix.gpuPreference"), (RuntimeFixes.GpuPreferenceDoc + ".game-exe", "fix.gpuPreference"),
        ("fix.nvidiaGlobal", "fix.nvidiaGlobal"), ("fix.nvidiaFrameCap", "fix.nvidiaFrameCap"), ("fix.nvidiaGsyncSetup", "fix.nvidiaGsyncSetup"),
        ("fix.dlssModel", "fix.dlssModel"), ("fix.powerMode", "fix.powerMode"), ("fix.ethernetAuto.00000000-0000", "fix.ethernetAuto"),
        ("fix.leftovers", "fix.leftovers"),
        .. Enum.GetValues<LeftoverGroup>().Select(g => $"fix.leftovers.{g.ToString().ToLowerInvariant()}").Select(id => (id, id)),
        ("device.msi.gpu.pci-ven-10de", "device.msi"), (DeviceTweaks.MsiDoc, "device.msi"),
        ("device.affinity.gpu.pci-ven-10de", "device.affinity"), (DeviceTweaks.AffinityDoc, "device.affinity"),
        (DeviceTweaks.NvidiaGameId("game.exe"), "nvidia.game"), (DeviceTweaks.NvidiaGameDoc, "nvidia.game"),
        (NvidiaGameProfile.Doc + ".game-exe", "nvidia.gameProfile"),
        ("startup.off.runkey.a", "startup.off"), ("startup.on.runkey.a", "startup.on"),
        ("startup.off.startupfolder.a", "startup.off"), ("startup.on.startupfolder.a", "startup.on"),
        ("startup.off.logontask.a", "startup.off.logontask"), ("startup.on.logontask.a", "startup.on.logontask"),
        (StartupTweaks.ServiceChangeId("a", false), "startup.off.service"), (StartupTweaks.ServiceChangeId("a", true), "startup.on.service"),
        ("startup.off.shellextension.a", "startup.off.shellextension"), ("startup.on.shellextension.a", "startup.on.shellextension"),
        ("startup.off.imagehijack.a", "startup.off.imagehijack"),
        ("startup.delete.runkey.a", "startup.delete"), ("startup.delete.exploreraddon.a", "startup.delete.exploreraddon"),
        ("startup.delete.silentprocessexit.a", "startup.delete.silentprocessexit"),
        (ServiceManager.ChangeId("Spooler"), "service.start"),
        (OptionalFeatureAction.TweakId("NetFx3", true), "feature.on"), (OptionalFeatureAction.TweakId("NetFx3", false), "feature.off"),
        (OptionalFeatureAction.LegacyTweakId("SMB1Protocol", false), "feature.off"),
        ("capability.on.wmic", "capability.on"), ("capability.off.wmic", "capability.off"),
        ("priority.game-exe", "priority"), ("priority.remove.game-exe", "priority.remove"),
        .. Enum.GetValues<PowerChoiceKind>().SelectMany(k => new[] { true, false }.Select(battery => (PowerChoices.IdFor(k, battery), $"power.choice.{k.ToString().ToLowerInvariant()}"))),
        (BrokenUninstall.DocId + ".some-program", "program.entry"),
        (NewUserDefaults.Id, "newusers.copy"), (ReapplyTask.TweakId, "app.reapplyTask"),
    ];

    private static IEnumerable<string> Known =>
        TweakCatalog.Current.Tweaks.Select(t => t.Id).Concat(DocLint.RequiredDocIds()).Concat(Built.Select(b => b.Entry)).Concat(OfVariants).Distinct(StringComparer.Ordinal);

    /// <summary>Results that need other words than the rest of their check.</summary>
    private static readonly string[] OfVariants =
    [
        "A.unexpectedRestarts.once", "A.storageErrors.defect", "A.storageErrors.fileSystem", "A.storageErrors.timeouts",
        "P.protection.antivirus", "P.protection.firewall", "P.protection.uac", "P.protection.updates",
    ];

    [Fact]
    public void EveryTweakAndEveryCheckHasPlainWordsAndNothingElseDoes()
    {
        Assert.Empty(Known.Except(PlainTexts.Entries.Keys));
        Assert.Empty(PlainTexts.Entries.Keys.Except(Known));
    }

    [Fact]
    public void ATweakBuiltForThisPcHasTheWordsOfItsKind()
    {
        Assert.Empty(Built.Where(b => PlainTexts.Of(b.Id, "de") != PlainTexts.Entries[b.Entry].In("de")).Select(b => b.Id));
        // Setting a tweak back to the Windows default does the opposite of its words, and an unknown id has none.
        Assert.Null(PlainTexts.Of(WindowsDefaults.IdFor("privacy.advertisingIdOff"), "en"));
        Assert.Null(PlainTexts.Of("startup.runkey", "en"));
        Assert.Null(PlainTexts.Of("nothing", "en"));
        Assert.Null(PlainTexts.Of("", "en"));
    }

    /// <summary>
    /// "Can be a power cut" stood over seven shutdowns in a month: once, that is what it says; otherwise the number and what to
    /// do about it. No text shows a placeholder.
    /// </summary>
    [Fact]
    public void AResultHasTheWordsOfItsVariantAndItsNumbers()
    {
        static Findings.Finding Result(string? variant) => new()
        {
            Id = "A.unexpectedRestarts", Kind = Findings.FindingKind.Finding, Status = Findings.FindingStatus.Problem, Variant = variant, Params = new Dictionary<string, string> { ["count"] = "7" },
        };
        foreach (var lang in DocStore.Languages)
        {
            var often = PlainTexts.Of(Result("power"), lang)!;
            Assert.Contains("7", often.Notice, StringComparison.Ordinal);
            Assert.Equal(often, PlainTexts.Of(Result("stop"), lang));
            Assert.Equal(PlainTexts.Entries["A.unexpectedRestarts.once"].In(lang), PlainTexts.Of(Result("once"), lang));
            Assert.NotEqual(often.Notice, PlainTexts.Of(Result("once"), lang)!.Notice);
        }
        Assert.All(PlainTexts.Entries.Where(e => e.Key != "A.unexpectedRestarts"), e => Assert.All(e.Value.Title.Values.Concat(e.Value.Notice.Values), t => Assert.DoesNotContain("{{", t, StringComparison.Ordinal)));
    }

    [Fact]
    public void BothLanguagesAreThereAndFitTheRow()
    {
        var problems = new List<string>();
        foreach (var (id, entry) in PlainTexts.Entries)
            foreach (var (name, texts, max) in new[] { ("title", entry.Title, 60), ("notice", entry.Notice, 140) })
            {
                if (!texts.Keys.Order().SequenceEqual(["de", "en"])) problems.Add($"{id} {name}: languages {string.Join(", ", texts.Keys)}");
                foreach (var (lang, text) in texts)
                {
                    if (text.Length > max) problems.Add($"{id} {name} {lang}: {text.Length} characters");
                    if (text.Length == 0 || text != text.Trim() || text.Contains("  ", StringComparison.Ordinal)) problems.Add($"{id} {name} {lang}: empty or stray spaces");
                    if (name == "title" == text.EndsWith('.')) problems.Add($"{id} {name} {lang}: only a notice ends with a full stop");
                    if (char.IsLower(text[0])) problems.Add($"{id} {name} {lang}: starts with a small letter");
                }
            }
        Assert.Empty(problems);
    }

    /// <summary>Two rows with the same words cannot be told apart, and one that repeats the page's title explains nothing.</summary>
    [Fact]
    public void EveryTitleSaysSomethingOfItsOwn()
    {
        foreach (var lang in DocStore.Languages)
        {
            Assert.Empty(PlainTexts.Entries.GroupBy(e => e.Value.Title[lang], StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => $"{g.Key}: {string.Join(", ", g.Select(e => e.Key))}"));
            Assert.Empty(PlainTexts.Entries.Where(e => string.Equals(DocStore.Get(TweakCatalog.Current.Get(e.Key)?.DocId ?? e.Key, lang)?.Title, e.Value.Title[lang], StringComparison.OrdinalIgnoreCase)).Select(e => e.Key));
        }
    }

    /// <summary>The reader knows no registry, no policy and no abbreviation; the explanation page has them.</summary>
    [Fact]
    public void TheWordsAreEverydayWords()
    {
        var problems = new List<string>();
        foreach (var (id, entry) in PlainTexts.Entries)
            foreach (var text in entry.Title.Values.Concat(entry.Notice.Values))
            {
                problems.AddRange(ShortWord().Matches(text).Select(m => m.Value).Where(w => !KnownShortWords.Contains(w)).Select(w => $"{id}: {w}"));
                problems.AddRange(ExpertWord().Matches(text).Select(m => $"{id}: {m.Value}"));
            }
        Assert.Empty(problems);
        // The list stays as short as the texts need it.
        var used = PlainTexts.Entries.Values.SelectMany(e => e.Title.Values.Concat(e.Notice.Values)).SelectMany(t => ShortWord().Matches(t).Select(m => m.Value)).ToHashSet();
        Assert.Empty(KnownShortWords.Except(used));
    }

    [GeneratedRegex(@"\b[A-ZÄÖÜ][A-Z0-9ÄÖÜ]+(?=s?\b)")]
    private static partial Regex ShortWord();

    [GeneratedRegex(@"\\|\b(registry|registrierung\w*|reg_\w+|dword|hkey\w*|hklm|hkcu|key path|polic(y|ies)|\w*richtlinien?|telemetr\w*|kernel|daemon|latency|latenz|driver store|scheduler|cache|frame ?times?|frametimes?|fps|framerate|frame rates?|refresh[- ]rate)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExpertWord();
}
