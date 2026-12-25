namespace Optimizer.Core.Platform;

/// <summary>
/// Writes a small data file so that a power loss or a crash leaves either the old or the new content, never a cut-off
/// one: written to a temporary file next to it, flushed to the disk, then moved over the old file.
/// </summary>
public static class DurableFile
{
    /// <param name="prepare">
    /// Runs on the temporary file before it replaces the old one (to set its owner: a rename keeps it). When it throws,
    /// the old file stays as it was.
    /// </param>
    public static void WriteAllText(string file, string text, Action<string>? prepare = null)
    {
        var tmp = file + ".tmp";
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false)))
        {
            writer.Write(text);
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }
        try
        {
            prepare?.Invoke(tmp);
            Move(tmp, file, overwrite: true);
        }
        catch
        {
            File.Delete(tmp);
            throw;
        }
    }

    /// <summary>
    /// Moves <paramref name="from"/> to <paramref name="to"/>. Windows refuses that while somebody has one of the two open
    /// (a page of the app, a virus scanner that looks at a new exe, the search index): a matter of milliseconds, so it is
    /// tried again for half a second before the error counts.
    /// </summary>
    public static void Move(string from, string to, bool overwrite = false)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(from, to, overwrite);
                return;
            }
            catch (Exception ex) when (attempt < 4 && ex is (IOException and not (FileNotFoundException or DirectoryNotFoundException)) or UnauthorizedAccessException)
            {
                Thread.Sleep(50 * (attempt + 1));
            }
        }
    }
}
