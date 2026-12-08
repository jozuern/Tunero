using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Optimizer.Core.Backup;
using Optimizer.Core.Catalog;
using Optimizer.Core.Debloat;
using Optimizer.Core.Platform;
using AppLog = Optimizer.Core.Logging.Log;

namespace Optimizer.Core.Media;

/// <summary>
/// A build's work folder (absolute path) and its lock file <see cref="MediaBuild.LockFileName"/>, held open without
/// sharing until disposed: <see cref="MediaBuild.CleanLeftoversAsync"/> leaves the folder alone while it is held.
/// </summary>
public sealed class WorkFolder : IDisposable
{
    private FileStream? _lock;

    private WorkFolder(string path, FileStream lockFile)
    {
        Path = path;
        _lock = lockFile;
    }

    public string Path { get; }

    /// <summary>Creates the lock file in <paramref name="path"/> (it must not exist yet) and holds it.</summary>
    public static WorkFolder Hold(string path) =>
        new(path, new FileStream(System.IO.Path.Combine(path, MediaBuild.LockFileName), FileMode.CreateNew, FileAccess.Write, FileShare.None));

    /// <summary>
    /// Holds the lock file of a saved build again for its resume (created when it is missing). IOException while another
    /// build holds it, or when the lock file is or lies in a link.
    /// </summary>
    public static WorkFolder Reopen(string path)
    {
        var file = System.IO.Path.Combine(path, MediaBuild.LockFileName);
        if (!SafeDelete.HasNoLinks(file)) throw new IOException($"{file} is or lies in a link.");
        return new(path, new FileStream(file, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None));
    }

    public void Dispose()
    {
        _lock?.Dispose();
        _lock = null;
    }
}
