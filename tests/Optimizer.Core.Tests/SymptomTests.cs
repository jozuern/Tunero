using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>The symptoms of "What do you notice?" (Data/symptoms.json).</summary>
public sealed class SymptomTests
{
    private static readonly CatalogData C = CatalogData.Current;

    private static readonly string[] Effects = [Effect.Fps, Effect.Lows, Effect.Latency, Effect.Stutter, Effect.Stability, Effect.Input];

    [Fact]
    public void EverySymptomIsCompleteAndLeadsToThingsThatExist()
    {
        Assert.True(C.Symptoms.Symptoms.Count >= 8);
        Assert.Equal(C.Symptoms.Symptoms.Count, C.Symptoms.Symptoms.Select(s => s.Id).Distinct().Count());
        var tweaks = TweakCatalog.Load();
        var wrong = new List<string>();
        foreach (var s in C.Symptoms.Symptoms)
        {
            foreach (var lang in DocStore.Languages)
                if (s.Title.GetValueOrDefault(lang) is not { Length: > 0 and <= 45 } || s.Sentence.GetValueOrDefault(lang) is not { Length: > 0 }) wrong.Add($"{s.Id}: text in {lang}");
            foreach (var lang in DocStore.Languages)
                if (s.Examples.GetValueOrDefault(lang) is not { Length: > 0 and <= 60 }) wrong.Add($"{s.Id}: examples in {lang}");
            if (s.Keywords.Count == 0) wrong.Add($"{s.Id}: no keywords");
            if (C.Symptoms.Groups.All(g => g.Id != s.Group)) wrong.Add($"{s.Id}: no group {s.Group}");
            if (s.Steps.Count < 3) wrong.Add($"{s.Id}: too few steps");
            if (s.Steps.Select(x => (x.Kind, x.Id)).Distinct().Count() != s.Steps.Count) wrong.Add($"{s.Id}: a step twice");
            wrong.AddRange(s.Steps.Where(x => x.Effects.Count > 0 && (x.Kind != SymptomStepKind.Check || x.Effects.Except(Effects).Any())).Select(x => $"{s.Id}: effects of {x.Id}"));
            wrong.AddRange(s.Steps.Where(x => x.Device is not null && x.Id != Findings.Checks.ProblemDeviceCheck.Id).Select(x => $"{s.Id}: device of {x.Id}"));
            foreach (var step in s.Steps)
            {
                var known = step.Kind switch
                {
                    SymptomStepKind.Check => DocStore.Get(step.Id, "en") is not null && step.Id[1] is '.' or >= '0' and <= '9',
                    SymptomStepKind.Tweak => tweaks.Get(step.Id) is not null,
                    SymptomStepKind.TweakGroup => TweakSections.All.Any(x => x.Key == step.Id) || TweakSections.Contains(step.Id),
                    SymptomStepKind.TweakSet => TweakSet.Find(step.Id) is not null,
                    SymptomStepKind.Advice => C.Symptoms.AdviceOf(step.Id) is not null,
                    SymptomStepKind.Windows => C.WindowsSettings.Settings.Any(x => x.Id == step.Id),
                    // The app's own tests know its pages and cards.
                    _ => true,
                };
                if (!known) wrong.Add($"{s.Id}: no {step.Kind} {step.Id}");
            }
        }
        Assert.Empty(wrong);
    }

    /// <summary>Every heading stands over something, and every advice is said somewhere, in both languages, with the page it is from.</summary>
    [Fact]
    public void EveryGroupAndEveryAdviceIsUsedAndComplete()
    {
        Assert.Equal(["annoying", "crashes", "games", "internet", "picture", "slow"], C.Symptoms.Groups.Select(g => g.Id).Order());
        Assert.Empty(C.Symptoms.Groups.Select(g => g.Id).Except(C.Symptoms.Symptoms.Select(s => s.Group)));
        Assert.All(C.Symptoms.Groups, g => Assert.All(DocStore.Languages, lang => Assert.InRange(g.Title[lang].Length, 1, 40)));

        var used = C.Symptoms.Symptoms.SelectMany(s => s.Steps).Where(s => s.Kind == SymptomStepKind.Advice).Select(s => s.Id).ToHashSet();
        Assert.Equal(C.Symptoms.Advice.Select(a => a.Id).Order(), used.Order());
        foreach (var a in C.Symptoms.Advice)
        {
            Assert.All(DocStore.Languages, lang => Assert.True(a.Title[lang].Length is > 0 and <= 60 && !a.Title[lang].EndsWith('.') && a.Text[lang].Length is > 0 and <= 140, $"{a.Id} in {lang}"));
            Assert.StartsWith("https://", a.Source);
            Assert.StartsWith("https://", a.AlsoFrom ?? a.Source);
            Assert.True(a.Settings is null || System.Text.RegularExpressions.Regex.IsMatch(a.Settings, "^ms-settings:[a-z-]+$"), a.Id);
            Assert.False(a.Settings is not null && a.Page is not null, a.Id);
        }
    }

