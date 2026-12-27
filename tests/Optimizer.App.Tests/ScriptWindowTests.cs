using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows.Input;
using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.App.Views;
using Optimizer.Core.Actions;
using Optimizer.Core.Tests;
using Optimizer.Core.Tweaks;
using Wpf.Ui.Controls;
using static Optimizer.App.Tests.RealWindow;

namespace Optimizer.App.Tests;

/// <summary>The script window: what it shows, copies and saves. Nothing is run, and files go to a test folder only.</summary>
[Collection(nameof(ChangeGateCollection))]
public sealed class ScriptWindowTests : IDisposable
{
    private readonly string _folder = TestFolders.Create("script-window");
    private readonly EngineFixture _pc = new();
    private readonly FakeDialogs _dialogs = new();
    private readonly List<string> _copied = [];

    public void Dispose()
    {
        _pc.Dispose();
        TestFolders.Delete(_folder);
    }

    private static TweakDefinition Tweak(string id, params TweakAction[] actions) =>
        new() { Id = id, Category = "Test", Impact = new ImpactInfo { Effect = ["none"] }, Actions = [.. actions] };

    private static RegistryAction Value(string name) => new() { Hive = Hive.User, Path = @"Software\Test\Window", Name = name, Value = JsonSerializer.SerializeToElement(1) };

    private static readonly TweakDefinition Setting = Tweak("test.setting", Value("Setting")), Service = Tweak("test.service", new ServiceAction { Name = "Spooler" });

    private ScriptViewModel Window(params TweakDefinition[] tweaks) => new(_pc.Engine.ScriptsFor(tweaks), "Two changes", _dialogs, new DateTime(2026, 12, 27))
    {
        CopyText = text => { _copied.Add(text); return true; },
        Say = _ => { },
    };

    /// <summary>The choices change the text at once, and what one kind of file cannot hold is counted above it.</summary>
    [Fact]
    public void TheTextFollowsTheChoices()
    {
        var vm = Window(Setting, Service);
        Assert.True(vm.IsPowerShell);
        Assert.StartsWith("Windows Registry Editor", With(vm, reg: true).Text, StringComparison.Ordinal);
        Assert.False(vm.IsPowerShell);
        Assert.Equal(Loc.Instance.Format("ScriptWindow_LeftOut", 1, 2), vm.LeftOutText);
        Assert.Contains("SetValue('HKEY_CURRENT_USER", With(vm, reg: false).Text, StringComparison.Ordinal);
        vm.IsUndo = true;
        Assert.Contains("DeleteValue('Setting'", vm.Text, StringComparison.Ordinal);
    }

    /// <summary>Nothing in it: the text says why, and there is nothing to copy or save.</summary>
    [Fact]
    public void AnEmptyScriptCannotBeTaken()
    {
        var vm = With(Window(Service), reg: true);
        Assert.Equal((false, Loc.Instance["ScriptWindow_NoReg"]), (vm.HasChanges, vm.LeftOutText));
        Assert.False(vm.CopyCommand.CanExecute(null));
        Assert.False(vm.SaveCommand.CanExecute(null));
    }

    /// <summary>What is copied and saved is the text that shows; a file has the mark its program goes by.</summary>
    [Theory]
    [InlineData(false, ".ps1")]
    [InlineData(true, ".reg")]
    public async Task CopiesAndSavesWhatItShows(bool reg, string extension)
    {
        var vm = With(Window(Setting), reg);
        Assert.Null(vm.LeftOutText);
        vm.CopyCommand.Execute(null);
        Assert.Equal([vm.Text], _copied);
        Assert.Equal((Loc.Instance["Report_Copied"], InfoBarSeverity.Success), (vm.Status, vm.StatusSeverity));

        await vm.SaveCommand.ExecuteAsync(null); // cancelled
        Assert.Empty(Directory.GetFiles(_folder));
        _dialogs.SaveFile = Path.Combine(_folder, "script" + extension);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(extension, _dialogs.SaveRequests[^1].Extension);
        Assert.EndsWith("2026-12-27" + extension, _dialogs.SaveRequests[^1].Name, StringComparison.Ordinal);
        var bytes = await File.ReadAllBytesAsync(_dialogs.SaveFile);
        Encoding encoding = reg ? Encoding.Unicode : new UTF8Encoding(true);
        Assert.Equal(encoding.GetPreamble(), bytes[..encoding.GetPreamble().Length]);
        Assert.Equal(vm.Text, encoding.GetString(bytes[encoding.GetPreamble().Length..]));

        // The words about the last file are none about the next one.
        vm.IsUndo = true;
        Assert.False(vm.HasStatus);
    }

    private static ScriptViewModel With(ScriptViewModel vm, bool reg)
    {
        vm.IsReg = reg;
        return vm;
    }
}

/// <summary>The script window on the desktop nobody sees: Enter copies, Escape closes, and with nothing to copy the choices have the keyboard.</summary>
[Collection(nameof(RealWindowCollection))]
public sealed class ScriptWindowShownTests(RealWindow real)
{
    private const string Id = "explorer.fileExtensions";

    [Fact]
    public void TheKeyboardStartsWhereTheWindowIsFor()
    {
        using var fixture = new WindowFixture(Id);
        real.Run(fixture, async window =>
        {
            await fixture.Vm.ScanAsync();
            await fixture.Vm.ShowTweakScriptCommand.ExecuteAsync(fixture.Vm.Tweaks.Single(t => t.Tweak.Id == Id));
            var dialog = new ScriptWindow(fixture.App.Dialogs.Scripts[^1]) { Owner = window };
            dialog.Show();
            await Settle();
            Assert.Same(dialog.CopyButton, Keyboard.FocusedElement);
            Assert.StartsWith("#", dialog.ScriptText.Text, StringComparison.Ordinal);
            Assert.True(dialog.ScriptText.ActualHeight > 200, $"the text is {dialog.ScriptText.ActualHeight} px high");
            dialog.Close();

            // What no script can do: the reason stands there, and nothing can be copied.
            var nothing = TweakCatalog.Current.Get("power.gamingPlan")!;
            dialog = new ScriptWindow(new ScriptViewModel(new ScriptSet([new ScriptChange(nothing, [new ScriptPart(TargetText.Verbatim("plan"), null)], null)]), "Plan", fixture.App.Dialogs, DateTime.Now)) { Owner = window };
            dialog.Show();
            await Settle();
            Assert.False(dialog.CopyButton.IsEnabled);
            Assert.Same(dialog.PowerShell, Keyboard.FocusedElement);
            dialog.Close();
        });
    }
}
