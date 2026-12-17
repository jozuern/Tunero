using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Optimizer.Core.Startup;

/// <summary>
/// Signature results of earlier sessions, for the lists that check hundreds of files at once (Startup, Services and the
/// startup check of the scan): WinVerifyTrust reads every byte of a file, which took seconds for a few hundred, and most
/// of them never change. A result counts only for the same unchanged file. Its key (<see cref="SignatureVerifier"/>) holds
/// the file's NTFS change journal number (USN), which Windows raises on every write, rename and change of times or
/// attributes and which no program can set back, beside the volume, file id, size and times. Results are kept for
/// <see cref="MaxAge"/> and all dropped when the Windows build changes: an update can add or replace the catalogs that
/// sign Windows' own files.
/// </summary>
internal sealed class SignatureMemory
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    private const string Header = "tunero-signatures 1";

    private readonly ConcurrentDictionary<string, (SignatureInfo Info, DateTime VerifiedAt)> _entries = new(StringComparer.OrdinalIgnoreCase);
    private int _changed;

    /// <summary>Results were added since the last <see cref="Serialize"/>.</summary>
    public bool Changed => Volatile.Read(ref _changed) != 0;

    public int Count => _entries.Count;

    public bool TryGet(string key, DateTime now, out SignatureInfo info)
    {
        if (_entries.TryGetValue(key, out var entry) && now - entry.VerifiedAt < MaxAge && entry.VerifiedAt <= now)
        {
            info = entry.Info;
            return true;
        }
        info = null!;
        return false;
    }

    /// <summary>Only final results: a passing error is checked again next time.</summary>
    public void Add(string key, SignatureInfo info, DateTime now)
    {
        if (info.Status == SignatureStatus.Error || !Storable(key) || !Storable(info.Publisher) || !Storable(info.RootThumbprint)) return;
        _entries[key] = (info, now);
        Volatile.Write(ref _changed, 1);
    }

    /// <summary>The kept results for <paramref name="windowsBuild"/>; anything unreadable, older or from another build is left out.</summary>
    public static SignatureMemory Parse(string? text, string windowsBuild, DateTime now)
    {
        var memory = new SignatureMemory();
        if (string.IsNullOrEmpty(text)) return memory;
        var lines = text.Split('\n');
        if (lines.Length < 2 || lines[0].TrimEnd('\r') != Header || lines[1].TrimEnd('\r') != windowsBuild) return memory;
        foreach (var raw in lines.Skip(2))
        {
            var f = raw.TrimEnd('\r').Split('\t');
            if (f.Length != 7 || f[0].Length == 0) continue;
            if (!Enum.TryParse<SignatureStatus>(f[1], out var status) || status == SignatureStatus.Error || !Enum.IsDefined(status)) continue;
            if (f[3] is not ("0" or "1") || f[4] is not ("" or "0" or "1")) continue;
            if (!long.TryParse(f[6], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks) || ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks) continue;
            var at = new DateTime(ticks, DateTimeKind.Utc);
            if (at > now || now - at >= MaxAge) continue;
            bool? microsoftRoot = f[4] switch { "1" => true, "0" => false, _ => null };
            memory._entries[f[0]] = (new SignatureInfo(status, NullIfEmpty(f[2]), f[3] == "1", microsoftRoot, NullIfEmpty(f[5])), at);
        }
        return memory;
    }

    /// <summary>The results still within <see cref="MaxAge"/>, one per line; clears <see cref="Changed"/>.</summary>
    public string Serialize(string windowsBuild, DateTime now)
    {
        Volatile.Write(ref _changed, 0);
        var text = new StringBuilder().Append(Header).Append('\n').Append(windowsBuild).Append('\n');
        foreach (var (key, (info, at)) in _entries)
        {
            if (now - at >= MaxAge || at > now) continue;
            text.Append(key).Append('\t').Append(info.Status).Append('\t').Append(info.Publisher).Append('\t').Append(info.Catalog ? '1' : '0').Append('\t')
                .Append(info.MicrosoftRoot switch { true => "1", false => "0", null => "" }).Append('\t').Append(info.RootThumbprint).Append('\t')
                .Append(at.Ticks.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }
        return text.ToString();
    }

    private static bool Storable(string? s) => s is null || s.IndexOfAny(['\t', '\r', '\n']) < 0;

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
}
