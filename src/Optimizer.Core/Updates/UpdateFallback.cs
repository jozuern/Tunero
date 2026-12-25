using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Optimizer.Core.Logging;
using Optimizer.Core.Platform;

namespace Optimizer.Core.Updates;

/// <summary>
/// The way back after a self-update: the previous exe (".old", <see cref="Updater.Install"/>) stays until the new version
/// has finished its first scan, because a version that fails on this one PC would otherwise leave its user without the app
/// that undoes the changes. <see cref="Begin"/> runs before anything of the window loads and says when the last start of
/// this version never got that far; the caller then asks and calls <see cref="GoBack"/> or <see cref="TryAgain"/>.
/// <para>
/// The exe usually lies in a folder every program of the user can write to, and going back starts it with this process's
/// administrator rights. So the previous exe counts only when it is signed by Tunero's publisher and older than this
/// version, and its hash is kept in the admin-only data folder from the first start on: a file swapped later is not started.
/// Everything here works for an update from a version that did not know the fallback yet.
/// </para>
/// </summary>
/// <param name="runningExe">This process's exe, the one the update put in place.</param>
/// <param name="folder">The data folder's updates folder (<see cref="DataPaths.Updates"/>), where the record goes.</param>
/// <param name="version">This version.</param>
/// <param name="isTrusted">Whether a file is signed by the publisher (<see cref="AppInstall.IsTrustedFile"/>; tests: a fake).</param>
/// <param name="versionOf">The version in a file's resources (tests: a fake).</param>
/// <param name="startOf">When the process with this id started (UTC ticks); null when it is gone (tests: a fake).</param>
public sealed class UpdateFallback(string runningExe, string folder, Version version, Func<string, bool>? isTrusted = null,
    Func<string, Version?>? versionOf = null, Func<int, long?>? startOf = null)
{
    /// <summary>The record in <see cref="DataPaths.Updates"/>; the exe files beside it are downloads.</summary>
    public const string RecordName = "previous.json";

    private const string Suffix = ".old";

    /// <summary>
    /// The version before is still beside <paramref name="exe"/>: it can come back, so nothing may get a form that it does not
    /// know yet. By the file, not by the record: the record is only there from the first start of the window on, and it does
    /// not say which copy it is about.
    /// </summary>
    public static bool IsOpen(string exe) => File.Exists(exe + Suffix);

    /// <param name="Version">The version the update installed.</param>
    /// <param name="Previous">The version of the exe that was replaced.</param>
    /// <param name="Sha256">Its hash when the new version started for the first time.</param>
    /// <param name="StartedBy">The process whose start has not got through its first scan (yet); 0: none.</param>
    /// <param name="StartedAt">That process's start time (UTC ticks), since Windows uses process ids again.</param>
    private sealed record Record(string Version, string Previous, string Sha256, int StartedBy = 0, long StartedAt = 0, int Format = 1);

    private readonly Func<string, bool> _isTrusted = isTrusted ?? AppInstall.IsTrustedFile;
    private readonly Func<string, Version?> _versionOf = versionOf ?? (path => Version.TryParse(FileVersionInfo.GetVersionInfo(path).ProductVersion, out var v) ? v : null);
    private readonly Func<int, long?> _startOf = startOf ?? StartOf;

    private string Old => runningExe + Suffix;
    private string RecordFile => Path.Combine(folder, RecordName);

    private Record? _record;

    /// <summary>The previous version is still there to go back to.</summary>
    public bool Available => _record is not null;

    /// <summary>
    /// A start of the window. Returns the previous version ("1.8.5") when the last start of this version did not get through
    /// its first scan: nothing is noted then until the user has chosen. Null for every other start, which is noted as the
    /// one that has to get through now.
    /// </summary>
    public string? Begin()
    {
        try
        {
            if (!File.Exists(Old))
            {
                Finish();
                return null;
            }
            _record = Read() is { } known && known.Version == version.ToString(3) ? known : Adopt();
            if (_record is null)
            {
                // Not a version to go back to (unsigned, newer, or not readable): it goes, as every previous exe did before.
                Finish();
                return null;
            }
            if (_record.StartedBy == 0) TryAgain();
            // A window of another session is still at it: neither its failure nor this start's to note.
            else if (_startOf(_record.StartedBy) != _record.StartedAt) return _record.Previous;
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("update", $"the previous exe could not be looked at: {ex.Message}");
            return null;
        }
    }

    /// <summary>Notes this start as the one that has to get through (the user chose to try again).</summary>
    public void TryAgain()
    {
        if (_record is null) return;
        var id = Environment.ProcessId;
        Write(_record with { StartedBy = id, StartedAt = _startOf(id) ?? 0 });
    }

    /// <summary>The user closed the window before its first scan had finished: that is no failed start.</summary>
    public void ClosedEarly()
    {
        if (_record is { StartedBy: not 0 } record && record.StartedBy == Environment.ProcessId) Write(record with { StartedBy = 0, StartedAt = 0 });
    }

    /// <summary>The first scan is through: this version works here. The previous exe, the record and the downloads go.</summary>
    public void Finish()
    {
        _record = null;
        Updater.CleanUp(runningExe, folder);
        DeleteRecord();
    }

    private void DeleteRecord()
    {
        try
        {
            if (File.Exists(RecordFile)) File.Delete(RecordFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("update", $"{RecordName} not removed: {ex.Message}");
        }
    }

    /// <summary>
    /// Puts the previous exe back in this one's place and starts it with <paramref name="start"/>, only with the hash that
    /// was recorded. This exe, which still runs, takes the name ".old": every version removes that at its start. False, with
    /// everything where it was, when the previous exe was changed, cannot be moved or does not start.
    /// </summary>
    public bool GoBack(Action<string> start)
    {
        if (_record is not { } record) return false;
        try
        {
            using var pin = SafeDelete.Pin(Path.GetDirectoryName(Path.GetFullPath(runningExe))!, allowRoot: true);
            if (pin is null) return false;
            // Held against writing while it moves and starts; delete sharing is what lets it be renamed.
            using var hold = new FileStream(Old, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (!Convert.ToHexString(SHA256.HashData(hold)).Equals(record.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                Log.Error("update", $"{Old} is not the exe the update replaced; not started");
                return false;
            }
            Swap();
            try
            {
                if (Updater.StartVerified(runningExe, record.Sha256, start))
                {
                    Log.Info("update", "went back to the previous version", new { from = record.Version, to = record.Previous });
                    _record = null;
                    DeleteRecord();
                    return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Log.Error("update", "the previous version did not start", ex);
            }
            Swap();
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("update", "the previous version could not be put back", ex);
            return false;
        }
    }

    /// <summary>The exe and ".old" change places; when a step fails, the steps before it are taken back and the error is thrown.</summary>
    private void Swap()
    {
        var aside = runningExe + ".new";
        if (Path.Exists(aside)) SafeDelete.DeleteEntry(aside);
        File.Move(runningExe, aside);
        try
        {
            File.Move(Old, runningExe);
        }
        catch
        {
            File.Move(aside, runningExe);
            throw;
        }
        try
        {
            File.Move(aside, Old);
        }
        catch
        {
            File.Move(runningExe, Old);
            File.Move(aside, runningExe);
            throw;
        }
    }

    /// <summary>The first start after an update: checks the previous exe and records its version and hash.</summary>
    private Record? Adopt()
    {
        // Held without write or delete sharing: the signature, the version and the hash are those of one file.
        using var hold = new FileStream(Old, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!SafeDelete.ResolvesToItself(Old) || !_isTrusted(Old) || _versionOf(Old) is not { Build: >= 0 } previous || previous >= version) return null;
        return new Record(version.ToString(3), previous.ToString(3), Convert.ToHexString(SHA256.HashData(hold)));
    }

    private Record? Read()
    {
        try
        {
            return File.Exists(RecordFile) && JsonSerializer.Deserialize<Record>(File.ReadAllText(RecordFile)) is { Format: 1, Sha256.Length: 64, Previous.Length: > 0 } record ? record : null;
        }
        catch (JsonException ex)
        {
            Log.Warn("update", $"{RecordName} not readable: {ex.Message}");
            return null;
        }
    }

    private void Write(Record record)
    {
        _record = record;
        try
        {
            Directory.CreateDirectory(folder);
            DurableFile.WriteAllText(RecordFile, JsonSerializer.Serialize(record));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("update", $"{RecordName} not written: {ex.Message}");
        }
    }

    private static long? StartOf(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }
}
