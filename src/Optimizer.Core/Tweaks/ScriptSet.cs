using System.Globalization;
using System.Text;
using Optimizer.Core.Actions;
using Optimizer.Core.Docs;

namespace Optimizer.Core.Tweaks;

public enum ScriptFormat { PowerShell, Reg }

/// <summary>One target of a change with what writes it; <paramref name="Step"/> is null when no script can.</summary>
public sealed record ScriptPart(TargetText Target, ScriptStep? Step);

/// <summary>A change in a script: what applies it, and what undoes it (null when the state before is not known).</summary>
public sealed record ScriptChange(TweakDefinition Tweak, IReadOnlyList<ScriptPart> Apply, IReadOnlyList<ScriptPart>? Undo);

/// <summary>A finished script, to be saved with <see cref="Bytes"/> or copied as <paramref name="Text"/>.</summary>
/// <param name="Written">How many changes it makes. 0: the text says only why.</param>
/// <param name="LeftOut">The changes it does not make; the text names each with the reason.</param>
public sealed record ScriptFile(ScriptFormat Format, string Text, int Written, IReadOnlyList<TweakDefinition> LeftOut)
{
    public string Extension => Format == ScriptFormat.Reg ? ".reg" : ".ps1";

    /// <summary>
    /// With the mark both programs go by: Windows PowerShell reads a file without one in the code page of the PC, and a .reg
    /// file of this version is UTF-16.
    /// </summary>
    public byte[] Bytes()
    {
        Encoding encoding = Format == ScriptFormat.Reg ? Encoding.Unicode : new UTF8Encoding(true);
        return [.. encoding.GetPreamble(), .. encoding.GetBytes(Text)];
    }
}

/// <summary>
/// Several changes as one script (<see cref="TweakEngine.ScriptsFor"/>, <see cref="TweakEngine.ScriptsForChanges"/>), with
/// the values the engine writes and an undo from the state before. A change goes in whole or not at all: half of one is a
/// state no page describes. What is left out stands at the top of the file as a comment.
/// </summary>
/// <param name="Changes">In the order they are applied; an undo runs the other way.</param>
public sealed record ScriptSet(IReadOnlyList<ScriptChange> Changes)
{
    /// <summary>A script can do all of this change, by the kinds of its actions: for a button, without reading the PC.</summary>
    public static bool Offers(TweakDefinition t) => t.Actions.Count > 0 && t.Actions.All(a => a switch
    {
        RegistryAction r => ScriptStep.Reaches(r.Hive),
        RegistryBitsAction or RegistryTokenAction or ServiceAction or ScheduledTaskAction => true,
        _ => false,
    });

    /// <param name="title">The name of a change in the language of the comments.</param>
    public ScriptFile Write(ScriptFormat format, bool undo, string lang, Func<TweakDefinition, string> title, string appVersion)
    {
        var labels = Labels.Current;
        var mark = format == ScriptFormat.Reg ? "; " : "# ";
        var body = new StringBuilder();
        var left = new List<(TweakDefinition Tweak, string Reason)>();
        var functions = new List<string>();
        var written = new List<TweakDefinition>();
        bool admin = false, user = false, keysStay = false;
        foreach (var change in undo ? Changes.Reverse() : Changes)
        {
            if ((undo ? change.Undo : change.Apply) is not { } parts)
            {
                left.Add((change.Tweak, Text("script.leftUnknown", title(change.Tweak))));
                continue;
            }
            if (parts.Count == 0)
            {
                left.Add((change.Tweak, Text("script.leftNothing", title(change.Tweak))));
                continue;
            }
            var lines = parts.Select(p => (p.Target, p.Step, Lines: format == ScriptFormat.Reg ? p.Step?.Reg() : p.Step?.PowerShell())).ToList();
            if (lines.Where(l => l.Lines is null).Select(l => labels.Render(lang, l.Target)).Distinct().ToList() is { Count: > 0 } missing)
            {
                left.Add((change.Tweak, Text(format == ScriptFormat.Reg ? "script.leftReg" : "script.leftPowerShell", title(change.Tweak), string.Join(", ", missing))));
                continue;
            }
            written.Add(change.Tweak);
            body.Append("\r\n").Append(mark).Append(OneLine(title(change.Tweak))).Append("\r\n");
            foreach (var (_, step, text) in lines)
            {
                admin |= step!.NeedsAdmin;
                user |= !step.NeedsAdmin;
                keysStay |= step is ScriptValue { Value.Existed: false, SettingKey: null, RemoveKeyUpTo: not null };
                if (step.Function is { } function && !functions.Contains(function)) functions.Add(function);
                foreach (var line in text!) body.Append(line).Append("\r\n");
            }
        }

        var head = new StringBuilder();
        if (format == ScriptFormat.Reg) head.Append(RegFile.Header).Append("\r\n\r\n");
        else if (admin) head.Append("#Requires -RunAsAdministrator\r\n");
        Comment(Text(undo ? "script.titleUndo" : "script.title", appVersion));
        Comment(Text(undo ? "script.noteUndo" : "script.note"));
        if (user) Comment(Text("script.user"));
        // Tunero stops a service it turns off; the script only sets the start type.
        if (written.Any(t => t.Restart || t.Actions.Any(a => a is ServiceAction { StopNow: true }))) Comment(Text("script.restart"));
        if (written.Any(t => t is { SignOut: true, Restart: false })) Comment(Text("script.signOut"));
        if (format == ScriptFormat.Reg && keysStay) Comment(Text("script.keysStay"));
        foreach (var (_, reason) in left) Comment(reason);
        if (format == ScriptFormat.PowerShell)
            foreach (var function in functions) head.Append("\r\n").Append(function.ReplaceLineEndings("\r\n")).Append("\r\n");
        return new ScriptFile(format, head.Append(body).ToString(), written.Count, left.Select(l => l.Tweak).ToList());

        void Comment(string text) => head.Append(mark).Append(OneLine(text)).Append("\r\n");
        string Text(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, labels.Get(lang, key), args);
    }

    /// <summary>A name from outside (a program, a service) cannot end the comment it stands in.</summary>
    private static string OneLine(string text) => new([.. text.ReplaceLineEndings(" ").Where(c => !char.IsControl(c))]);
}
