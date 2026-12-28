using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Optimizer.Core.Actions;
using Optimizer.Core.Backup;
using Optimizer.Core.Platform;
using Optimizer.Core.Tweaks;

namespace Optimizer.Core.Tests;

/// <summary>
/// Several changes as one PowerShell script or .reg file: the same values as the engine writes, an undo from the state before,
/// and a comment for what a file cannot do. No script made here is run: the .reg files are read by the test into its sandbox,
/// PowerShell only parses the scripts, and the functions in them run on an object that stands in for the registry.
/// </summary>
public partial class ScriptSetTests
{
    private const string Folder = @"Software\Test\Script";
    private static readonly TweakCatalog Catalog = TweakCatalog.Current;
    private static readonly ApplyOptions Options = new() { ContinueWithoutRestorePoint = true, ExpertMode = true, AcknowledgeAntiCheat = true };
    private static readonly Facts Pc = new Facts().Set("os.build", 26300).Set("os.edition", "Professional").Set("elevated", true).Set("anticheat.strict", false).Set("device.managed", false);

    private static RegistryAction Value(string name, object value, string kind = "dword", Hive hive = Hive.User, string path = Folder) =>
        new() { Hive = hive, Path = path, Name = name, Kind = kind, Value = JsonSerializer.SerializeToElement(value) };

    private static TweakDefinition Tweak(string id, params TweakAction[] actions) =>
        new() { Id = id, Category = "Test", Impact = new ImpactInfo { Effect = ["none"] }, Actions = [.. actions] };

    private static ScriptFile Write(ScriptSet set, ScriptFormat format, bool undo = false, string lang = "en") => set.Write(format, undo, lang, t => t.Id, "2.0.0");

    // ---------------- .reg ----------------

    public static TheoryData<string> RegistryTweaks() => CatalogRoundTripTests.RegistryTweaks();

    /// <summary>
    /// Every registry tweak of the catalog: where the .reg file leaves none out, it writes what the engine writes, and its undo
    /// brings back what the engine's undo does, on a PC with values of its own.
    /// </summary>
    [Theory]
    [MemberData(nameof(RegistryTweaks))]
    public async Task ARegFileLeavesTheSameValuesAsTheEngine(string id)
    {
        using var engine = new EngineFixture();
        using var file = new EngineFixture();
        var t = Catalog.Get(id)!;
        CatalogRoundTripTests.KeysBefore(engine);
        CatalogRoundTripTests.KeysBefore(file);
        engine.RestorePoints.Enabled = file.RestorePoints.Enabled = false;
        var before = Values(engine);
        var set = engine.Engine.ScriptsFor([t]);
        var apply = Write(set, ScriptFormat.Reg);
        if (apply.Written == 0)
        {
            Assert.Contains("; Left out, ", apply.Text);
            return;
        }
        Import(file, apply.Text);
        var result = await engine.Engine.ApplyAsync(t, CatalogRoundTripTests.FactsFor(t), Options);
        if (result.Outcome is ApplyOutcome.Blocked or ApplyOutcome.NothingToDo) return;
        Assert.Equal(Values(engine), Values(file));

        Import(file, Write(engine.Engine.ScriptsFor([t]), ScriptFormat.Reg, undo: true).Text);
        Assert.Equal(before, Values(file));
        Assert.True(engine.Engine.Revert(t).Success);
        Assert.Equal(Values(engine), Values(file));
    }

