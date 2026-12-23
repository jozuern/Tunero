namespace Optimizer.Core.Hardware.Probes;

/// <summary>
/// The folder OBS Studio records to, from its own settings: the profile in use, else every profile. OBS writes the
/// folder into the profile once its settings were saved; before that it records to the Videos folder and the file does
/// not say so, which reads as unknown here.
/// </summary>
internal static class ObsRecording
{
    /// <param name="roaming">The signed-in user's AppData\Roaming; null when it is not known.</param>
    /// <returns>Folders on local drives; none when OBS is not set up or records elsewhere (a network share), null when unknown.</returns>
    public static IReadOnlyList<string>? Folders(string? roaming)
    {
        if (roaming is null || !SoftwareProbe.IsLocalFolder(roaming)) return null;
        var obs = Path.Combine(roaming, "obs-studio");
        var profiles = GameRules.Entries(Path.Combine(obs, "basic", "profiles"), "*", directories: true);
        if (profiles.Count == 0) return [];
        // user.ini since OBS 31, global.ini before (it stays behind after the update, with the profile of that time).
        var current = new[] { "user.ini", "global.ini" }.Select(f => Value(GameRules.Text(Path.Combine(obs, f)), "Basic", "ProfileDir")).FirstOrDefault(p => p is not null);
        if (profiles.FirstOrDefault(p => string.Equals(Path.GetFileName(p), current, StringComparison.OrdinalIgnoreCase)) is { } used) profiles = [used];

        var folders = new List<string>();
        var known = false;
        foreach (var profile in profiles)
        {
            if (Folder(GameRules.Text(Path.Combine(profile, "basic.ini"))) is not { } folder) continue;
            known = true;
            // Only named, not opened: a network share is a real answer, but no drive of this PC.
            if (SoftwareProbe.IsLocalFolder(folder)) folders.Add(folder);
        }
        return known ? folders.Distinct(StringComparer.OrdinalIgnoreCase).ToList() : null;
    }

    /// <summary>The recording folder of a profile, chosen as OBS does: by output mode, and in the advanced one by the type of recording.</summary>
    private static string? Folder(string? ini)
    {
        if (ini is null) return null;
        var path = Value(ini, "Output", "Mode") is not "Advanced" ? Value(ini, "SimpleOutput", "FilePath")
            : Value(ini, "AdvOut", "RecType") is not "FFmpeg" ? Value(ini, "AdvOut", "RecFilePath")
            // The FFmpeg output can also go to an address instead of a file.
            : Value(ini, "AdvOut", "FFOutputToFile") is "false" ? null : Value(ini, "AdvOut", "FFFilePath");
        path = path?.Replace(@"\\", @"\").Replace('/', '\\').TrimEnd('\\');
        // A bare drive ("D:\") lost its backslash above.
        if (path is { Length: 2 }) path += @"\";
        return path is not null && Path.IsPathFullyQualified(path) && !path.Any(char.IsControl) ? path : null;
    }

    private static string? Value(string? ini, string section, string key)
    {
        var inside = false;
        foreach (var raw in ini?.Split('\n') ?? [])
        {
            var line = raw.Trim();
            if (line.StartsWith('[')) inside = line.Equals($"[{section}]", StringComparison.OrdinalIgnoreCase);
            else if (inside && line.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase) && line[(key.Length + 1)..].Trim() is { Length: > 0 } value) return value;
        }
        return null;
    }
}
