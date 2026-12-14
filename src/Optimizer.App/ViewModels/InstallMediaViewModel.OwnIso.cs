using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Optimizer.App.Services;
using Optimizer.Core;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Docs;
using Optimizer.Core.Logging;
using Optimizer.Core.Media;
using Optimizer.Core.Platform;
using Wpf.Ui.Controls;

namespace Optimizer.App.ViewModels;

public sealed partial class InstallMediaViewModel
{
    // ---- own ISO ----

    /// <summary>
    /// Looks at the own ISO file off the window's thread (whether it is there, and its length for the space), then reads
    /// what it holds (attaches it read-only, reads the install image's list, detaches). Without administrator rights
    /// nothing is attached: Build says so anyway. A newer pick replaces a read that still runs.
    /// </summary>
    private async Task ReadIsoAsync(string? path)
    {
        _isoRead?.Cancel();
        _isoInfo = null;
        _isoProblem = null;
        _isoBytes = null;
        _isoGeneration++;
        // Picked again (perhaps changed since): its images are read again, their apps too.
        foreach (var key in _imageApps.Keys.Where(k => string.Equals(k.Iso, path, StringComparison.OrdinalIgnoreCase)).ToList()) _imageApps.Remove(key);
        // A new ISO starts from this PC's edition: an image index means nothing in another ISO.
        Edition = null;
        ShowEditions();
        if (path is null) return;
        using var read = new CancellationTokenSource();
        _isoRead = read;
        IsReadingIso = true;
        Changed();
        IsoInfo? info = null;
        string? problem = null;
        try
        {
            // The demo's sample ISO is no file: nothing is looked at. A look a refresh started at the same file is shared.
            if (!_demo)
            {
                var bytes = await LookAtIso(path);
                read.Token.ThrowIfCancellationRequested();
                _isoBytes = bytes;
                OnPropertyChanged(nameof(NeededText));
            }
            // A file that is not there is not attached: Build names the missing ISO.
            if (_demo || (_system.Elevated && _isoBytes is not null)) info = await _system.ReadIso(path, read.Token);
        }
        catch (OperationCanceledException) when (read.IsCancellationRequested)
        {
            return;
        }
        catch (IsoAttachException ex)
        {
            Log.Warn("media", $"own ISO could not be read: {ex.Message}");
            problem = ex.InUse ? "Media_IsoInUse" : "Media_IsoReadFailed";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Whatever else went wrong, the read failed: the page says so (never "not Windows 11"), the log has the cause.
            Log.Error("media", "own ISO could not be read", ex);
            problem = "Media_IsoReadFailed";
        }
        finally
        {
            if (_isoRead == read)
            {
                _isoRead = null;
                IsReadingIso = false;
            }
        }
        if (read.IsCancellationRequested) return;
        _isoInfo = info;
        _isoProblem = problem;
        ShowEditions();
        ApplyWantedIsoEdition();
        Changed();
    }

    partial void OnIsReadingIsoChanged(bool value) => Changed();

    /// <summary>
    /// Looks at the own ISO file again, off the window's thread: when the page is shown (<paramref name="fromPage"/>) and
    /// before Build and Resume (it may have been deleted, replaced or its share gone since the read). A file that is gone is
    /// no longer built from; one that is back, or was replaced by a file of another length, is read again, the chosen
    /// edition kept where the file still holds it. Nothing while a read runs (it looks itself), while a build runs (its
    /// choices stay as they are) or in the demo; a newer pick or a switch to the download drops what this found, and so
    /// does a page look that ends while Build or Resume gets ready (they look themselves).
    /// </summary>
    private async Task RefreshIsoFileAsync(bool fromPage = false)
    {
        if (UseDownload || _demo || IsReadingIso || IsBuilding || IsoPath is not { } path) return;
        var generation = _isoGeneration;
        var before = _isoBytes;
        var bytes = await LookAtIso(path);
        if (generation != _isoGeneration || UseDownload || IsoPath != path || IsBuilding || (fromPage && IsPreparing) || bytes == before) return;
        if (bytes is null)
        {
            _isoBytes = null;
            Changed();
            return;
        }
        // A new read starts from this PC's edition: the one chosen now is asked for again (unless loaded choices still wait for theirs).
        if (_wantedIsoEdition is null && SelectedImage() is { } image)
        {
            _wantedIsoEdition = image.Edition ?? image.Name;
            _wantedIsoIndex = image.Index;
            _keptIsoEdition = Edition?.Text;
        }
        IsoLoading = ReadIsoAsync(path);
    }

    /// <summary>The look at the own ISO that runs now, shared by every refresh of the same file (each new one would wait for a share's timeout again).</summary>
    private (string Path, Task<long?> Length)? _look;

    private Task<long?> LookAtIso(string path)
    {
        if (_look is { } running && running.Path == path && !running.Length.IsCompleted) return running.Length;
        var look = LookAtIsoAsync(path);
        _look = (path, look);
        return look;
    }

    private async Task<long?> LookAtIsoAsync(string path)
    {
        try
        {
            return await _system.IsoLength(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Log.Warn("media", $"the own ISO could not be looked at: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    /// <summary>Picks an ISO and reads it; picking the same file again reads it again (after it was ejected in Explorer).</summary>
    [RelayCommand]
    private void PickIso()
    {
        if (_dialogs.PickOpenFile(Loc.Instance["Media_IsoFiles"], ".iso") is not { } path) return;
        _wantedIsoEdition = null;
        _wantedIsoIndex = null;
        _keptIsoEdition = null;
        UseDownload = false;
        if (string.Equals(path, IsoPath, StringComparison.OrdinalIgnoreCase))
        {
            // The spelling the page has (another letter case names the same file): its cached apps are found under it.
            IsoLoading = ReadIsoAsync(IsoPath);
            Changed();
        }
        else
        {
            IsoPath = path;
        }
    }
}
