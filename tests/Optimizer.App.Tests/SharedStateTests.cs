using System.IO;
using System.Text.RegularExpressions;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

/// <summary>
/// The language and the region belong to the whole test process. A class that switches them beside the others gives those
/// German texts now and then, in a run nobody can repeat, so it has to be in the group that runs alone.
/// </summary>
public sealed partial class SharedStateTests
{
    [Fact]
    public void WhoeverSwitchesTheLanguageRunsAlone()
    {
        var beside = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, "tests", "Optimizer.App.Tests"), "*.cs")
            .Where(f => Path.GetFileName(f) != "TestSetup.cs")
            .Where(f => File.ReadAllText(f) is var text && Switch().IsMatch(text) && !text.Contains($"[Collection(nameof({nameof(ChangeGateCollection)}))]", StringComparison.Ordinal))
            .Select(Path.GetFileName);
        Assert.Equal([], beside);
    }

    [GeneratedRegex(@"\bSetLanguage\(|\bDateText\.Region = ")]
    private static partial Regex Switch();
}
