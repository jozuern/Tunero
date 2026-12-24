using System.Text.RegularExpressions;
using Optimizer.Core.Startup;

namespace Optimizer.Core.Catalog;

/// <summary>Known programs that start with Windows (Catalog/Data/startupapps.json): what each does, and what is missing while it is off.</summary>
public sealed class StartupProgramCatalog
{
    /// <summary>When the sources were last opened.</summary>
    public string Checked { get; init; } = "";

    public List<StartupProgram> Entries { get; init; } = [];

    /// <summary>
    /// The known program an entry runs, by the signer of its file and the file's name; null when none matches. An unsigned
    /// file only matches a program that is not signed either (<see cref="StartupProgram.IsSigned"/>): the page then says
    /// that its name proves nothing. A file with a damaged signature, or one that could not be checked, matches nothing.
    /// </summary>
    public StartupProgram? Find(SignatureInfo signature, StartupEntry entry) =>
        Find(signature, entry.ImagePath, entry.Kind == StartupKind.LogonTask ? entry.Target ?? entry.Name : null);

    /// <param name="path">The file the entry runs.</param>
    /// <param name="task">The path of the scheduled task; null for another kind of entry.</param>
    public StartupProgram? Find(SignatureInfo signature, string? path, string? task)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var signer = signature.Status switch
        {
            // Any trusted root is accepted, also one a program added: Microsoft's name counts only under its own roots.
            SignatureStatus.Signed when signature.Publisher is { Length: > 0 } p && !(signature.MicrosoftRoot == false && p.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase)) => p.Trim(),
            SignatureStatus.Unsigned => null,
            _ => "",
        };
        if (signer is "") return null;
        var file = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        return Entries.FirstOrDefault(e => e.Matches(signer, file, task));
    }
}

/// <summary>Whether a program's automatic start can go.</summary>
public enum StartupAdvice
{
    /// <summary>Only the automatic start is lost: the program works the same once opened.</summary>
    CanBeOff,

    /// <summary>Something people may use is missing until the program is opened (messages, sync, device settings).</summary>
    YourChoice,

    /// <summary>Security, drivers, touchpad, sound, anti-cheat.</summary>
    BetterOn,
}

public sealed class StartupProgram
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>The signer's name of a valid signature; null for a program that is not signed.</summary>
    public string? Publisher { get; init; }

    /// <summary>The file name of the program an entry runs.</summary>
    public required string File { get; init; }

    /// <summary>The path of the scheduled task; entries with one are for that task only and come first in the file.</summary>
    public string? Task { get; init; }

    /// <summary>An updater: what is missing while it is off also holds for a task that runs on a schedule.</summary>
    public bool AnyTrigger { get; init; }

    public required StartupAdvice Advice { get; init; }

    public required string WhatEn { get; init; }
    public required string WhatDe { get; init; }
    public required string OffEn { get; init; }
    public required string OffDe { get; init; }

    /// <summary>False: the signer's name was not confirmed on one of the program's own files.</summary>
    public bool Verified { get; init; } = true;

    /// <summary>Where the signer's name was read.</summary>
    public string Evidence { get; init; } = "";

    public List<string> Sources { get; init; } = [];

    public bool IsSigned => Publisher is not null;

    /// <summary>What it does, in one sentence.</summary>
    public string What(string lang) => Bilingual.Pick(lang, WhatEn, WhatDe);

    /// <summary>What is missing while it does not start on its own.</summary>
    public string Off(string lang) => Bilingual.Pick(lang, OffEn, OffDe);

    /// <summary>
    /// The advice and <see cref="Off"/> are about the start with Windows. Another task of the same program (a repair, a
    /// report once a week) is only covered when the entry names that task or is an updater.
    /// </summary>
    public bool Covers(StartupEntry entry) => entry.Kind switch
    {
        StartupKind.LogonTask => entry.StartsWithWindows || Task is not null || AnyTrigger,
        StartupKind.RunKey or StartupKind.StartupFolder or StartupKind.PolicyRun => true,
        // RunOnce runs a last step of an installation once, not the program at every start.
        _ => false,
    };

    private Regex? _publisher, _file, _task;

    /// <param name="signer">Null for a file without a signature.</param>
    /// <param name="task">The path of the scheduled task; null for another kind of entry.</param>
    internal bool Matches(string? signer, string file, string? task) =>
        (Publisher is null ? signer is null : signer is not null && (_publisher ??= Pattern(Publisher)).IsMatch(signer))
        && (_file ??= Pattern(File)).IsMatch(file)
        && (Task is null || task is not null && (_task ??= Pattern(Task)).IsMatch(task));

    // Kept: every entry of the PC is compared with every program, more patterns than the static Regex cache holds.
    private static Regex Pattern(string pattern) => new(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}
