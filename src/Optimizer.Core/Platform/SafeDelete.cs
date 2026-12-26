using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Optimizer.Core.Platform;

/// <summary>
/// Deletes files and empty folders in places a standard user can write to, from the elevated process, without
/// following links. The path is opened without following a final reparse point, the handle's real path is compared
/// with the expected one (a folder swapped for a junction after the scan resolves elsewhere and is refused), and the
/// delete goes through the handle, so it hits exactly the object that was checked. New files there are created the same
/// way (<see cref="CreateNew"/>), and folders can be held so that a path handed to another API keeps its meaning
/// (<see cref="Pin"/>).
/// </summary>
public static class SafeDelete
{
    /// <summary>True when the path and every existing parent folder are real folders (no junction, symbolic link or mount point).</summary>
    public static bool HasNoLinks(string path)
    {
        try
        {
            var full = Path.GetFullPath(path).TrimEnd('\\');
            var root = Path.GetPathRoot(full);
            for (var p = full; !string.IsNullOrEmpty(p) && !string.Equals(p.TrimEnd('\\'), root?.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); p = Path.GetDirectoryName(p))
            {
                if (!Path.Exists(p)) continue;
                if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// True when the file exists, no part of its path is a link, and its handle's real path is the path itself. For
    /// callers that must hand the path to another API (the Recycle Bin), checked right before that call.
    /// </summary>
    public static bool ResolvesToItself(string path)
    {
        if (!HasNoLinks(path)) return false;
        try
        {
            var expected = LongPath(Path.GetFullPath(path)).TrimEnd('\\');
            using var handle = CreateFileW(@"\\?\" + expected, FileReadAttributes, FileShareRead | FileShareWrite | FileShareDelete, IntPtr.Zero, OpenExisting, FileFlagOpenReparsePoint, IntPtr.Zero);
            return !handle.IsInvalid && string.Equals(FinalPath(handle), expected, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Holds the folder and every parent below the drive root open without delete sharing, after checking that each one
    /// is a real folder (no junction, symbolic link or mount point) at its own path. While the pin is not disposed none of
    /// them can be renamed, moved or replaced, so a path handed to another API (the Recycle Bin) still leads to the folder
    /// that was checked. An emptied folder can still be turned into a mount point: <see cref="FolderPin.StillReal"/>
    /// tells afterwards. Null when a folder is missing, is a link, or cannot be held.
    /// </summary>
    public static FolderPin? Pin(string folder) => Pin(folder, allowRoot: false);

    /// <param name="allowRoot">
    /// A drive root (C:\) itself is held too when <paramref name="folder"/> is one; it cannot be renamed or replaced, but its
    /// handle (<see cref="FolderPin.Leaf"/>) is what a caller works through.
    /// </param>
    /// <param name="readPermissions">The pinned folder's own handle may also read its permissions (READ_CONTROL); only that one.</param>
    internal static FolderPin? Pin(string folder, bool allowRoot, bool readPermissions = false)
    {
        var handles = new List<SafeFileHandle>();
        try
        {
            var full = LongPath(Path.GetFullPath(folder)).TrimEnd('\\');
            var root = Path.GetPathRoot(full)?.TrimEnd('\\');
            var chain = new List<string>();
            for (var p = full; !string.IsNullOrEmpty(p) && !string.Equals(p.TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase); p = Path.GetDirectoryName(p))
                chain.Add(p);
            chain.Reverse();
            if (chain.Count == 0 && allowRoot && root is { Length: 2 } && root[1] == ':')
            {
                var rootHandle = CreateFileW(@"\\?\" + root + @"\", FileListDirectory | FileReadAttributes | (readPermissions ? ReadControl : 0), FileShareRead | FileShareWrite, IntPtr.Zero,
                    OpenExisting, FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
                handles.Add(rootHandle);
                if (rootHandle.IsInvalid || !IsRealFolder(rootHandle) || !string.Equals(FinalPath(rootHandle), root + @"\", StringComparison.OrdinalIgnoreCase))
                    return Release(handles);
                return new FolderPin(handles);
            }
            foreach (var p in chain)
            {
                // Top down: each parent is held before its child is opened, so the child's path cannot change in between. The
                // handle needs a data access (list): one with attribute access only takes no part in sharing checks, and the
                // folder could still be renamed.
                // READ_CONTROL only on the pinned folder itself and only when asked: the folders above, and every folder of
                // a plain pin, keep the list access they always had.
                var access = FileListDirectory | FileReadAttributes | (readPermissions && ReferenceEquals(p, chain[^1]) ? ReadControl : 0);
                var handle = CreateFileW(@"\\?\" + p, access, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting,
                    FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
                if (handle.IsInvalid)
                {
                    handle.Dispose();
                    return Release(handles);
                }
                handles.Add(handle);
                if (!IsRealFolder(handle) || !string.Equals(FinalPath(handle), p, StringComparison.OrdinalIgnoreCase)) return Release(handles);
            }
            return handles.Count == 0 ? null : new FolderPin(handles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return Release(handles);
        }
    }

    private static FolderPin? Release(List<SafeFileHandle> handles)
    {
        foreach (var h in handles) h.Dispose();
        return null;
    }

    /// <summary>Folders held by <see cref="Pin"/>; disposing releases them.</summary>
    public sealed class FolderPin : IDisposable
    {
        private readonly List<SafeFileHandle> _handles;

        internal FolderPin(List<SafeFileHandle> handles) => _handles = handles;

        /// <summary>False when one of the held folders has become a link (an emptied folder turned into a mount point).</summary>
        public bool StillReal() => _handles.All(IsRealFolder);

        /// <summary>The handle of the pinned folder itself (list, read attributes; read permissions when asked), valid until disposed.</summary>
        internal SafeFileHandle Leaf => _handles[^1];

        public void Dispose()
        {
            foreach (var h in _handles) h.Dispose();
        }
    }

    /// <summary>
    /// The attributes and reparse tag (0 without the reparse point attribute) of the file or folder itself, a final link
    /// not followed; reading them recalls nothing from the cloud. Null when it cannot be opened.
    /// </summary>
    public static (uint Attributes, uint Tag)? AttributesAndTag(string path)
    {
        try
        {
            using var handle = CreateFileW(@"\\?\" + LongPath(Path.GetFullPath(path)).TrimEnd('\\'), FileReadAttributes,
                FileShareRead | FileShareWrite | FileShareDelete, IntPtr.Zero, OpenExisting, FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
            if (handle.IsInvalid || ReadAttributes(handle) is not { } read) return null;
            return (read.Attributes, (read.Attributes & (uint)FileAttributes.ReparsePoint) != 0 ? read.Tag : 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool IsRealFolder(SafeFileHandle handle) =>
        ReadAttributes(handle) is { } read
        && (read.Attributes & (uint)FileAttributes.Directory) != 0
        && (read.Attributes & (uint)FileAttributes.ReparsePoint) == 0;

    /// <summary>
    /// The attributes and reparse tag through the handle. FAT32 and exFAT do not answer the attribute and tag class: there
    /// the attributes come from the basic information of the same handle, and the tag is 0 (a file system that cannot
    /// report a reparse tag has no reparse points). Null when neither can be read.
    /// </summary>
    private static (uint Attributes, uint Tag)? ReadAttributes(SafeFileHandle handle)
    {
        if (GetFileInformationByHandleEx(handle, FileAttributeTagInfoClass, out FileAttributeTagInfo info, Marshal.SizeOf<FileAttributeTagInfo>()))
            return (info.FileAttributes, info.ReparseTag);
        if (!ClassUnsupported(Marshal.GetLastWin32Error())) return null;
        return GetFileInformationByHandleEx(handle, FileBasicInfoClass, out FileBasicInfo basic, Marshal.SizeOf<FileBasicInfo>())
            ? (basic.FileAttributes, 0u)
            : null;
    }

    /// <summary>The file has further names (hard links), which share its content and its permissions.</summary>
    internal static bool HasOtherNames(SafeFileHandle handle) =>
        GetFileInformationByHandleEx(handle, FileStandardInfoClass, out FileStandardInfo info, Marshal.SizeOf<FileStandardInfo>()) && info.NumberOfLinks > 1;

    /// <summary>
    /// The names of the data streams a file has beside its content ("Zone.Identifier", the mark that it came from the
    /// internet), read through the handle; none on a file system without them.
    /// </summary>
    internal static IReadOnlyList<string> StreamNames(SafeFileHandle handle)
    {
        for (var size = 4096; ; size *= 4)
        {
            var buffer = new byte[size];
            if (!GetFileInformationByHandleEx(handle, FileStreamInfoClass, buffer, size))
            {
                var error = Marshal.GetLastWin32Error();
                if (error is ErrorMoreData or ErrorInsufficientBuffer && size < 1 << 20) continue;
                if (error == ErrorHandleEof || ClassUnsupported(error)) return [];
                throw new IOException("cannot read the streams of a file", new Win32Exception(error));
            }
            // FILE_STREAM_INFO: offset of the next one, length of the name in bytes, two sizes, the name (":name:$DATA").
            var names = new List<string>();
            for (var at = 0; ;)
            {
                var name = System.Text.Encoding.Unicode.GetString(buffer, at + 24, BitConverter.ToInt32(buffer, at + 4));
                if (name.Split(':') is [_, { Length: > 0 } own, "$DATA"]) names.Add(own);
                if (BitConverter.ToInt32(buffer, at) is not (> 0 and var next)) return names;
                at += next;
            }
        }
    }

    /// <summary>The errors a file system gives for an information class it does not have (FAT32, exFAT).</summary>
    private static bool ClassUnsupported(int error) => error is ErrorInvalidFunction or ErrorNotSupported or ErrorInvalidParameter;

    /// <summary>
    /// Creates a new file in a folder a standard user can write to and returns it open for writing. A name that already
    /// exists (also a planted link) is refused, and the new file's real path is compared with the expected one before
    /// anything is written: a file that came out somewhere else (a folder swapped in between) is deleted through its
    /// handle and IOException is thrown.
    /// </summary>
    public static FileStream CreateNew(string path)
    {
        var handle = CreateNew(path, 0, FileShareRead);
        try
        {
            return new FileStream(handle, FileAccess.Write);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// <see cref="CreateNew(string)"/> for a caller that does everything else with the file through this one handle:
    /// opening it by its path again could give another file by then.
    /// </summary>
    /// <param name="access">Rights beside writing, deleting and reading the attributes.</param>
    internal static SafeFileHandle CreateNew(string path, uint access, uint share)
    {
        var expected = CreatedPath(path);
        var handle = CreateFileW(@"\\?\" + expected, GenericWrite | Delete_ | FileReadAttributes | access, share, IntPtr.Zero, CreateNew_,
            FileFlagOpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) throw new IOException($"cannot create {expected}", new Win32Exception(Marshal.GetLastWin32Error()));
        try
        {
            var final = FinalPath(handle);
            if (!string.Equals(final, expected, StringComparison.OrdinalIgnoreCase))
            {
                MarkForDeletion(handle, clearReadOnly: false);
                throw new IOException($"{expected} was created as {final}: removed again");
            }
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Writes a file someone chose in a save dialog (an export), replacing one that is there, without following a link a
    /// program put at that name or in place of a folder above it after the dialog closed: the folder stays held
    /// (<see cref="Pin"/>) while the file is written under a name of its own and then takes the place of the old entry (of a
    /// link itself, never of its target). Written whole before the old file goes: a full drive or a stick pulled out costs
    /// nobody the file that was there. On a network drive the server resolves links, not this PC, so paths are enough there.
    /// </summary>
    public static void WriteReplacing(string path, string text, bool byteOrderMark = false)
    {
        var encoding = new System.Text.UTF8Encoding(byteOrderMark);
        WriteReplacing(path, [.. encoding.GetPreamble(), .. encoding.GetBytes(text)]);
    }

    /// <summary>The same for a file that is no text (a picture).</summary>
    public static void WriteReplacing(string path, byte[] content) => WriteReplacing(path, s => s.Write(content), OnNetwork(Path.GetFullPath(path)));

    internal static void WriteReplacing(string path, Action<Stream> write, bool network)
    {
        var full = Path.GetFullPath(path);
        var folder = Path.GetDirectoryName(full)!;
        var partial = Path.Join(folder, $"tunero-{Guid.NewGuid():N}.tmp");
        if (network)
        {
            try
            {
                using (var direct = new FileStream(partial, FileMode.CreateNew, FileAccess.Write)) write(direct);
                File.Move(partial, full, overwrite: true);
            }
            catch
            {
                try { File.Delete(partial); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logging.Log.Warn("app", $"a half written file stays: {ex.Message}"); }
                throw;
            }
            return;
        }
        using var pin = Pin(folder, allowRoot: true) ?? throw new LinkedFolderException(folder);
        using var stream = CreateNew(partial);
        var oldGone = false;
        try
        {
            write(stream);
            stream.Flush(flushToDisk: true);
            try
            {
                SafeMove.Rename(stream.SafeFileHandle, pin.Leaf, Path.GetFileName(full));
            }
            catch (IOException)
            {
                // FAT32 and exFAT do not know this rename, a read-only file refuses it and a folder does too: the old entry goes
                // first there, now that the new file is whole.
                if (Path.Exists(full)) DeleteEntry(full);
                oldGone = true;
                SafeMove.Rename(stream.SafeFileHandle, pin.Leaf, Path.GetFileName(full), plain: true);
            }
        }
        catch
        {
            // With the old file gone this one is the only copy: it stays under the name it has.
            if (!oldGone) MarkForDeletion(stream.SafeFileHandle, clearReadOnly: false);
            throw;
        }
    }

    private static bool OnNetwork(string full) =>
        full.StartsWith(@"\\", StringComparison.Ordinal)
        || (Path.GetPathRoot(full) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network);

    /// <summary>
    /// The path <see cref="CreateNew"/> creates and expects the handle to have: the folder in its long form, then the name.
    /// Join, not Combine: in a drive root the folder is "E:", and Combine would make the drive-relative "E:name".
    /// </summary>
    internal static string CreatedPath(string path) =>
        Path.Join(LongPath(Path.GetDirectoryName(Path.GetFullPath(path))!).TrimEnd('\\'), Path.GetFileName(path));

    /// <summary>
    /// The bytes of a real file at this very path, read through the one handle whose path was checked, so a link swapped
    /// in after a check cannot make the elevated app read another file. Null when the path or a folder above it is a
    /// link, the handle leads elsewhere, or the file is larger than <paramref name="maxBytes"/>.
    /// </summary>
    public static byte[]? ReadFile(string path, long maxBytes)
    {
        if (!HasNoLinks(path)) return null;
        var expected = LongPath(Path.GetFullPath(path)).TrimEnd('\\');
        using var handle = CreateFileW(@"\\?\" + expected, GenericRead | FileReadAttributes, FileShareRead, IntPtr.Zero, OpenExisting, FileFlagOpenReparsePoint, IntPtr.Zero);
        if (handle.IsInvalid) throw new IOException($"cannot open {expected}", new Win32Exception(Marshal.GetLastWin32Error()));
        if (!string.Equals(FinalPath(handle), expected, StringComparison.OrdinalIgnoreCase)) return null;
        using var stream = new FileStream(handle, FileAccess.Read);
        if (stream.Length > maxBytes) return null;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Deletes the file (read-only included). Throws IOException when the path does not resolve to itself.</summary>
    public static void DeleteFile(string path) => Delete(path, directory: false);

    /// <summary>Deletes the folder if it is empty (the call fails for a non-empty folder).</summary>
    public static void DeleteEmptyDirectory(string path) => Delete(path, directory: true);

    /// <summary>
    /// Deletes whatever has this name, for a path that should hold a file but may hold anything else (an export, a
    /// shortcut, an update's leftovers): a file, a link itself (a junction or symbolic link, never its target) or an
    /// empty folder goes; a folder with content is not deleted and IOException is thrown.
    /// </summary>
    public static void DeleteEntry(string path) => Delete(path, directory: true);

    /// <summary>
    /// <see cref="DeleteEntry(string)"/> for an entry a folder listing returned: its name is used as it is, also one that
    /// ends in a dot or a space, which a normalized path would lose (it would then name another file).
    /// </summary>
    public static void DeleteEntry(FileSystemInfo entry) =>
        DeleteAt(LongPath(Path.GetDirectoryName(entry.FullName)!).TrimEnd('\\') + "\\" + entry.Name, directory: true);

    /// <summary>
    /// Deletes a folder and everything in it, for a tree that another account may still be changing. A recursive delete by
    /// path is not safe there: the account can hold the delete up with a lock on one file, turn the emptied subfolder into
    /// a mount point meanwhile, and the names still to come are deleted in the folder it points to. Here every entry is
    /// opened by itself, its real path is compared and it is deleted through that handle, from the bottom up; a link is
    /// removed as a link and never entered. What cannot be deleted stays, the rest goes, and IOException is thrown at the
    /// end when the folder is still there.
    /// </summary>
    public static void DeleteTree(string folder) => DeleteTree(folder, null);

    /// <param name="listed">Tests only: called with each folder between reading its entries and deleting them.</param>
    internal static void DeleteTree(string folder, Action<string>? listed)
    {
        var root = LongPath(Path.GetFullPath(folder)).TrimEnd('\\');
        Exception? failure = null;
        // A folder is on the stack twice: first to delete what is in it, then, once that is done, itself.
        var stack = new Stack<(string Path, bool Emptied)>([(root, false)]);
        while (stack.Count > 0)
        {
            var (path, emptied) = stack.Pop();
            try
            {
                if (emptied || !IsRealFolderAt(path))
                {
                    DeleteAt(path, directory: true);
                    continue;
                }
                stack.Push((path, true));
                var entries = new DirectoryInfo(@"\\?\" + path).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0 }).Select(e => e.Name).ToList();
                listed?.Invoke(path);
                foreach (var name in entries) stack.Push(($@"{path}\{name}", false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failure ??= ex;
            }
        }
        if (failure is not null && Path.Exists(root)) throw new IOException($"{root} could not be deleted completely: {failure.Message}", failure);
    }

    /// <summary>A folder at this very path: no file, no link, and no folder reached through a link above it.</summary>
    private static bool IsRealFolderAt(string expected)
    {
        using var handle = CreateFileW(@"\\?\" + expected, FileReadAttributes, FileShareRead | FileShareWrite | FileShareDelete, IntPtr.Zero, OpenExisting,
            FileFlagOpenReparsePoint | FileFlagBackupSemantics, IntPtr.Zero);
        return !handle.IsInvalid && IsRealFolder(handle) && string.Equals(FinalPath(handle), expected, StringComparison.OrdinalIgnoreCase);
    }

    /// <param name="directory">
    /// Opens with backup semantics, which a folder needs and a file accepts: then any entry goes (a non-empty folder fails).
    /// Without it, a folder at the path cannot be opened and the call fails.
    /// </param>
    private static void Delete(string path, bool directory) =>
        // Long names: the final path never contains 8.3 short names (C:\Users\EXAMPL~1), the input may.
        DeleteAt(LongPath(Path.GetFullPath(path)).TrimEnd('\\'), directory);

    /// <param name="expected">The full path with long names, exactly as the handle must report it.</param>
    private static void DeleteAt(string expected, bool directory)
    {
        var flags = FileFlagOpenReparsePoint | (directory ? FileFlagBackupSemantics : 0);
        const uint share = FileShareRead | FileShareWrite | FileShareDelete;
        // Write attributes too, to clear read-only where the delete has no flag to ignore it (FAT32, exFAT); where that
        // right is missing (delete granted through the parent folder only) the entry is opened without it.
        var handle = CreateFileW(@"\\?\" + expected, Delete_ | FileReadAttributes | FileWriteAttributes, share, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);
        if (handle.IsInvalid && Marshal.GetLastWin32Error() == ErrorAccessDenied)
        {
            handle.Dispose();
            handle = CreateFileW(@"\\?\" + expected, Delete_ | FileReadAttributes, share, IntPtr.Zero, OpenExisting, flags, IntPtr.Zero);
        }
        using (handle)
        {
            if (handle.IsInvalid) throw new IOException($"cannot open {expected}", new Win32Exception(Marshal.GetLastWin32Error()));

            var final = FinalPath(handle);
            if (!string.Equals(final, expected, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"{expected} resolves to {final}: not deleted");

            if (!MarkForDeletion(handle, clearReadOnly: true))
                throw new IOException($"cannot delete {expected}", new Win32Exception(Marshal.GetLastWin32Error()));
        }
    }

    /// <summary>
    /// Deletes through the handle: POSIX semantics (the name goes away at once) and ignore the read-only attribute
    /// (Windows 10 1809 and newer). FAT32 and exFAT refuse that class: there the plain delete disposition is set on the same
    /// handle, after clearing a read-only attribute through it when <paramref name="clearReadOnly"/> (the plain class has
    /// no flag for it). False with the last error set when it failed.
    /// </summary>
    internal static bool MarkForDeletion(SafeFileHandle handle, bool clearReadOnly)
    {
        var info = new FileDispositionInfoEx { Flags = DispositionDelete | DispositionPosixSemantics | DispositionIgnoreReadOnly };
        if (SetFileInformationByHandle(handle, FileDispositionInfoExClass, ref info, Marshal.SizeOf<FileDispositionInfoEx>())) return true;
        if (!ClassUnsupported(Marshal.GetLastWin32Error())) return false;
        if (clearReadOnly
            && GetFileInformationByHandleEx(handle, FileBasicInfoClass, out FileBasicInfo basic, Marshal.SizeOf<FileBasicInfo>())
            && (basic.FileAttributes & (uint)FileAttributes.ReadOnly) != 0)
        {
            // Zero times leave them unchanged; attributes 0 would also mean unchanged, so a plain file gets Normal.
            var attributes = basic.FileAttributes & ~(uint)FileAttributes.ReadOnly;
            var change = new FileBasicInfo { FileAttributes = attributes == 0 ? (uint)FileAttributes.Normal : attributes };
            if (!SetFileInformationByHandle(handle, FileBasicInfoClass, ref change, Marshal.SizeOf<FileBasicInfo>())) return false;
        }
        var plain = new FileDispositionInfo { DeleteFile = 1 };
        return SetFileInformationByHandle(handle, FileDispositionInfoClass, ref plain, Marshal.SizeOf<FileDispositionInfo>());
    }

    // Both APIs return the needed size (with the terminating null) when the buffer is too small; paths can be up to
    // 32767 characters with the \\?\ prefix.
    internal static string LongPath(string path)
    {
        var buffer = new char[1024];
        var length = GetLongPathNameW(@"\\?\" + path, buffer, (uint)buffer.Length);
        if (length >= buffer.Length)
        {
            buffer = new char[length];
            length = GetLongPathNameW(@"\\?\" + path, buffer, (uint)buffer.Length);
        }
        if (length == 0 || length >= buffer.Length) return path;
        var s = new string(buffer, 0, (int)length);
        return s.StartsWith(@"\\?\", StringComparison.Ordinal) ? s[4..] : s;
    }

    internal static string FinalPath(SafeFileHandle handle)
    {
        var buffer = new char[1024];
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (length >= buffer.Length)
        {
            buffer = new char[length];
            length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        }
        if (length == 0 || length >= buffer.Length) throw new IOException("cannot read the final path", new Win32Exception(Marshal.GetLastWin32Error()));
        var s = new string(buffer, 0, (int)length);
        if (s.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) return @"\\" + s[8..];
        return s.StartsWith(@"\\?\", StringComparison.Ordinal) ? s[4..] : s;
    }

    private const uint ReadControl = 0x00020000;
    private const uint Delete_ = 0x00010000, FileReadAttributes = 0x80, FileWriteAttributes = 0x100, FileListDirectory = 0x1, GenericWrite = 0x40000000, GenericRead = 0x80000000;
    private const uint FileShareRead = 1, FileShareWrite = 2, FileShareDelete = 4, OpenExisting = 3, CreateNew_ = 1;
    private const uint FileFlagOpenReparsePoint = 0x00200000, FileFlagBackupSemantics = 0x02000000;
    private const int FileDispositionInfoExClass = 21, FileAttributeTagInfoClass = 9, FileBasicInfoClass = 0, FileStandardInfoClass = 1, FileDispositionInfoClass = 4, FileStreamInfoClass = 7;
    private const int ErrorInvalidFunction = 1, ErrorAccessDenied = 5, ErrorHandleEof = 38, ErrorNotSupported = 50, ErrorInvalidParameter = 87, ErrorInsufficientBuffer = 122,
        ErrorMoreData = 234;
    private const uint DispositionDelete = 0x1, DispositionPosixSemantics = 0x2, DispositionIgnoreReadOnly = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct FileDispositionInfoEx
    {
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileDispositionInfo
    {
        public byte DeleteFile;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileAttributeTagInfo
    {
        public uint FileAttributes;
        public uint ReparseTag;
    }

    /// <summary>FILE_BASIC_INFO: four times (0 leaves one unchanged when set), then the attributes; 40 bytes with padding.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FileBasicInfo
    {
        public long CreationTime, LastAccessTime, LastWriteTime, ChangeTime;
        public uint FileAttributes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out FileAttributeTagInfo info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out FileBasicInfo info, int size);

    /// <summary>FILE_STANDARD_INFO: 24 bytes with padding.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct FileStandardInfo
    {
        public long AllocationSize, EndOfFile;
        public uint NumberOfLinks;
        public byte DeletePending, Directory;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, out FileStandardInfo info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(SafeFileHandle handle, int infoClass, [Out] byte[] info, int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetLongPathNameW(string shortPath, [Out] char[] buffer, uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] buffer, uint size, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref FileDispositionInfoEx info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref FileDispositionInfo info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int infoClass, ref FileBasicInfo info, int size);
}

/// <summary>
/// The folder of a file to write is, or lies below, a link (junction, symbolic link, mount point) or cannot be held:
/// nothing is written (<see cref="SafeDelete.WriteReplacing"/>). A link someone made on purpose (Documents moved to another
/// drive with mklink) looks the same as one a program swapped in, so the user picks the folder it points to instead.
/// </summary>
public sealed class LinkedFolderException(string folder) : IOException($"{folder} is a link or cannot be held: not written")
{
    public string Folder { get; } = folder;
}
