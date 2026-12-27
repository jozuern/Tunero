using Optimizer.App.Services;
using Optimizer.App.ViewModels;
using Optimizer.Core.Actions;
using Optimizer.Core.Catalog;
using Optimizer.Core.Services;
using Optimizer.Core.Startup;

namespace Optimizer.App.Tests;

/// <summary>Hand-made entries for the tables of the place Startup, with their signatures set; nothing is read from this PC.</summary>
internal static class StartTestRows
{
    public static readonly SignatureInfo OfWindows = new(SignatureStatus.Signed, "Microsoft Windows", Catalog: true, MicrosoftRoot: true);
    public static readonly SignatureInfo Vendor = new(SignatureStatus.Signed, "Valve Corp.", Catalog: false, MicrosoftRoot: false);
    public static readonly SignatureInfo Unsigned = new(SignatureStatus.Unsigned, null, Catalog: false);

    public static StartupEntry Entry(StartupKind kind, string name, bool? enabled = true, bool startsWithWindows = true) =>
        new(kind, name, $@"C:\Programs\{name}.exe", $@"C:\Programs\{name}.exe", $@"HKCU\Test\{kind}", Hive.User, enabled, $"{kind}:{name}")
        {
            StartsWithWindows = startsWithWindows,
            // What the scanner stores for the switch: the approved key, the task's path, the service or the CLSID.
            Target = kind switch
            {
                StartupKind.RunKey => @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run",
                StartupKind.StartupFolder => $@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder|{name}.lnk",
                StartupKind.LogonTask => $@"\Vendor\{name}",
                StartupKind.ShellExtension => "{00000000-0000-0000-0000-000000000001}",
                _ => name.Replace(" ", "", StringComparison.Ordinal),
            },
        };

    public static StartupRow Row(StartupEntry entry, SignatureInfo signature, StartupProgram? program = null, StartupRow.Live? now = null)
    {
        var row = new StartupRow(entry, Loc.Instance.Language, null!, null!) { Now = now ?? new() };
        row.SetSignature(signature, runsScriptHost: false, Loc.Instance.Language, program: program);
        return row;
    }

    public static ServiceRow Service(string name, string displayName, ServiceStart start = ServiceStart.Automatic, bool running = true, SignatureInfo? signature = null, string? description = null) =>
        new(name, displayName, description, start, running, $@"C:\Programs\{name}.exe", $@"C:\Programs\{name}.exe", null) { Signature = signature ?? Vendor };

    /// <summary>The names a table lists now, a heading in brackets.</summary>
    public static string[] Listed(this StartTable table) => [.. table.Rows.Select(r => r is StartGroup group ? $"[{group.Name}]" : ((StartLine)r).Name)];

    /// <summary>The names a table lists now, without the headings.</summary>
    public static string[] Names(this StartTable table) => [.. table.Rows.OfType<StartLine>().Select(l => l.Name)];

    public static StartLine Named(this StartTable table, string name) => table.Lines.Single(l => l.Name == name);

    /// <summary>The filters that are there now, each with its number.</summary>
    public static Dictionary<string, int?> Numbers(this StartTable table) => table.Chips.All.Where(c => c.IsShown).ToDictionary(c => c.Key, c => c.Count);
}
