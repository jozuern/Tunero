using System.IO;
using System.Text.RegularExpressions;
using Optimizer.Core.Tests;
using Wpf.Ui.Controls;

namespace Optimizer.App.Tests;

/// <summary>The pictures of the icon library that the app names in its pages, code and data.</summary>
public sealed partial class IconTests
{
    /// <summary>
    /// The library draws an icon as one UTF-16 character. Its newer icons lie above that range: they came out as a sliver or
    /// not at all, and nothing failed.
    /// </summary>
    [Fact]
    public void EveryIconCanBeDrawn()
    {
        var used = Directory.EnumerateFiles(Path.GetDirectoryName(RepoPaths.App)!, "*.*", SearchOption.AllDirectories)
            .Where(f => Path.GetExtension(f) is ".cs" or ".xaml" or ".json" && !Built().IsMatch(f))
            .SelectMany(f => Named().Matches(File.ReadAllText(f)).Select(m => (File: Path.GetFileName(f), Name: m.Groups[1].Value)))
            .Where(u => Enum.IsDefined(typeof(SymbolRegular), u.Name)).ToList();
        Assert.True(used.Count > 200);
        Assert.Empty(used.Where(u => (int)Enum.Parse<SymbolRegular>(u.Name) > char.MaxValue).Distinct());
    }

    [GeneratedRegex(@"[\\/](obj|bin)[\\/]")]
    private static partial Regex Built();

    [GeneratedRegex(@"(?:SymbolRegular\.|Symbol=""|SymbolIcon |""icon"": ""|Property=""Symbol"" Value="")([A-Z][A-Za-z]*[0-9]+)\b")]
    private static partial Regex Named();
}
