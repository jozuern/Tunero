using System.IO;
using System.Text.RegularExpressions;
using Optimizer.App.Services;
using Optimizer.Core.Tests;

namespace Optimizer.App.Tests;

/// <summary>
/// The one table of the command line (<see cref="CommandLineVerbs"/>): parsing and dispatch read it, and the help in
/// README and CONTRIBUTING names exactly its switches.
/// </summary>
public sealed partial class CommandLineVerbsTests
{
    [Theory]
    [InlineData(new[] { "--apply", "changes.json" }, "--apply")]
    [InlineData(new[] { "--apply-recommended", "--profile", "gaming" }, "--apply-recommended")]
    [InlineData(new[] { "--export", "out.json", "--include", "apps" }, "--export")]
    [InlineData(new[] { "--reapply" }, "--reapply")]
    [InlineData(new[] { "--undo-all", "--log", "x.txt" }, "--undo-all")]
    [InlineData(new[] { "--plan", "changes.json", "--allow", "preview" }, "--plan")]
    [InlineData(new[] { "--status", "--log", "x.json", "--json" }, "--status")]
    [InlineData(new[] { "--build-media", "request.json" }, "--build-media")]
    [InlineData(new[] { "--first-sign-in" }, "--first-sign-in")]
    // The first sign-in comes first, as it did before any other run.
    [InlineData(new[] { "--undo-all", "--first-sign-in" }, "--first-sign-in")]
    [InlineData(new[] { "--APPLY", "changes.json" }, "--apply")]
    [InlineData(new[] { "--set", "explorer.fileExtensions,updates.qualityUpdatesWeekLater=14" }, "--set")]
    [InlineData(new[] { "--undo", "explorer.fileExtensions" }, "--undo")]
    [InlineData(new[] { "--setup", "Play" }, "--setup")]
    [InlineData(new[] { "--list", "--json" }, "--list")]
    [InlineData(new[] { "--help" }, "--help")]
    // Somebody who asks for help gets no change of the PC.
    [InlineData(new[] { "--undo-all", "--help" }, "--help")]
    public void TheStartRunsTheVerbItNames(string[] args, string verb)
    {
        var cli = new App.CliArgs(args);
        Assert.Equal(verb, CommandLineVerbs.Find(cli)?.Name);
        Assert.True(cli.IsCommandLineRun);
    }

    /// <summary>A verb that needs a file opens the window without one, as before; switches alone are no run.</summary>
    [Theory]
    [InlineData]
    [InlineData("--apply")]
    [InlineData("--plan")]
    [InlineData("--set")]
    [InlineData("--allow", "preview")]
    [InlineData("--json")]
    [InlineData("--export")]
    [InlineData("--build-media")]
    [InlineData("--profile", "gaming")]
    [InlineData("--uninstall")]
    [InlineData("--first-sign-in-apply", "gaming")]
    public void WithoutAVerbTheWindowOpens(params string[] args)
    {
        Assert.Null(CommandLineVerbs.Find(new App.CliArgs(args)));
        Assert.False(new App.CliArgs(args).IsCommandLineRun);
    }

    /// <summary>
    /// A misspelled switch is refused (exit code 14) instead of opening the window a script would wait for. What setups,
    /// tasks, shortcuts and updates of any version start Tunero with stays known, and so does a file named after its switch.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData(null, "--after-update")]
    [InlineData(null, "--installed-from", @"C:\Users\Me\Tunero.exe", "--first-sign-in-apply", "gaming")]
    [InlineData(null, "--reapply", "--account", "S-1-5-21-1-2-3-1001")]
    [InlineData(null, "--uninstall")]
    [InlineData(null, "--Profile", "gaming", "--LANG", "de")]
    [InlineData(null, "--apply", "--my-changes.tunero.json", "--log", "--result.txt")]
    [InlineData(null, "my-changes.tunero.json")]
    [InlineData("--aply", "--aply", "changes.json", "--log", "result.txt")]
    [InlineData("--quiet", "--undo-all", "--quiet")]
    [InlineData(null, "--help")]
    [InlineData("--halp", "--halp")]
    [InlineData("--log=result.txt", "--status", "--log=result.txt")]
    public void AnUnknownSwitchIsFound(string? unknown, params string[] args) => Assert.Equal(unknown, CommandLineVerbs.Unknown(args));

