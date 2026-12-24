using Optimizer.Core.Catalog;
using Optimizer.Core.Docs;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>The symptoms of the Overview's "Is something bothering you?" (Data/symptoms.json).</summary>
public sealed class SymptomTests
{
    private static readonly CatalogData C = CatalogData.Current;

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

    [Fact]
    public void ADesktopGetsNoBatterySymptom()
    {
        Assert.Contains(C.Symptoms.For(laptop: true), s => s.Id == "batteryEmptiesFast");
        Assert.DoesNotContain(C.Symptoms.For(laptop: false), s => s.LaptopOnly);
    }
}
