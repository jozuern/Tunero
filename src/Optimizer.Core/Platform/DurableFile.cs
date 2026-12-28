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
    /// <param name="wait">False: fail at once while somebody has the file open (<see cref="Move"/>), where the window waits for it.</param>
    public static void WriteAllText(string file, string text, Action<string>? prepare = null, bool wait = true)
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
            Move(tmp, file, overwrite: true, wait);
        }
        catch
        {
            File.Delete(tmp);
            throw;
        }
    }

    /// <summary>
    /// Reads a data file, waiting half a second for whoever has it open like <see cref="Move"/>, then throws. For a file that
    /// is written again from what was read: taken for empty, it would lose everything that was in it.
    /// </summary>
    public static string ReadAllText(string file)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return File.ReadAllText(file);
            }
            catch (IOException ex) when (attempt < 4 && ex is not (FileNotFoundException or DirectoryNotFoundException))
            {
                Thread.Sleep(50 * (attempt + 1));
            }
        }
    }

    /// <summary>
    /// Moves <paramref name="from"/> to <paramref name="to"/>. Windows refuses that while somebody has one of the two open
    /// (a page of the app, a virus scanner that looks at a new exe, the search index): a matter of milliseconds, so it is
    /// tried again for half a second before the error counts. Not over a write-protected file: nobody lets go of that.
    /// </summary>
    public static void Move(string from, string to, bool overwrite = false, bool wait = true)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(from, to, overwrite);
                return;
            }
            catch (Exception ex) when (wait && attempt < 4 && ex is (IOException and not (FileNotFoundException or DirectoryNotFoundException)) or UnauthorizedAccessException && !IsReadOnly(to))
            {
                Thread.Sleep(50 * (attempt + 1));
            }
        }
    }

    private static bool IsReadOnly(string file) => new FileInfo(file) is { Exists: true, IsReadOnly: true };
}