    [Fact]
    public void ARegFileIsWrittenAsRegeditWritesIt()
    {
        using var fx = new EngineFixture();
        var t = Tweak("test.types", Value("Dword", 4294967295u), Value("Qword", 5000000000ul, "qword"), Value("Text", "C:\\Program Files\\\"x\"", "string"),
            Value("Expand", "%TEMP%\\ä", "expandString"), Value("Lines", new[] { "a", "bc" }, "multiString"), Value("Bytes", "0AFF", "binary"), Value("", "default", "string"));
        foreach (var a in t.Actions) a.Apply(fx.Context);
        RegistryValue.Write(fx.Registry, Hive.User, Folder, "Typeless", "none", "0102");
        t.Actions.Add(Value("Typeless", "0102", "none"));

        // Reading only: "reg export" writes the sandbox's key to a file in a temp folder.
        var folder = TestFolders.Create("reg");
        try
        {
            var exported = Path.Combine(folder, "out.reg");
            Run("reg.exe", ["export", $@"HKCU\{fx.Registry.PathOf(Hive.User)}\{Folder}", exported, "/y"]);
            var lines = Joined().Replace(File.ReadAllText(exported), "").Split("\r\n");
            var ours = Write(fx.Engine.ScriptsFor([t]), ScriptFormat.Reg).Text.Split("\r\n");
            Assert.Equal(lines[0], ours[0]);
            Assert.Equal(lines.Where(l => l.Contains('=')).Order(StringComparer.Ordinal), ours.Where(l => l.Contains('=')).Order(StringComparer.Ordinal));
            Assert.Equal(8, ours.Count(l => l.Contains('=')));
            // The same mark at the start of the file.
            Assert.Equal(File.ReadAllBytes(exported)[..2], Write(fx.Engine.ScriptsFor([t]), ScriptFormat.Reg).Bytes()[..2]);
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Regedit breaks long lines with a backslash; a file may have them in one piece.</summary>
    [GeneratedRegex(@"\\\r\n\s+")]
    private static partial Regex Joined();

    /// <summary>The Windows 10 context menu is a key, not a value: the undo takes the key away, but only one that was not there before.</summary>
    [Fact]
    public async Task AKeyThatIsTheSettingGoesOnlyWhenTheChangeMadeIt()
    {
        const string id = "explorer.classicContextMenu";
        using var fx = new EngineFixture();
        fx.RestorePoints.Enabled = false;
        fx.Registry.Open(Hive.User, @"Software\Classes\CLSID", writable: true, create: true)!.Dispose();
        await fx.Engine.ApplyAsync(Catalog.Get(id)!, CatalogRoundTripTests.FactsFor(Catalog.Get(id)!), Options);
        var undo = Write(fx.Engine.ScriptsForChanges(), ScriptFormat.Reg, undo: true);
        Assert.Contains("[-HKEY_CURRENT_USER\\Software\\Classes\\CLSID\\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}]\r\n", undo.Text);
        Assert.DoesNotContain("Empty registry keys", undo.Text);

        // A backup of an older version does not say who made the key.
        var backup = fx.Store.Get(id)!;
        var entries = backup.Entries.Select(e => new BackupEntry { TargetKey = e.TargetKey, Description = e.Description, Original = StoredValue.Missing, Applied = e.Applied, Action = e.Action }).ToList();
        backup.Entries.Clear();
        backup.Entries.AddRange(entries);
        fx.Store.Save(backup);
        var older = Write(fx.Engine.ScriptsForChanges(), ScriptFormat.Reg, undo: true);
        Assert.DoesNotContain("[-", older.Text);
        Assert.Equal([id], older.LeftOut.Select(t => t.Id));
        Assert.Equal(1, Write(fx.Engine.ScriptsForChanges(), ScriptFormat.PowerShell, undo: true).Written);
    }

    /// <summary>However many keys the original says were missing: a .reg file deletes the setting's own key and none above it.</summary>
    [Theory]
    [InlineData("missingKeys:1", false)] // the class was there before, only the key in it is new
    [InlineData("missingKeys:2", true)]
    [InlineData("missingKeys:5", true)]
    [InlineData("missingKeys:0", false)]
    public void ARegFileNeverDeletesAKeyAboveTheSetting(string original, bool deletes)
    {
        var value = new ScriptValue(Hive.User, @"Software\Classes\CLSID\{1}\InprocServer32", "", new StoredValue(false, original), @"Software") { SettingKey = @"Software\Classes\CLSID\{1}" };
        Assert.Equal(deletes ? [@"[-HKEY_CURRENT_USER\Software\Classes\CLSID\{1}]"] : null, value.Reg());
    }

    // ---------------- both ----------------

    [Fact]
    public async Task EverythingTuneroChangedAndItsUndoInTheOtherOrder()
    {
        using var fx = new EngineFixture();
        fx.RestorePoints.Enabled = false;
        fx.Services.Start["Spooler"] = ServiceStart.Automatic;
        fx.Tasks.Enabled[@"\Test\One"] = true;
        RegistryValue.Write(fx.Registry, Hive.User, Folder, "Kept", "dword", "7");
        var first = Tweak("test.first", Value("Kept", 1), Value("New", 1, hive: Hive.Machine));
        var second = Tweak("test.second", new ServiceAction { Name = "Spooler", StartType = ServiceStart.Disabled }, new ScheduledTaskAction { Path = @"\Test\One", Enabled = false });
        foreach (var t in new[] { first, second }) Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Pc, Options)).Outcome);

