using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Findings;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>The symptoms of the Overview's "Is something bothering you?" (Data/symptoms.json).</summary>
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
            if (s.Keywords.Count == 0) wrong.Add($"{s.Id}: no keywords");
            if (s.Steps.Count < 3) wrong.Add($"{s.Id}: too few steps");
            if (s.Steps.Select(x => (x.Kind, x.Id)).Distinct().Count() != s.Steps.Count) wrong.Add($"{s.Id}: a step twice");
            wrong.AddRange(s.Steps.Where(x => x.Effects.Count > 0 && (x.Kind != SymptomStepKind.Check || x.Effects.Except(Effects).Any())).Select(x => $"{s.Id}: effects of {x.Id}"));
            foreach (var step in s.Steps)
            {
                var known = step.Kind switch
                {
                    SymptomStepKind.Check => DocStore.Get(step.Id, "en") is not null && step.Id[1] is '.' or >= '0' and <= '9',
                    SymptomStepKind.Tweak => tweaks.Get(step.Id) is not null,
                    SymptomStepKind.TweakGroup => TweakSections.All.Any(x => x.Key == step.Id) || TweakSections.Contains(step.Id),
                    // The app's own tests know its pages and cards.
                    _ => true,
                };
                if (!known) wrong.Add($"{s.Id}: no {step.Kind} {step.Id}");
            }
        }
        Assert.Empty(wrong);
    }

    /// <summary>The app shows what has to do with a symptom; which of it is the cause it cannot know.</summary>
    [Fact]
    public void NoSymptomNamesACause()
    {
        var claims = C.Symptoms.Symptoms.SelectMany(s => s.Sentence.Values).Where(t => new[] { "because", "cause", "the reason", "depends", " weil ", "der Grund", "liegt an", "verursach", "hängt " }.Any(w => t.Contains(w, StringComparison.OrdinalIgnoreCase)));
        Assert.Empty(claims);
    }

    /// <summary>
    /// What answers the question comes before what only has to do with it: "Games stutter" offered the benchmark, not the
    /// recording that says how often it stuttered and what happened at the same time.
    /// </summary>
    [Theory]
    [InlineData("gamesStutter", "Play_Title")]
    [InlineData("lowFrameRate", "Play_Title")]
    [InlineData("crashes", "Health_Days")]
    [InlineData("loudOrHot", "Sensors_Live")]
    [InlineData("slowPc", "Slow_Title")]
    [InlineData("batteryEmptiesFast", "Health_Battery")]
    public void TheCardThatAnswersComesFirst(string symptom, string card) =>
        Assert.Equal(card, C.Symptoms.Symptoms.Single(s => s.Id == symptom).Steps.First(s => s.Kind != SymptomStepKind.Check).Id);

    /// <summary>"Start the check, then play": no help for a PC without games that shuts down by itself.</summary>
    [Fact]
    public void OnlySymptomsOfGamesAskToPlay()
    {
        string[] games = ["gamesStutter", "lowFrameRate", "inputDelay", "highPing"], play = ["Play_Title", "Bench_Title", "Throttle_Title"];
        Assert.Empty(C.Symptoms.Symptoms.Where(s => !games.Contains(s.Id)).SelectMany(s => s.Steps.Where(x => play.Contains(x.Id)).Select(x => $"{s.Id}: {x.Id}")));
    }

    [Fact]
    public void ADesktopGetsNoBatterySymptom()
    {
        Assert.Contains(C.Symptoms.For(laptop: true), s => s.Id == "batteryEmptiesFast");
        Assert.DoesNotContain(C.Symptoms.For(laptop: false), s => s.LaptopOnly);
    }
}