    [Fact]
    public void TheLogOfAnUnknownSwitchSaysSo()
    {
        var folder = TestFolders.Create("cli-log");
        var log = Path.Combine(folder, "result.txt");
        Assert.Equal(14, CommandLineApply.RefuseUnknown("--aply", log));
        Assert.Equal([Loc.Instance.Format("Cli_UnknownSwitch", "--aply"), Loc.Instance.Format("Cli_ExitCode", 14)], File.ReadAllLines(log));
        TestFolders.Delete(folder);
    }

    /// <summary>
    /// An elevated run never writes over a file. When the file of --log is there already, or cannot be created, the run is
    /// refused before it changes anything: a script would read the result of the earlier run as this one's.
    /// </summary>
    [Fact]
    public async Task AnElevatedRunStopsBeforeItStartsWhenItsLogCannotBeNew()
    {
        var folder = TestFolders.Create("cli-log");
        var old = Path.Combine(folder, "result.txt");
        File.WriteAllText(old, "the last run");
        var ran = 0;
        var verb = new CliVerb("--undo-all", null, CliHelp.Readme, _ => Task.FromResult(ran++ * 0));
        Task<int> Run(AppFixture fx, params string[] args) => CommandLineVerbs.RunAsync(verb, new App.CliArgs(["--undo-all", .. args]), fx.Services, new AppSettings());

        using var elevated = new AppFixture();
        Assert.Equal(CommandLineApply.LogNotNew, await Run(elevated, "--log", old));
        Assert.Equal(CommandLineApply.LogNotNew, await Run(elevated, "--log", Path.Combine(folder, "missing", "result.txt")));
        Assert.Equal((0, "the last run"), (ran, File.ReadAllText(old)));

        var fresh = Path.Combine(folder, "next.txt");
        Assert.Equal(0, await Run(elevated, "--log", fresh));
        Assert.Equal(0, await Run(elevated));
        Assert.Equal((2, false), (ran, File.Exists(fresh)));

        // Without administrator rights nothing is changed and the file is written over, as before.
        using var plain = new AppFixture(elevated: false);
        Assert.Equal(0, await Run(plain, "--log", old));
        Assert.Equal(3, ran);
        TestFolders.Delete(folder);
    }

    /// <summary>PowerShell splits "a, b" and a name without quotation marks: all of it belongs to the verb, up to the next switch.</summary>
    [Fact]
    public async Task AListAndANameGoOnUpToTheNextSwitch()
    {
        using var fx = new AppFixture();
        var got = new List<string?>();
        async Task<string?> Value(string? joins, params string[] args)
        {
            await CommandLineVerbs.RunAsync(new CliVerb("--set", "<x>", CliHelp.Readme, r => { got.Add(r.Value); return Task.FromResult(0); }, Joins: joins), new App.CliArgs(args), fx.Services, new AppSettings());
            return got[^1];
        }
        Assert.Equal("a,,b=3", await Value(",", "--set", "a,", "b=3", "--no-restore-point"));
        Assert.Equal("My evening", await Value(" ", "--set", "My", "evening", "--log", "--x"));
        Assert.Equal("a.json", await Value(null, "--set", "a.json", "b"));
        Assert.Equal([",", ",", " "], CommandLineVerbs.Verbs.Where(v => v.Joins is not null).Select(v => v.Joins));
    }