        var set = fx.Engine.ScriptsForChanges();
        var apply = Write(set, ScriptFormat.PowerShell);
        Assert.Equal((2, 0), (apply.Written, apply.LeftOut.Count));
        Assert.StartsWith("#Requires -RunAsAdministrator\r\n# Changes from Tunero 2.0.0\r\n", apply.Text);
        Assert.Contains("# User settings are written for the account", apply.Text);
        Assert.Contains("sc.exe config 'Spooler' start= disabled | Out-Null\r\n", apply.Text);
        // Neither a service nor a task that this PC does not have is an error: the change names those of every Windows version.
        Assert.Contains("if ($LASTEXITCODE -notin 0, 1060) { Write-Warning ('Spooler'", apply.Text);
        Assert.Contains(@"Get-ScheduledTask -TaskPath '\Test\' -TaskName 'One' -ErrorAction Ignore | Disable-ScheduledTask | Out-Null", apply.Text);
        Assert.True(apply.Text.IndexOf("# test.first", StringComparison.Ordinal) < apply.Text.IndexOf("# test.second", StringComparison.Ordinal));

        var undo = Write(set, ScriptFormat.PowerShell, undo: true).Text;
        Assert.Contains("sc.exe config 'Spooler' start= auto | Out-Null\r\n", undo);
        Assert.Contains("| Enable-ScheduledTask", undo);
        Assert.Contains("'Kept', [int](7), 'DWord')", undo);
        Assert.True(undo.IndexOf("# test.second", StringComparison.Ordinal) < undo.IndexOf("# test.first", StringComparison.Ordinal));
        AssertParses(apply.Text, undo);

