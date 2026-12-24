using System.Text.RegularExpressions;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Tests;

/// <summary>The known programs of the Startup page (startupapps.json): the file's own rules, and which program an entry is taken for.</summary>
public class StartupProgramsTests
{
    private static readonly StartupProgramCatalog Catalog = CatalogData.Current.StartupPrograms;

    private static SignatureInfo Signed(string publisher, bool? microsoftRoot = false) => new(SignatureStatus.Signed, publisher, Catalog: false, MicrosoftRoot: microsoftRoot);

    private static StartupEntry Entry(StartupKind kind, string? image, string? task = null, bool withWindows = true) =>
        new(kind, task ?? "x", image, image, "here", Hive.User, true, "key") { Target = task, StartsWithWindows = withWindows };

    [Fact]
    public void EveryEntryIsCompleteAndItsPatternsAreAnchored()
    {
        Assert.True(Catalog.Entries.Count >= 100);
        Assert.Matches(@"^\d{4}-\d\d-\d\d$", Catalog.Checked);
        Assert.Equal(Catalog.Entries.Count, Catalog.Entries.Select(e => e.Id).Distinct(StringComparer.Ordinal).Count());
        var wrong = new List<string>();
        foreach (var e in Catalog.Entries)
        {
            foreach (var text in new[] { e.WhatEn, e.WhatDe, e.OffEn, e.OffDe })
                if (text.Length is 0 or > 110 || !text.EndsWith('.') || text != text.Trim()) wrong.Add($"{e.Id}: {text}");
            // Not anchored, a publisher would also match "Not Valve Corp." and a file any longer name.
            foreach (var pattern in new[] { e.Publisher, e.File }.OfType<string>())
            {
                _ = new Regex(pattern, RegexOptions.CultureInvariant);
                if (!pattern.StartsWith('^') || !pattern.EndsWith('$')) wrong.Add($"{e.Id}: {pattern}");
            }
            if (e.Task is { } task) _ = new Regex(task, RegexOptions.CultureInvariant);
            if (e.Sources.Count == 0 || e.Sources.Any(s => !s.StartsWith("https://", StringComparison.Ordinal))) wrong.Add($"{e.Id}: sources");
            if (e.IsSigned && e.Evidence.Length == 0) wrong.Add($"{e.Id}: no evidence for the signer's name");
        }
        Assert.Empty(wrong);
    }

    /// <summary>An entry with a task pattern stands before the ones of the same program without, or it would never be found.</summary>
    [Fact]
    public void TaskEntriesComeFirst()
    {
        var firstWithout = Catalog.Entries.FindIndex(e => e.Task is null);
        Assert.DoesNotContain(Catalog.Entries.Skip(firstWithout), e => e.Task is not null);
    }

    [Fact]
    public void AProgramIsFoundByItsSignerAndItsFile()
    {
        const string steam = @"C:\Program Files (x86)\Steam\steam.exe";
        Assert.Equal("Steam", Catalog.Find(Signed("Valve Corp."), Entry(StartupKind.RunKey, steam))?.Name);
        Assert.Null(Catalog.Find(Signed("Somebody Else"), Entry(StartupKind.RunKey, steam)));
        Assert.Null(Catalog.Find(Signed("Valve Corp."), Entry(StartupKind.RunKey, @"C:\Program Files (x86)\Steam\other.exe")));
        Assert.Null(Catalog.Find(Signed("Valve Corp."), Entry(StartupKind.RunKey, null)));
        // Not signed, a damaged signature, or one that could not be checked: the name proves nothing.
        foreach (var status in new[] { SignatureStatus.Unsigned, SignatureStatus.Invalid, SignatureStatus.Error, SignatureStatus.NotFound })
            Assert.Null(Catalog.Find(new SignatureInfo(status, "Valve Corp.", Catalog: false), Entry(StartupKind.RunKey, steam)));
    }

    /// <summary>A program that is not signed is found only unsigned; Microsoft's name counts only under Microsoft's own roots.</summary>
    [Fact]
    public void AnUnsignedProgramAndMicrosoftsNameAreHandledApart()
    {
        const string twinkle = @"C:\Users\Anna\AppData\Local\Programs\twinkle-tray\Twinkle Tray.exe";
        var none = new SignatureInfo(SignatureStatus.Unsigned, null, Catalog: false);
        Assert.False(Catalog.Find(none, Entry(StartupKind.RunKey, twinkle))!.IsSigned);
        Assert.Null(Catalog.Find(Signed("Somebody Else"), Entry(StartupKind.RunKey, twinkle)));

        const string oneDrive = @"C:\Program Files\Microsoft OneDrive\OneDrive.exe";
        Assert.NotNull(Catalog.Find(Signed("Microsoft Corporation", microsoftRoot: true), Entry(StartupKind.RunKey, oneDrive)));
        Assert.Null(Catalog.Find(Signed("Microsoft Corporation", microsoftRoot: false), Entry(StartupKind.RunKey, oneDrive)));
    }

    /// <summary>What is missing while a program is off is about its start with Windows, not about another task of it.</summary>
    [Fact]
    public void AnotherTaskOfAProgramIsNotCovered()
    {
        static StartupProgram Program(string? task = null, bool anyTrigger = false) => new()
        {
            Id = "x", Name = "X", File = "^x\\.exe$", Task = task, AnyTrigger = anyTrigger, Advice = StartupAdvice.CanBeOff, WhatEn = "a.", WhatDe = "a.", OffEn = "b.", OffDe = "b.",
        };
        var daily = Entry(StartupKind.LogonTask, @"C:\x.exe", @"\X\Daily", withWindows: false);
        Assert.False(Program().Covers(daily));
        Assert.True(Program(task: "Daily").Covers(daily));
        Assert.True(Program(anyTrigger: true).Covers(daily));
        Assert.True(Program().Covers(Entry(StartupKind.LogonTask, @"C:\x.exe", @"\X\Logon")));
        Assert.True(Program().Covers(Entry(StartupKind.RunKey, @"C:\x.exe")));
        Assert.False(Program().Covers(Entry(StartupKind.RunOnce, @"C:\x.exe")));
        Assert.False(Program().Covers(Entry(StartupKind.Service, @"C:\x.exe")));
    }

    /// <summary>Virus scanners and anti-cheat are never called something that can go.</summary>
    [Fact]
    public void SecuritySoftwareIsBetterOn()
    {
        var security = Catalog.Entries.Where(e => Regex.IsMatch(e.WhatEn, "virus|malware|firewall|anti-cheat|Windows Security", RegexOptions.IgnoreCase)).ToList();
        Assert.NotEmpty(security);
        Assert.Empty(security.Where(e => e.Advice != StartupAdvice.BetterOn).Select(e => $"{e.Id}: {e.WhatEn}"));
    }
}
