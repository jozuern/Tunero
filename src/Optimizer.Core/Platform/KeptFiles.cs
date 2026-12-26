using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using Optimizer.Core.Actions;
using Optimizer.Core.Interop;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Platform;

/// <summary>
/// What a file was like before it was moved away: enough to give it back as it was. Its content is the kept file itself.
/// The time of the last access is not in here: reading the file already changes it.
/// </summary>
/// <param name="Security">Owner and access list as SDDL; null when they could not be read.</param>
public sealed record KeptFile(long Size, DateTime Created, DateTime Modified, FileAttributes Attributes, string? Security)
{
    /// <summary>The attributes a program can set. The others (compressed, encrypted, sparse) belong to how the file is stored and move with it.</summary>
    internal const FileAttributes Settable = FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System | FileAttributes.Archive
        | FileAttributes.Temporary | FileAttributes.Offline | FileAttributes.NotContentIndexed;

    public string ToJson() => JsonSerializer.Serialize(this);

    public static KeptFile? Parse(string? json)
    {
        try
        {
            return json is null ? null : JsonSerializer.Deserialize<KeptFile>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The same file by size, times and attributes. The access list is left out: Windows writes one that was set back in
    /// other words.
    /// </summary>
    public bool SameFile(KeptFile? other) =>
        other is not null && (Size, Created, Modified, Attributes) == (other.Size, other.Created, other.Modified, other.Attributes);
}

/// <summary>
/// Moves a file of any size out of a folder that may belong to the signed-in user into a folder only administrators can
/// change, and back again. On the same drive the file itself moves (nothing is read or written, so its size does not
/// matter); to another drive it is copied, compared and only then deleted. Every step goes through a handle whose path was
/// checked, and the folders are held meanwhile (<see cref="SafeDelete.Pin"/>), so a link someone puts in place of a folder
/// or file cannot lead the elevated app elsewhere.
/// </summary>
public static class KeptFiles
{
    private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, Delete = 0x00010000, ReadControl = 0x00020000, WriteDac = 0x00040000, WriteOwner = 0x00080000;
    private const uint FileReadAttributes = 0x80, FileWriteAttributes = 0x100;
    private const uint ShareRead = 1, ShareWrite = 2, ShareNone = 0, ShareDelete = 4, CreateNew = 1, OpenExisting = 3, FileFlagOpenReparsePoint = 0x00200000;
    private const uint OwnerInformation = 1, DaclInformation = 4;
    private const int ErrorFileNotFound = 2, ErrorPathNotFound = 3, ErrorAccessDenied = 5, ErrorNotSameDevice = 17, ErrorSharingViolation = 32,
        ErrorLockViolation = 33, ErrorFileExists = 80, ErrorAlreadyExists = 183, ErrorUserMappedFile = 1224;

    /// <summary>
    /// The file at this very path. Null when it, or a folder above it, is a link: the elevated app would otherwise take
    /// away some other file.
    /// </summary>
    public static KeptFile? Look(string path)
    {
        if (!SafeDelete.HasNoLinks(path)) return null;
        var full = Full(path);
        // Without read access, so a file that a program holds open is seen as well.
        using var file = Open(full, ReadControl | FileReadAttributes, ShareRead | ShareWrite | ShareDelete);
        if (file.IsInvalid) throw Failed($"cannot open {full}");
        return IsAt(file, full) ? Describe(file) : null;
    }

    public static bool Has(string folder, string name) => File.Exists(Path.Combine(folder, name));

    /// <summary>
    /// Moves the file into <paramref name="folder"/> as <paramref name="name"/>, where only the accounts of that folder can
    /// change it. Refused with a reason when a program uses the file; then it stays where it is.
    /// </summary>
    public static void Keep(string path, string folder, string name) => Keep(path, folder, name, copy: false, copied: null);

    /// <param name="copy">Tests only: copies as if the folder were on another drive.</param>
    /// <param name="copied">Tests only: called with the copy before it is compared.</param>
    internal static void Keep(string path, string folder, string name, bool copy, Action<SafeFileHandle>? copied = null)
    {
        Directory.CreateDirectory(folder);
        using var target = SafeDelete.Pin(folder, allowRoot: false, readPermissions: true) ?? throw new FolderNotHeldException($"{folder} is or lies in a link, or cannot be held.");
        var full = Full(path);
        using var source = SafeDelete.Pin(Path.GetDirectoryName(full)!) ?? throw new FolderNotHeldException($"The folder of {full} is or lies in a link, or cannot be held.");

        const uint take = GenericRead | Delete | ReadControl | FileReadAttributes;
        var file = Open(full, take | WriteDac | WriteOwner | FileWriteAttributes, ShareRead);
        if (file.IsInvalid && Marshal.GetLastPInvokeError() == ErrorAccessDenied)
        {
            // It may be deleted but its permissions not changed: a copy gets those of the folder by itself.
            file.Dispose();
            file = Open(full, take, ShareRead);
            copy = true;
        }
        using (file)
        {
            if (file.IsInvalid) throw UsedOr($"cannot open {full}", full);
            if (!IsAt(file, full)) throw new IOException($"{full} leads elsewhere: not moved");
            // The other names of a file with several share its permissions, so only a copy can be locked.
            if (!copy && !SafeDelete.HasOtherNames(file) && Move(file, target, name)) return;
            Copy(file, full, Path.Combine(folder, name), copied, kept =>
            {
                Lock(kept, target.Leaf);
                if (!SafeDelete.MarkForDeletion(file, clearReadOnly: true)) throw UsedOr($"cannot delete {full}", full);
            });
        }
    }

    /// <summary>
    /// Moves a kept file back to <paramref name="path"/> with the times, attributes and permissions it had. Refused with a
    /// reason, and the kept file stays, when another file has the name now, the folder is gone or the kept file is.
    /// </summary>
    public static void PutBack(string path, string folder, string name, KeptFile was) => PutBack(path, folder, name, was, copy: false, copied: null);

    /// <param name="copy">Tests only: copies as if the folder were on another drive.</param>
    /// <param name="copied">Tests only: called with the copy before it is compared.</param>
    internal static void PutBack(string path, string folder, string name, KeptFile was, bool copy, Action<SafeFileHandle>? copied = null)
    {
        var full = SafeDelete.CreatedPath(path);
        var fileName = Path.GetFileName(full);
        using var target = SafeDelete.Pin(Path.GetDirectoryName(full)!, allowRoot: false, readPermissions: true)
            ?? throw Refused("refused.folderGone", Path.GetDirectoryName(full)!);
        var kept = Full(Path.Combine(folder, name));
        using var file = Open(kept, GenericRead | Delete | ReadControl | WriteDac | WriteOwner | FileReadAttributes | FileWriteAttributes, ShareRead);
        if (file.IsInvalid)
            throw Marshal.GetLastPInvokeError() is ErrorFileNotFound or ErrorPathNotFound ? Refused("refused.keptGone", fileName) : UsedOr($"cannot open {kept}", fileName);
        if (!IsAt(file, kept)) throw new IOException($"{kept} leads elsewhere: not moved");

        if (Path.Exists(full))
        {
            // Nothing to put back when the very same content is there again. Held until the kept file goes, so it cannot
            // change after the comparison.
            using var there = Open(full, GenericRead | FileReadAttributes, ShareRead);
            if (there.IsInvalid || !IsAt(there, full) || !SameContent(there, file)) throw Refused("refused.fileThere", fileName);
            SafeDelete.MarkForDeletion(file, clearReadOnly: true);
            return;
        }
        if (!copy)
        {
            try
            {
                TakeName(file, target, fileName);
                GiveBack(file, target.Leaf, was, full);
                return;
            }
            catch (IOException ex) when (Code(ex) == ErrorNotSameDevice)
            {
            }
        }
        // Under a name of its own until it is whole: a file with the real name would be started at the next sign-in.
        Copy(file, kept, Path.Combine(Path.GetDirectoryName(full)!, $"{Guid.NewGuid():N}.tmp"), copied, back =>
        {
            TakeName(back, target, fileName);
            GiveBack(back, target.Leaf, was, full);
        });
        if (!SafeDelete.MarkForDeletion(file, clearReadOnly: true)) Log.Warn("backup", $"{kept} was put back, but the kept copy stays: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
    }

    /// <summary>Renames the file into the folder, never over another one.</summary>
    private static void TakeName(SafeFileHandle file, SafeDelete.FolderPin folder, string name)
    {
        try
        {
            SafeMove.Rename(file, folder.Leaf, name, plain: true);
        }
        catch (IOException ex) when (Code(ex) is ErrorFileExists or ErrorAlreadyExists)
        {
            throw Refused("refused.fileThere", name, ex);
        }
    }

    /// <summary>Deletes a kept file that no backup needs any more.</summary>
    public static void Forget(string folder, string name)
    {
        try
        {
            if (Has(folder, name)) SafeDelete.DeleteFile(Path.Combine(folder, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("backup", $"the kept file {name} stays: {ex.Message}");
        }
    }

    // ---------------- the move and the copy ----------------

    /// <summary>
    /// Locks the file and moves it into the folder. In this order: at no moment does another account have a file in there
    /// it can write to. False when the folder is on another drive; the file is then as before.
    /// </summary>
    private static bool Move(SafeFileHandle file, SafeDelete.FolderPin folder, string name)
    {
        var before = SafeMove.Security(file, OwnerInformation | DaclInformation);
        try
        {
            Lock(file, folder.Leaf);
            SafeMove.Rename(file, folder.Leaf, name, plain: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            SetPermissions(file, new RawSecurityDescriptor(before, 0));
            if (Code(ex) == ErrorNotSameDevice) return false;
            throw;
        }
    }

    /// <summary>
    /// Copies the content and the streams of a file to a new one, compares both and finishes it. The new file stays open from
    /// its creation to the end, and everything is done through that one handle: in a folder of the signed-in user another
    /// program could otherwise put a link in its place between two steps. A copy that fails on the way is deleted, through the
    /// handle as well. An existing file is never written to.
    /// </summary>
    /// <param name="original">The file to copy, held by the caller without sharing for writing or deleting.</param>
    /// <param name="from">Its path, and <paramref name="to"/> that of the copy; the folders of both are held.</param>
    private static void Copy(SafeFileHandle original, string from, string to, Action<SafeFileHandle>? copied, Action<SafeFileHandle> finish)
    {
        // The new file would hold in plain text what its owner had Windows encrypt.
        if ((File.GetAttributes(original) & FileAttributes.Encrypted) != 0) throw new IOException($"{from} is encrypted and cannot be copied: nothing was moved.");
        using var copy = SafeDelete.CreateNew(to, GenericRead | ReadControl | WriteDac | WriteOwner | FileWriteAttributes, ShareNone);
        try
        {
            CopyContent(original, copy);
            CopyStreams(original, from, Full(to));
            copied?.Invoke(copy);
            if (!SameContent(original, copy)) throw new IOException($"The copy of {from} is not the same as the file: nothing was moved.");
            RandomAccess.FlushToDisk(copy);
            finish(copy);
        }
        catch
        {
            if (!SafeDelete.MarkForDeletion(copy, clearReadOnly: true)) Log.Warn("backup", $"the unfinished copy {to} stays: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
            throw;
        }
    }

    private static void CopyContent(SafeFileHandle from, SafeFileHandle to)
    {
        var buffer = new byte[1 << 20];
        long at = 0;
        for (int read; (read = RandomAccess.Read(from, buffer, at)) > 0; at += read) RandomAccess.Write(to, buffer.AsSpan(0, read), at);
    }

    /// <summary>
    /// The streams beside the content, above all the mark that the file came from the internet: without it Windows would no
    /// longer warn before the file runs. Windows opens a stream only by "path:name", and here that path cannot lead to
    /// another file: both files are held without delete sharing, so neither can be renamed, deleted or replaced, and their
    /// folders are pinned. The path each stream handle reports is compared all the same. A stream of that name that somebody
    /// was quicker to create ends the copy (it is only ever created new).
    /// </summary>
    private static void CopyStreams(SafeFileHandle original, string from, string to)
    {
        foreach (var name in SafeDelete.StreamNames(original))
        {
            // Delete sharing, because the files themselves are open with the right to delete them.
            using var source = Open($"{from}:{name}", GenericRead | FileReadAttributes, ShareRead | ShareDelete);
            if (source.IsInvalid) throw Failed($"cannot open {from}:{name}");
            using var target = Open($"{to}:{name}", GenericRead | GenericWrite | FileReadAttributes, ShareDelete, CreateNew);
            if (target.IsInvalid) throw Failed($"cannot create {to}:{name}");
            if (!IsAt(source, $"{from}:{name}") || !IsAt(target, $"{to}:{name}")) throw new IOException($"{from}:{name} leads elsewhere: not copied");
            CopyContent(source, target);
            if (!SameContent(source, target)) throw new IOException($"The copy of {from}:{name} is not the same: nothing was moved.");
            RandomAccess.FlushToDisk(target);
        }
    }

    /// <summary>
    /// The folder's permissions instead of the file's own, and Administrators as its owner: the owner of a file can always
    /// change its permissions, and at the next start the app deletes what other accounts own in its data folder.
    /// </summary>
    private static void Lock(SafeFileHandle file, SafeFileHandle folder)
    {
        // Without administrator rights (a Debug build, a test) the folder is the user's own, and so is the file.
        if (DataPaths.ProcessIsElevated)
        {
            var owner = new RawSecurityDescriptor(ControlFlags.SelfRelative, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), null, null, null);
            if (!Set(file, OwnerInformation, owner)) throw Failed("The owner of the file could not be changed.");
        }
        SafeMove.TakeFolderPermissions(file, folder);
    }

    /// <summary>
    /// Times, attributes and permissions as before. The file is back by now, so what cannot be set is only logged; without its
    /// own permissions it gets those of a new file in the folder.
    /// </summary>
    private static void GiveBack(SafeFileHandle file, SafeFileHandle folder, KeptFile was, string full)
    {
        try
        {
            var security = was.Security is { } sddl ? new RawSecurityDescriptor(sddl) : null;
            if (security is null || !SetPermissions(file, security)) SafeMove.TakeFolderPermissions(file, folder);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            Log.Warn("backup", $"{full} is back without its permissions: {ex.Message}");
        }
        try
        {
            File.SetCreationTimeUtc(file, was.Created);
            File.SetLastWriteTimeUtc(file, was.Modified);
            var attributes = was.Attributes & KeptFile.Settable;
            File.SetAttributes(file, attributes == 0 ? FileAttributes.Normal : attributes);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Warn("backup", $"{full} is back without its times or attributes: {ex.Message}");
        }
    }

    /// <summary>Writes the access list and, where it is another one, the owner. False when the access list was not taken.</summary>
    private static bool SetPermissions(SafeFileHandle file, RawSecurityDescriptor security)
    {
        // An owner other than this account needs the restore privilege, which only an elevated process has.
        using var restore = TokenPrivileges.Enable("SeRestorePrivilege");
        if (security.Owner is { } owner && new RawSecurityDescriptor(SafeMove.Security(file, OwnerInformation), 0).Owner != owner
            && !Set(file, OwnerInformation, new RawSecurityDescriptor(ControlFlags.SelfRelative, owner, null, null, null)))
            Log.Warn("backup", $"the owner of a file stays another one: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
        if (security.DiscretionaryAcl is not { } acl) return false;
        // Not the "auto inherited" flag: with it Windows keeps the inherited entries the file has now (SafeMove).
        var flags = ControlFlags.SelfRelative | ControlFlags.DiscretionaryAclPresent | (security.ControlFlags & ControlFlags.DiscretionaryAclProtected);
        return Set(file, DaclInformation, new RawSecurityDescriptor(flags, null, null, null, acl));
    }

    private static bool Set(SafeFileHandle file, uint parts, RawSecurityDescriptor security)
    {
        var bytes = new byte[security.BinaryLength];
        security.GetBinaryForm(bytes, 0);
        return NativeWrite.SetKernelObjectSecurity(file, parts, bytes);
    }

    // ---------------- reading ----------------

    private static KeptFile Describe(SafeFileHandle file)
    {
        string? sddl = null;
        try
        {
            sddl = new RawSecurityDescriptor(SafeMove.Security(file, OwnerInformation | DaclInformation), 0).GetSddlForm(AccessControlSections.Owner | AccessControlSections.Access);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException)
        {
            Log.Warn("backup", $"the permissions of a file were not read: {ex.Message}");
        }
        return new KeptFile(RandomAccess.GetLength(file), File.GetCreationTimeUtc(file), File.GetLastWriteTimeUtc(file), File.GetAttributes(file) & KeptFile.Settable, sddl);
    }

    private static bool SameContent(SafeFileHandle one, SafeFileHandle other) =>
        RandomAccess.GetLength(one) == RandomAccess.GetLength(other) && Hash(one).AsSpan().SequenceEqual(Hash(other));

    private static byte[] Hash(SafeFileHandle file)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 20];
        long at = 0;
        for (int read; (read = RandomAccess.Read(file, buffer, at)) > 0; at += read) hash.AppendData(buffer, 0, read);
        return hash.GetHashAndReset();
    }

    private static bool IsAt(SafeFileHandle file, string full) => string.Equals(SafeDelete.FinalPath(file), full, StringComparison.OrdinalIgnoreCase);

    /// <summary>With long names, as a handle reports its path.</summary>
    private static string Full(string path) => SafeDelete.CreatedPath(path);

    private static SafeFileHandle Open(string full, uint access, uint share, uint disposition = OpenExisting) =>
        Native.CreateFile(@"\\?\" + full, access, share, IntPtr.Zero, disposition, FileFlagOpenReparsePoint, IntPtr.Zero);

    // ---------------- errors ----------------

    private static int Code(Exception ex) => ex.InnerException is Win32Exception inner ? inner.NativeErrorCode : ex.HResult & 0xFFFF;

    /// <summary>The refusal for a file a program uses, when that is what the last call failed with; otherwise the plain error.</summary>
    private static Exception UsedOr(string what, string path)
    {
        var failed = Failed(what);
        return Code(failed) is ErrorSharingViolation or ErrorLockViolation or ErrorUserMappedFile ? Refused("refused.fileInUse", Path.GetFileName(path), failed) : failed;
    }

    private static IOException Failed(string what) => new(what, new Win32Exception(Marshal.GetLastPInvokeError()));

    private static ChangeRefusedException Refused(string key, string name, Exception? inner = null) => new(TargetText.Of(key, name), inner);
}
