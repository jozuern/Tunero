namespace Optimizer.Core.Cleanup;

/// <summary>Files nobody touched for a while. One that is only online in a cloud folder takes no space here and is not counted.</summary>
public readonly record struct OldFiles(long Bytes, int Files)
{
    /// <summary>
    /// The files under <paramref name="folder"/> that neither came nor changed since <paramref name="before"/> (UTC). Names, sizes
    /// and dates only, no link is followed. For a folder of the user's own: it is counted to be looked through, never cleaned.
    /// </summary>
    public static OldFiles In(string folder, DateTime before)
    {
        long bytes = 0;
        var files = 0;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Offline | FileAttributes.System };
        try
        {
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", options))
            {
                // A copied or unpacked file keeps the date of its content: the day it came here counts as well.
                if (f.LastWriteTimeUtc >= before || f.CreationTimeUtc >= before) continue;
                bytes += f.Length;
                files++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return new OldFiles(bytes, files);
    }
}