    [Fact]
    public void EachSwitchIsListedOnce()
    {
        var names = CommandLineVerbs.Verbs.Select(v => v.Name).Concat(CommandLineVerbs.Switches.Select(s => s.Name)).Concat(CommandLineVerbs.OtherSwitches).ToList();
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>README's Command line table explains exactly the verbs and switches the table marks for it.</summary>
    [Fact]
    public void ReadmeExplainsEverySwitchOfTheTable()
    {
        var readme = File.ReadAllText(Path.Combine(Root, "README.md"));
        var section = readme[readme.IndexOf("## Command line", StringComparison.Ordinal)..];
        section = section[..section.IndexOf("\n## ", 3, StringComparison.Ordinal)];
        // With what each takes, as --help prints it.
        var documented = UsageRow().Matches(section).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var expected = CommandLineVerbs.Verbs.Where(v => v.Help == CliHelp.Readme).Select(v => v.Usage)
            .Concat(CommandLineVerbs.Switches.Where(s => s.Help == CliHelp.Readme).Select(s => s.Usage)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expected.Order(StringComparer.Ordinal), documented.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ContributingExplainsTheInstallMediaVerbs()
    {
        var contributing = File.ReadAllText(Path.Combine(Root, "CONTRIBUTING.md"));
        var documented = SwitchRow().Matches(contributing).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var verb in CommandLineVerbs.Verbs.Where(v => v.Help == CliHelp.Contributing))
            Assert.Contains(verb.Name, documented);
    }

    /// <summary>
    /// The developer switches are read where they are used (<c>args.Has("--x")</c>, <c>args.Value("--x")</c>, mostly in
    /// App.Developer.cs, or through a constant, <c>args.Has(SingleInstance.Uninstall)</c>), not from the table above, so their help is kept by hand: every switch the app reads is in
    /// CONTRIBUTING's Developer switches tables or README's Command line table, and every switch those tables name is
    /// still read (by such a call, as a verb or switch of <see cref="CommandLineVerbs"/>, or as a "--x" constant).
    /// </summary>
    [Fact]
    public void EveryDeveloperSwitchIsDocumentedAndEveryDocumentedOneIsRead()
    {
        var contributing = File.ReadAllText(Path.Combine(Root, "CONTRIBUTING.md"));
        var start = contributing.IndexOf("Developer switches (", StringComparison.Ordinal);
        Assert.True(start >= 0, "CONTRIBUTING.md has no Developer switches section");
        var developer = contributing[start..contributing.IndexOf("\n## ", start, StringComparison.Ordinal)];
        var readme = File.ReadAllText(Path.Combine(Root, "README.md"));
        var commandLine = readme[readme.IndexOf("## Command line", StringComparison.Ordinal)..];
        commandLine = commandLine[..commandLine.IndexOf("\n## ", 3, StringComparison.Ordinal)];
        var documented = TableSwitches(developer).Concat(TableSwitches(commandLine)).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var sources = new List<(string Text, bool IsApp)>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)) continue;
            sources.Add((File.ReadAllText(file), file.StartsWith(Path.Combine(Root, "src", "Optimizer.App") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)));
        }
        var constants = sources.SelectMany(s => SwitchConstants(s.Text)).ToList();
        var read = sources.Where(s => s.IsApp).SelectMany(s => SwitchesRead(s.Text, constants)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("--screenshot", read);
        Assert.Contains(SingleInstance.Uninstall, read); // through a constant

        Assert.Empty(read.Where(s => !documented.Contains(s)).Order(StringComparer.Ordinal));
        var known = read.Concat(constants.Select(c => c.Value)).Concat(CommandLineVerbs.Verbs.Select(v => v.Name)).Concat(CommandLineVerbs.Switches.Select(s => s.Name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Empty(documented.Where(s => !known.Contains(s)).Order(StringComparer.Ordinal));

        // Every switch the app reads is known to the check for misspelled ones, which would refuse it, and no other is.
        var table = CommandLineVerbs.Verbs.Select(v => v.Name).Concat(CommandLineVerbs.Switches.Select(s => s.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var started = new[] { SingleInstance.AfterUpdate, InstallService.InstalledFrom, FirstSignInStart.ApplySwitch };
        Assert.Equal(read.Where(s => !table.Contains(s)).Union(started, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal), CommandLineVerbs.OtherSwitches.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A switch read through a constant counts as read, by the class that declares the constant: two are called "Switch".
    /// Names that are no "--x" constant (a verb's own Name, the hardware report's values) are no switches.
    /// </summary>
    [Fact]
    public void ASwitchReadThroughAConstantIsFound()
    {
        const string first = "public static class First\n{\n    public const string Switch = \"--first\";\n    bool Own(CliArgs args) => args.Has(Switch) || args.Has(\"--literal\");\n}";
        const string second = "internal sealed class Second\n{\n    public const string Switch = \"--second\";\n}";
        const string reader = "var a = args.Value(Services.Second.Switch); var b = args.Has(v.Name); var c = f.Value(true); var d = args.Has(Switch);";
        List<(string Class, string Name, string Value)> constants = [.. SwitchConstants(first), .. SwitchConstants(second)];
        Assert.Equal(["--first", "--literal"], SwitchesRead(first, constants).Order(StringComparer.Ordinal));
        Assert.Equal(["--second"], SwitchesRead(reader, constants));
    }

    /// <summary>The "--x" constants a source file declares, each with its class.</summary>
    private static IEnumerable<(string Class, string Name, string Value)> SwitchConstants(string text)
    {
        var classes = TypeDeclaration().Matches(text);
        return SwitchConstant().Matches(text).Select(m =>
            (classes.LastOrDefault(c => c.Index < m.Index)?.Groups[1].Value ?? "", m.Groups[1].Value, m.Groups[2].Value));
    }

    /// <summary>The switches a source file reads, by their text or through a constant (Class.Name, or a bare name of the file's own classes).</summary>
    private static IEnumerable<string> SwitchesRead(string text, IReadOnlyList<(string Class, string Name, string Value)> constants)
    {
        var own = SwitchConstants(text).ToList();
        foreach (Match m in SwitchRead().Matches(text))
        {
            if (m.Groups[1].Success)
            {
                yield return m.Groups[1].Value;
                continue;
            }
            var parts = m.Groups[2].Value.Split('.');
            var found = parts.Length > 1 ? constants.Where(c => c.Class == parts[^2] && c.Name == parts[^1]) : own.Where(c => c.Name == parts[0]);
            foreach (var constant in found) yield return constant.Value;
        }
    }

    /// <summary>Every "--name" inside `code` on the table lines of a section (several per cell: "`--confirm <id> --confirm-shot <file>`").</summary>
    private static IEnumerable<string> TableSwitches(string section) =>
        section.Split('\n').Where(l => l.StartsWith('|'))
            .SelectMany(l => CodeSpan().Matches(l))
            .SelectMany(span => SwitchName().Matches(span.Groups[1].Value).Select(m => m.Value));

    [GeneratedRegex(@"\.(?:Has|Value)\((?:""(--[a-z0-9-]+)""|((?:\w+\.)*\w+))\)")]
    private static partial Regex SwitchRead();

    [GeneratedRegex(@"const string (\w+) = ""(--[a-z0-9-]+)""")]
    private static partial Regex SwitchConstant();

    [GeneratedRegex(@"^\s*(?:(?:public|internal|private|protected|static|sealed|abstract|partial|readonly)\s+)*(?:class|struct|record(?:\s+(?:class|struct))?)\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex TypeDeclaration();

    [GeneratedRegex("`([^`]*)`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"(?<![\w-])--[a-z][a-z0-9-]*")]
    private static partial Regex SwitchName();

    /// <summary>A table row that explains a switch: "| `--name" at the start of the line.</summary>
    [GeneratedRegex(@"^\| `(--[a-z-]+)", RegexOptions.Multiline)]
    private static partial Regex SwitchRow();

    [GeneratedRegex(@"^\| `(--[^`]+)`", RegexOptions.Multiline)]
    private static partial Regex UsageRow();

    /// <summary>README names every exit code a run of its verbs can end with.</summary>
    [Fact]
    public void ReadmeExplainsEveryExitCode()
    {
        var readme = File.ReadAllText(Path.Combine(Root, "README.md"));
        var line = readme[readme.IndexOf("\nExit codes: ", StringComparison.Ordinal)..].Trim().Split('\n')[0];
        var codes = typeof(CommandLineApply).GetFields().Where(f => f is { IsLiteral: true } && f.FieldType == typeof(int)).Select(f => (int)f.GetRawConstantValue()!).Order().ToList();
        Assert.Equal(codes.Count, codes.Distinct().Count());
        // 11 is --build-media's, which CONTRIBUTING explains.
        Assert.Equal([], codes.Where(c => c != CommandLineApply.MediaBuildFailed && !Regex.IsMatch(line, $@"(?:: |, ){c} [A-Za-z]")));
    }

    internal static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "README.md")) && Directory.Exists(Path.Combine(dir.FullName, "src", "Optimizer.App"))) return dir.FullName;
        throw new DirectoryNotFoundException("Repository root not found above " + AppContext.BaseDirectory);
    }
}