    /// <summary>
    /// "Games stutter" began with five cards of the same weight, and nobody knew where to start: every symptom begins with
    /// something that costs nothing and can be done now. The games come first only for who plays.
    /// </summary>
    [Fact]
    public void EverySymptomBeginsWithSomethingToDoNow()
    {
        Assert.All(C.Symptoms.Symptoms, s => Assert.Contains(s.Steps, x => x.In == SymptomPart.First));
        Assert.Equal(SymptomGroup.Games, C.Symptoms.GroupsFor(laptop: true, gaming: true)[0].Id);
        Assert.Equal(SymptomGroup.Games, C.Symptoms.GroupsFor(laptop: true, gaming: false)[^1].Id);
    }

    /// <summary>A step stands in the part of its kind unless the data says otherwise; a check has none, its result comes before all of them.</summary>
    [Fact]
    public void EveryStepHasItsPart()
    {
        Assert.Null(new SymptomStep { Id = "x", Kind = SymptomStepKind.Check }.In);
        Assert.Equal(SymptomPart.First, new SymptomStep { Id = "x", Kind = SymptomStepKind.Advice }.In);
        Assert.Equal(SymptomPart.Change, new SymptomStep { Id = "x", Kind = SymptomStepKind.TweakGroup }.In);
        Assert.Equal(SymptomPart.Change, new SymptomStep { Id = "x", Kind = SymptomStepKind.TweakSet }.In);
        Assert.Equal(SymptomPart.Measure, new SymptomStep { Id = "x", Kind = SymptomStepKind.Test }.In);
        Assert.Equal(SymptomPart.Later, new SymptomStep { Id = "x", Kind = SymptomStepKind.Tool, Part = SymptomPart.Later }.In);
        // Named although it changes nothing: a check has no part, and a tweak is always something Tunero can change.
        Assert.Empty(C.Symptoms.Symptoms.SelectMany(s => s.Steps.Where(x => x.Part is not null && (x.In != x.Part || x.Part == SymptomPart.Change)).Select(x => $"{s.Id}: {x.Id}")));
    }

    /// <summary>The app shows what has to do with a symptom; which of it is the cause it cannot know.</summary>
    [Fact]
    public void NoSymptomNamesACause()
    {
        var claims = C.Symptoms.Symptoms.SelectMany(s => s.Sentence.Values).Where(t => new[] { "because", "cause", "the reason", "depends", " weil ", "der Grund", "liegt an", "verursach", "hängt " }.Any(w => t.Contains(w, StringComparison.OrdinalIgnoreCase)));
        Assert.Empty(claims);
    }

    /// <summary>
    /// What answers the question comes first where the reader looks closer: "Games stutter" offered the benchmark, not the
    /// recording that says how often it stuttered and what happened at the same time.
    /// </summary>
    [Theory]
    [InlineData("gamesStutter", "Play_Title")]
    [InlineData("lowFrameRate", "Play_Title")]
    [InlineData("crashes", "Health_Days")]
    [InlineData("loudOrHot", "Sensors_Live")]
    [InlineData("slowPc", "Slow_Title")]
    [InlineData("batteryEmptiesFast", "Health_Battery")]
    [InlineData("noInternet", "Net_Check")]
    [InlineData("soundCrackles", "Delays_Title")]
    [InlineData("sinceChange", "Culprit_Title")]
    public void TheCardThatAnswersComesFirst(string symptom, string card) =>
        Assert.Equal(card, C.Symptoms.Symptoms.Single(s => s.Id == symptom).Steps.First(s => s.In == SymptomPart.Measure).Id);

    /// <summary>"Start the check, then play": no help for a PC without games that shuts down by itself.</summary>
    [Fact]
    public void OnlySymptomsOfGamesAskToPlay()
    {
        string[] games = [.. C.Symptoms.Symptoms.Where(s => s.Group == SymptomGroup.Games).Select(s => s.Id)], play = ["Play_Title", "Bench_Title", "Throttle_Title"];
        Assert.Empty(C.Symptoms.Symptoms.Where(s => !games.Contains(s.Id)).SelectMany(s => s.Steps.Where(x => play.Contains(x.Id)).Select(x => $"{s.Id}: {x.Id}")));
    }

    [Fact]
    public void ADesktopGetsNoBatterySymptom()
    {
        Assert.Contains(C.Symptoms.For(laptop: true), s => s.Id == "batteryEmptiesFast");
        Assert.DoesNotContain(C.Symptoms.For(laptop: false), s => s.LaptopOnly);
    }

    /// <summary>The rules for text in the window count for the data too.</summary>
    [Fact]
    public void TheTextsFollowTheTypographyRules()
    {
        var texts = C.Symptoms.Symptoms.SelectMany(s => s.Title.Values.Concat(s.Examples.Values).Concat(s.Sentence.Values))
            .Concat(C.Symptoms.Groups.SelectMany(g => g.Title.Values)).Concat(C.Symptoms.Advice.SelectMany(a => a.Title.Values.Concat(a.Text.Values))).ToList();
        Assert.All(texts, t => Assert.DoesNotMatch("[\u2013\u2014\u2022\u00B7\u2026]|\\(s\\)|\\(e\\)", t));
        Assert.All(texts, t => Assert.DoesNotMatch(@"\b(Ihnen|Ihre?[nmrs]?)\b", t));
    }
}
