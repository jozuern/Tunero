using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;
using Xunit;

namespace Optimizer.Core.Tests;

/// <summary>The sets of the simple view: one button turns several settings on for people who read only the title, so nothing in them may surprise.</summary>
public sealed class TweakSetTests
{
    private static readonly TweakCatalog Catalog = TweakCatalog.Current;

    public static TheoryData<string> Sets => [.. TweakSet.All.Select(s => s.Id)];

    [Fact]
    public void ThereAreFourInTheOrderOfThePage() =>
        Assert.Equal([TweakSet.Ads, TweakSet.Privacy, TweakSet.Calm, TweakSet.Games], TweakSet.All.Select(s => s.Id));

    [Theory]
    [MemberData(nameof(Sets))]
    public void EverySettingIsSafeAndCanBeTakenBack(string id)
    {
        var set = TweakSet.Find(id)!;
        Assert.InRange(set.Ids.Count(), 6, 12);
        foreach (var t in set.Ids.Select(i => Catalog.Get(i) ?? throw new Xunit.Sdk.XunitException($"no tweak {i}")))
        {
            Assert.True(t is { IsBatchSafe: true, Hidden: false } && t.EffectiveRisk == Risk.Safe && t.Reversibility == Reversibility.Reversible, t.Id);
            Assert.False(t.Restart, $"{t.Id} needs a restart");
        }
    }

    [Fact]
    public void ASettingStandsInOneSetOnce()
    {
        var ids = TweakSet.All.SelectMany(s => s.Ids).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
        Assert.All(ids, i => Assert.Contains(i, TweakSet.Of(i)!.Ids));
        Assert.Null(TweakSet.Of("security.vbsOff"));
    }

    /// <summary>One button turns them all on: none may keep another from being applied.</summary>
    [Theory]
    [MemberData(nameof(Sets))]
    public void WhatOneButtonTurnsOnGoesTogether(string id)
    {
        var tweaks = TweakSet.Find(id)!.Tweaks.Select(i => Catalog.Get(i)!).ToList();
        for (var i = 0; i < tweaks.Count; i++)
            for (var j = i + 1; j < tweaks.Count; j++)
                Assert.False(TargetOverlap.Conflict(tweaks[i], tweaks[j]), $"{tweaks[i].Id} and {tweaks[j].Id}");
    }

    /// <summary>Windows Home knows fewer of the policies: a set must not be nearly empty there.</summary>
    [Theory]
    [InlineData("Core")]
    [InlineData("Professional")]
    [InlineData("Enterprise")]
    public void EverySetHasSomethingToOfferOnEveryEdition(string edition)
    {
        var facts = new Facts().Set("os.build", 26300).Set("os.revision", 9974).Set("os.edition", edition).Set("ucpd.running", true).Set("arch", "x64");
        foreach (var set in TweakSet.All)
        {
            var here = set.Ids.Count(i => TweakEngine.AppliesTo(Catalog.Get(i)!, facts));
            Assert.True(here >= 5, $"{set.Id} on {edition}: {here}");
        }
    }

    [Theory]
    [MemberData(nameof(Sets))]
    public void TheTextsAreShortInBothLanguages(string id)
    {
        var set = TweakSet.Find(id)!;
        foreach (var lang in new[] { "en", "de" })
        {
            Assert.InRange(set.TitleIn(lang).Length, 5, 34);
            Assert.InRange(set.TextIn(lang).Length, 10, 70);
        }
        Assert.NotEqual(set.Title["en"], set.Title["de"]);
    }
}
