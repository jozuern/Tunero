using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Optimizer.App.ViewModels;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

/// <summary>
/// The buttons of the details pane pass the selected item, a scan result or a tweak, and stay bound while they are hidden.
/// A command typed to one of the two throws as soon as the other is selected and WPF asks whether it can run (issue 17).
/// </summary>
public sealed partial class DetailsPaneCommandTests
{
    [GeneratedRegex(@"^\{Binding DataContext\.(\w+),")]
    private static partial Regex WindowCommand();

    [GeneratedRegex(@"\[RelayCommand\(CanExecute = nameof\((?:CanChange|CanScan)\)\)\]\s+(?:private|public) (?:async )?(?:Task|void) (\w+?)(?:Async)?\(")]
    private static partial Regex GatedCommand();

    /// <summary>
    /// A command that waits for a running change or scan is asked again when it ends. One missing from the window's list
    /// stayed off after a scan until another row was selected ("Set back to Windows default").
    /// </summary>
    [Fact]
    public void EveryCommandThatWaitsForAChangeIsAskedAgainWhenItEnds()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(RepoPaths.App, "ViewModels"), "MainViewModel*.cs").Select(File.ReadAllText).ToList();
        var gated = sources.SelectMany(s => GatedCommand().Matches(s)).Select(m => m.Groups[1].Value + "Command").ToList();
        Assert.Contains("ScanCommand", gated);
        Assert.Contains("SetWindowsDefaultCommand", gated);
        var notified = sources.Select(s => Regex.Match(s, @"IRelayCommand\[\]\s*\{(?<list>[^}]*)\}")).Single(m => m.Success).Groups["list"].Value
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.Empty(gated.Except(notified));
    }

    [Fact]
    public void EveryCommandThatGetsTheSelectedItemTakesAnyInspectorRow()
    {
        var window = XDocument.Load(Path.Combine(RepoPaths.App, "Views", "MainWindow.xaml"));
        var commands = window.Descendants()
            .Where(e => (string?)e.Attribute("CommandParameter") == "{Binding}"
                && e.AncestorsAndSelf().Any(a => (string?)a.Attribute("DataContext") == "{Binding SelectedItem}"))
            .Select(e => WindowCommand().Match((string?)e.Attribute("Command") ?? "").Groups[1].Value)
            .ToList();
        Assert.Contains("SetWindowsDefaultCommand", commands);
        Assert.Contains("IgnoreCommand", commands);

        var offenders = new List<string>();
        foreach (var name in commands)
        {
            var type = typeof(MainViewModel).GetProperty(name)?.PropertyType;
            Assert.True(type is { IsGenericType: true }, $"{name}: no command with a parameter on MainViewModel");
            var parameter = type!.GetGenericArguments().Single();
            if (!parameter.IsAssignableFrom(typeof(InspectorItem))) offenders.Add($"{name} takes only {parameter.Name}");
        }
        Assert.Empty(offenders);
    }
}