        // The .reg file has the first change, and says what it leaves out.
        var reg = Write(set, ScriptFormat.Reg, lang: "de");
        Assert.Equal((1, "test.second"), (reg.Written, Assert.Single(reg.LeftOut).Id));
        Assert.Contains("\r\n; Weggelassen, eine .reg-Datei kann das nicht: test.second (", reg.Text);
        Assert.Contains("Spooler", reg.Text);
    }

    /// <summary>Tunero stops a service it turns off; the script only sets the start type, so the service runs until the next restart.</summary>
    [Theory]
    [InlineData(ServiceStart.Disabled, true)]
    [InlineData(ServiceStart.Manual, false)]
    public async Task AScriptThatTurnsAServiceOffNamesTheRestart(ServiceStart start, bool restart)
    {
        using var fx = new EngineFixture();
        fx.RestorePoints.Enabled = false;
        fx.Services.Start["Spooler"] = ServiceStart.Automatic;
        var change = Tweak("test.service", new ServiceAction { Name = "Spooler", StartType = start, StopNow = start == ServiceStart.Disabled });
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(change, Pc, Options)).Outcome);

        var set = fx.Engine.ScriptsForChanges();
        foreach (var undo in new[] { false, true })
            Assert.Equal(restart, Write(set, ScriptFormat.PowerShell, undo).Text.Contains("# Some of the changes take effect after a restart.", StringComparison.Ordinal));
    }

    [Fact]
    public void AChangeWithAPartNoScriptCanDoIsLeftOutWhole()
    {
        using var fx = new EngineFixture();
        fx.Services.Start["Spooler"] = ServiceStart.Automatic;
        var half = Tweak("test.half", Value("A", 1), new PowerModeAction());
        var set = fx.Engine.ScriptsFor([half, Tweak("test.whole", Value("B", 1))]);
        foreach (var format in Enum.GetValues<ScriptFormat>())
        {
            var file = Write(set, format);
            Assert.Equal((1, "test.half"), (file.Written, Assert.Single(file.LeftOut).Id));
            Assert.DoesNotContain("'A'", file.Text);
            Assert.DoesNotContain("\"A\"", file.Text);
        }
    }

    [Fact]
    public void WithoutTheStateBeforeThereIsNoUndoAndTheFileSaysSo()
    {
        using var fx = new EngineFixture();
        RegistryValue.Write(fx.Registry, Hive.User, Folder, "D", "dword", "1");
        var set = fx.Engine.ScriptsFor([Tweak("test.others", Value("D", 1))]);
        Assert.Equal(1, Write(set, ScriptFormat.PowerShell).Written);
        var undo = Write(set, ScriptFormat.PowerShell, undo: true);
        Assert.Equal((0, 1), (undo.Written, undo.LeftOut.Count));
        Assert.Contains("# Left out, the values before the change are not known: test.others\r\n", undo.Text);
        Assert.DoesNotContain("#Requires", undo.Text);
    }

    [Fact]
    public void AScriptHasTheNumberThatWasChosen()
    {
        using var fx = new EngineFixture();
        var set = fx.Engine.ScriptsFor([Catalog.Get("updates.qualityUpdatesWeekLater")!.WithValue(21)]);
        Assert.Contains("'DeferQualityUpdatesPeriodInDays', [int](21), 'DWord')", Write(set, ScriptFormat.PowerShell).Text);
        Assert.Contains("\"DeferQualityUpdatesPeriodInDays\"=dword:00000015\r\n", Write(set, ScriptFormat.Reg).Text);
    }

    [Fact]
    public void ANameFromOutsideStaysInItsComment()
    {
        using var fx = new EngineFixture();
        var set = fx.Engine.ScriptsFor([Tweak("test.name", Value("D", 1)), Tweak("test.left", new PowerModeAction())]);
        var text = set.Write(ScriptFormat.PowerShell, false, "en", _ => "Bad\r\nRemove-Item C:\\\u0085Stop-Computer", "2.0.0").Text;
        Assert.DoesNotContain(text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries), l => l.StartsWith("Remove-Item", StringComparison.Ordinal) || l.StartsWith("Stop-Computer", StringComparison.Ordinal));
        Assert.DoesNotContain('\u0085', text);
    }

    /// <summary>A task name with a wildcard would reach other tasks as well.</summary>
    [Fact]
    public void ATaskNameWithAWildcardIsLeftOut()
    {
        using var fx = new EngineFixture();
        fx.Tasks.Enabled[@"\Test\*"] = true;
        Assert.Equal(0, Write(fx.Engine.ScriptsFor([Tweak("test.task", new ScheduledTaskAction { Path = @"\Test\*" })]), ScriptFormat.PowerShell).Written);
    }

    // ---------------- PowerShell ----------------

    /// <summary>
    /// As the engine: the change goes to the active plan and writes only its own side, the undo goes to the plan it was made in,
    /// also when another one is active now. A .reg file cannot do it.
    /// </summary>
    [Fact]
    public async Task APowerSettingIsWrittenWithPowercfg()
    {
        using var fx = new EngineFixture();
        fx.RestorePoints.Enabled = false;
        var t = Tweak("test.power", new PowerSettingAction { Subgroup = "SUB_SLEEP", Setting = "STANDBYIDLE", Ac = 0 });
        Guid group = PowerAliases.Resolve("SUB_SLEEP"), setting = PowerAliases.Resolve("STANDBYIDLE");
        fx.Power.Ac[(FakePower.Balanced, group, setting)] = 900;
        Assert.Contains($"\r\nInvoke-Powercfg /setacvalueindex SCHEME_CURRENT {group} {setting} 0\r\nInvoke-Powercfg /setactive SCHEME_CURRENT\r\n",
            Write(fx.Engine.ScriptsFor([t]), ScriptFormat.PowerShell).Text);
        Assert.Equal(ApplyOutcome.Applied, (await fx.Engine.ApplyAsync(t, Pc, Options)).Outcome);
        fx.Power.Active = FakePower.High;
        var undo = Write(fx.Engine.ScriptsForChanges(), ScriptFormat.PowerShell, undo: true).Text;
        Assert.Contains($"Invoke-Powercfg /setacvalueindex {FakePower.Balanced} {group} {setting} 900\r\n", undo);
        Assert.DoesNotContain("/setdcvalueindex", undo);
        Assert.Equal((0, 1), (Write(fx.Engine.ScriptsFor([t]), ScriptFormat.Reg).Written, Write(fx.Engine.ScriptsFor([t]), ScriptFormat.Reg).LeftOut.Count));
        AssertParses(undo);
    }

    /// <summary>The undo gives the hibernation file its size or type back, as the engine does.</summary>
    [Theory]
    [InlineData("Off", "/hibernate off")]
    [InlineData("On", "/hibernate on")]
    [InlineData("On;size=75;type=2", "/hibernate on|/hibernate /size 75")]
    [InlineData("On;size=0;type=1", "/hibernate on|/hibernate /size 0|/hibernate /type reduced")]
    [InlineData("On;size=0;type=2", "/hibernate on|/hibernate /type full")]
    public void HibernationComesBackWithItsFile(string value, string expected) =>
        Assert.Equal(expected.Split('|').Select(l => "Invoke-Powercfg " + l), new ScriptHibernation(value != "Off", HibernationAction.ParseFile(value)).PowerShell());

    /// <summary>The whole catalog as one script: PowerShell reads it without an error, and only the kinds that need Tunero are left out.</summary>
    [Fact]
    public void TheCatalogAsOneScriptIsValidPowerShell()
    {
        using var fx = new EngineFixture("{11111111-2222-3333-4444-555555555555}");
        var tweaks = Catalog.Visible.ToList();
        var set = fx.Engine.ScriptsFor(tweaks);
        var apply = Write(set, ScriptFormat.PowerShell);
        Assert.All(apply.LeftOut, t => Assert.Contains(t.Actions, a => a is not (RegistryAction or RegistryBitsAction or RegistryTokenAction or ServiceAction or ScheduledTaskAction or PowerSettingAction or HibernationAction)));
        Assert.True(apply.Written > 200, $"only {apply.Written} of {tweaks.Count}");
        Assert.Equal(tweaks.Count, apply.Written + apply.LeftOut.Count);
        AssertParses(apply.Text, Write(set, ScriptFormat.PowerShell, undo: true).Text);
    }

    /// <summary>The two functions of a script do what the engine does: on a stand-in for the registry, which PowerShell calls the same way.</summary>
    [Fact]
    public void TheFunctionsWriteWhatTheEngineWrites()
    {
        string?[] texts = [null, "", "Other=1;", "Token=0;Other=1;", " token = 0 ; Other=1", "Other=1;Token=0;Token=5;x", "Token", "a=b;Token=;"];
        string?[] values = ["1", null];
        var cases = texts.SelectMany(text => values.Select(value => (Text: text, Value: value))).ToList();
        uint[] numbers = [0, 1, 0x20, 0xFF, 0x80000001];
        (uint Mask, uint Bits)[] masks = [(0x20, 0x20), (0x20, 0), (0x80000001, 0x80000000)];

        var script = new StringBuilder();
        script.Append(new ScriptToken(Hive.User, "x", "n", "Token", "1").Function).Append('\n').Append(new ScriptBits(Hive.User, "x", "n", 1, 1).Function).Append('\n');
        script.Append("""
            $script:store = @{}
            $key = New-Object PSObject
            $key | Add-Member ScriptMethod GetValue { param($n, $d, $o) if ($script:store.ContainsKey($n)) { $script:store[$n] } else { $d } }
            $key | Add-Member ScriptMethod SetValue { param($n, $v, $k) $script:store[$n] = $v }
            $key | Add-Member ScriptMethod DeleteValue { param($n, $t) $script:store.Remove($n) }
            $key | Add-Member ScriptMethod Close { }
            $root = New-Object PSObject
            $root | Add-Member ScriptMethod CreateSubKey { param($p) $key }
            function Show { if ($script:store.ContainsKey('n')) { '[' + $script:store['n'] + ']' } else { 'none' } }

            """);
        var expected = new List<string>();
        foreach (var (text, value) in cases)
        {
            script.Append(text is null ? "$script:store = @{}\n" : $"$script:store = @{{ n = {TweakScript.Quote(text)} }}\n");
            script.Append(CultureInfo.InvariantCulture, $"Set-RegistryToken $root 'x' 'n' 'Token' {(value is null ? "$null" : $"'{value}'")}\nShow\n");
            var written = RegistryTokenAction.WithToken(text, "Token", value);
            expected.Add(written.Length == 0 ? "none" : $"[{written}]");
        }
        foreach (var number in numbers)
            foreach (var (mask, bits) in masks)
                foreach (var removeZero in new[] { false, true })
                {
                    script.Append(CultureInfo.InvariantCulture, $"$script:store = @{{ n = [int]({unchecked((int)number)}) }}\n");
                    script.Append(CultureInfo.InvariantCulture, $"Set-RegistryBits $root 'x' 'n' ({unchecked((int)mask)}) ({unchecked((int)bits)}) ${(removeZero ? "true" : "false")}\nShow\n");
                    var result = (number & ~mask) | bits;
                    expected.Add(removeZero && result == 0 ? "none" : $"[{unchecked((int)result).ToString(CultureInfo.InvariantCulture)}]");
                }
        Assert.Equal(expected, RunFile(script.ToString()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries));
    }

    // ---------------- helpers ----------------

    /// <summary>PowerShell reads the scripts as files, as it would to run them, and only reports what it cannot parse.</summary>
    private static void AssertParses(params string[] scripts)
    {
        var folder = TestFolders.Create("scripts");
        try
        {
            var files = scripts.Select((text, i) =>
            {
                var path = Path.Combine(folder, $"{i}.ps1");
                File.WriteAllBytes(path, new ScriptFile(ScriptFormat.PowerShell, text, 1, []).Bytes());
                return TweakScript.Quote(path);
            });
            var output = RunFile($$"""
                foreach ($file in @({{string.Join(", ", files)}})) {
                    $errors = $null
                    $null = [System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$null, [ref]$errors)
                    foreach ($e in $errors) { $e.Extent.StartLineNumber.ToString() + ': ' + $e.Message + ': ' + $e.Extent.Text }
                }
                'parsed'
                """);
            Assert.Equal("parsed", output.Trim());
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>Runs a script of this test, which only prints; never one that Tunero made.</summary>
    private static string RunFile(string script)
    {
        Assert.DoesNotContain("Win32.Registry", script);
        var folder = TestFolders.Create("print");
        try
        {
            var path = Path.Combine(folder, "test.ps1");
            File.WriteAllText(path, script, new UTF8Encoding(true));
            return Run("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", path]);
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private static string Run(string tool, string[] arguments)
    {
        var start = new ProcessStartInfo(ProcessHardening.ResolveSystemTool(tool), arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        ProcessHardening.Apply(start);
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0 && errors.Result.Length == 0, $"{tool}: {process.ExitCode} {errors.Result} {output}");
        return output;
    }

    /// <summary>Reads a .reg file into the sandbox of <paramref name="fx"/>: the four kinds of lines that a file of Tunero has.</summary>
    private static void Import(EngineFixture fx, string text)
    {
        (Hive Hive, string Path) key = (Hive.User, "");
        foreach (var line in text.Split("\r\n").Skip(1).Where(l => l.Length > 0 && l[0] != ';'))
        {
            if (line.StartsWith("[-", StringComparison.Ordinal))
            {
                var (hive, path) = Split(line[2..^1]);
                using var parent = fx.Registry.Open(hive, path[..path.LastIndexOf('\\')], writable: true);
                parent?.DeleteSubKeyTree(path[(path.LastIndexOf('\\') + 1)..], throwOnMissingSubKey: false);
            }
            else if (line[0] == '[')
            {
                key = Split(line[1..^1]);
            }
            else
            {
                var at = line[0] == '@' ? 1 : Regex.Match(line, "^\"(?:[^\"\\\\]|\\\\.)*\"").Length;
                var name = at == 1 ? "" : Plain(line[..at]);
                var data = line[(at + 1)..];
                if (data == "-") RegistryValue.Delete(fx.Registry, key.Hive, key.Path, name);
                else if (Read(data) is var (kind, value)) RegistryValue.Write(fx.Registry, key.Hive, key.Path, name, kind, value);
            }
        }

        static string Plain(string quoted) => Regex.Replace(quoted[1..^1], @"\\(.)", "$1");
        static (Hive, string) Split(string path) => path.StartsWith(@"HKEY_USERS\.DEFAULT\", StringComparison.Ordinal) ? (Hive.SignInScreen, path[20..])
            : path.StartsWith(@"HKEY_LOCAL_MACHINE\", StringComparison.Ordinal) ? (Hive.Machine, path[19..])
            : path.StartsWith(@"HKEY_CURRENT_USER\", StringComparison.Ordinal) ? (Hive.User, path[18..]) : throw new InvalidOperationException(path);
        static (string Kind, string Data) Read(string data)
        {
            if (data[0] == '"') return ("string", Plain(data));
            var bytes = data.StartsWith("dword:", StringComparison.Ordinal) ? [] : Convert.FromHexString(data[(data.IndexOf(':') + 1)..].Replace(",", ""));
            return data[..data.IndexOf(':')] switch
            {
                "dword" => ("dword", uint.Parse(data[6..], NumberStyles.HexNumber, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)),
                "hex(b)" => ("qword", BitConverter.ToUInt64(bytes).ToString(CultureInfo.InvariantCulture)),
                "hex(2)" => ("expandString", Encoding.Unicode.GetString(bytes)[..^1]),
                "hex(7)" => ("multiString", Encoding.Unicode.GetString(bytes)[..^2].Replace('\0', '\n')),
                "hex" => ("binary", Convert.ToHexString(bytes)),
                _ => throw new InvalidOperationException(data),
            };
        }
    }

    /// <summary>Every value of the sandbox, without the keys: what is empty does nothing (a .reg file cannot remove it).</summary>
    private static List<string> Values(EngineFixture fx)
    {
        var found = new List<string>();
        foreach (var hive in new[] { Hive.Machine, Hive.User, Hive.SignInScreen }) Add(hive, "");
        return found;

        void Add(Hive hive, string path)
        {
            using var key = fx.Registry.Open(hive, path, writable: false);
            if (key is null) return;
            foreach (var name in key.GetValueNames().Order(StringComparer.Ordinal)) found.Add($"{hive}\\{path}\\{name} = {RegistryValue.Read(fx.Registry, hive, path, name)}");
            foreach (var sub in key.GetSubKeyNames().Order(StringComparer.Ordinal)) Add(hive, path.Length == 0 ? sub : $@"{path}\{sub}");
        }
    }
}
