using System.Collections.Concurrent;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core.Startup;

namespace Optimizer.App.ViewModels;

/// <summary>
/// Asks VirusTotal about files by their hash (opt-in, with the user's own key), one check at a time for every table of the
/// place Startup: the free key allows four lookups a minute, whichever page asks.
/// </summary>
public sealed partial class VirusTotalCheck(IPageHost owner) : ObservableObject
{
    private CancellationTokenSource? _cancel;

    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isChecking;

    /// <summary>The running check has enough files that the free key's pace (4 lookups a minute) makes it take minutes.</summary>
    [ObservableProperty] private bool _takesMinutes;

    /// <summary>
    /// The lookups are spaced by <paramref name="spacing"/>, so the check of <paramref name="files"/> files takes at least
    /// (files - 1) times that: from two minutes on, the status line says it can take several minutes.
    /// </summary>
    public static bool TakesMinutesFor(int files, TimeSpan spacing) => files > 1 && (files - 1) * spacing >= TimeSpan.FromMinutes(2);

    /// <summary>Looks one file up; null when it is left out (not readable for the signed-in user, or in use). Tests give their own.</summary>
    internal Func<string, CancellationToken, Task<VirusTotalResult?>>? LookUpFile { get; set; }

    /// <summary>A file's result has arrived: every row that runs it shows it.</summary>
    internal event Action<string, VirusTotalResult>? Found;

    /// <summary>
    /// The results of this session by file: a check takes 15 seconds a file, and the rows are built again after a delete,
    /// Refresh or a language switch. A result counts while the file is the one that was looked up.
    /// </summary>
    private readonly ConcurrentDictionary<string, (VirusTotalResult Result, FileState File)> _results = new(StringComparer.OrdinalIgnoreCase);

    private readonly record struct FileState(DateTime Written, long Size)
    {
        /// <summary>Null for a file that is not there.</summary>
        public static FileState? Of(string path)
        {
            try
            {
                return new FileInfo(path) is { Exists: true } file ? new FileState(file.LastWriteTimeUtc, file.Length) : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return null;
            }
        }
    }

    /// <summary>What an earlier check said about this file, while it is the same one. Reads the file's date: for a background thread.</summary>
    internal VirusTotalResult? Known(string? path) => path is not null && _results.TryGetValue(path, out var known) && FileState.Of(path) == known.File ? known.Result : null;

    /// <summary>All that <see cref="Known"/> knows, by file: for a page that builds its rows in the window's thread. Reads the files' dates too.</summary>
    internal IReadOnlyDictionary<string, VirusTotalResult> AllKnown() =>
        _results.Keys.Select(path => (path, Result: Known(path))).Where(k => k.Result is not null).ToDictionary(k => k.path, k => k.Result!, StringComparer.OrdinalIgnoreCase);

    /// <summary>An answer about the file itself; one about the lookup (too many, a rejected key) is not kept.</summary>
    internal static bool IsAboutFile(VirusTotalResult result) => result.Verdict is not (VirusTotalVerdict.RateLimited or VirusTotalVerdict.InvalidKey or VirusTotalVerdict.Error);

    /// <summary>The list is not complete yet: nothing is asked.</summary>
    internal void Wait() => Status = Loc.Instance["Startup_SnapshotWait"];

    internal async Task CheckAsync(IEnumerable<string> paths)
    {
        if (IsChecking) return;
        if (owner.VirusTotalKey is not { Length: > 0 } key)
        {
            Status = Loc.Instance["Vt_NoKey"];
            return;
        }
        var cancel = _cancel = new CancellationTokenSource();
        IsChecking = true;
        try
        {
            using var client = new VirusTotalClient(key);
            var wanted = paths.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var files = await Task.Run(() => wanted.Where(File.Exists).ToList());
            TakesMinutes = TakesMinutesFor(files.Count, client.Spacing);
            var done = 0;
            foreach (var path in files)
            {
                cancel.Token.ThrowIfCancellationRequested();
                Status = Loc.Instance.Format("Vt_Progress", ++done, files.Count);
                var file = await Task.Run(() => FileState.Of(path));
                if (await (LookUpFile?.Invoke(path, cancel.Token) ?? LookUpAsync(client, path, cancel.Token)) is not { } result) continue;
                if (file is { } state && IsAboutFile(result))
                    _results[path] = (result, state);
                Found?.Invoke(path, result);
                if (result.Verdict is VirusTotalVerdict.InvalidKey)
                {
                    Status = Loc.Instance["Vt_InvalidKey"];
                    return;
                }
            }
            Status = Loc.Instance["Vt_Done"];
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Status = Loc.Instance["Vt_Stopped"];
        }
        finally
        {
            IsChecking = false;
            TakesMinutes = false;
            cancel.Dispose();
            _cancel = null;
        }
    }

    private async Task<VirusTotalResult?> LookUpAsync(VirusTotalClient client, string path, CancellationToken ct)
    {
        string hash;
        try
        {
            var userSid = owner.Services.UserSid;
            if (!await Task.Run(() => VirusTotalClient.UserCanRead(path, userSid), ct)) return null;
            hash = await Task.Run(() => VirusTotalClient.Sha256(path), ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // locked or removed meanwhile: the other files are still checked
        }
        return await client.LookupAsync(hash, ct);
    }

    [RelayCommand]
    private void Stop() => _cancel?.Cancel();
}
