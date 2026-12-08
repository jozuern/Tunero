using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Optimizer.Core.Catalog;
using Optimizer.Core.Media;
using Optimizer.TestSupport;

namespace Optimizer.Core.Tests;

/// <summary>
/// An image inside a fake WIM or ESD. <paramref name="Files"/> is what a mount of it shows (relative path to bytes); null
/// stands for <see cref="FakeMediaSteps.PeFiles"/> without an answer file pointer.
/// </summary>
internal sealed record Img(string Name, string? Edition, string Architecture = "x64", string Version = "10.0.26300", bool Bootable = false, string Language = "en-US",
    string? OtherLanguage = null, IReadOnlyDictionary<string, byte[]>? Files = null);

/// <summary>
/// Records every step. A fake image file is a 208-byte WIM header (image count, boot index) followed by a token that names
/// its images, so exports, moves and deletes behave as on disk; GetWimInfo answers in DISM's text form.
/// </summary>
internal sealed class FakeMediaSteps : IMediaSteps
{
    private const int HeaderSize = 208;
    private readonly Dictionary<string, List<Img>> _images = [];
    private readonly string _root;

    public FakeMediaSteps(string root)
    {
        _root = root;
        Dism = new FakeDism(this);
        IsoWriter = new FakeIsoWriter(this);
        IsoReader = new FakeIsoReader(this);
        Reset();
    }

    public List<string> Calls { get; } = [];
    public List<string> LogLines { get; } = [];
    public List<MediaProgress> Progress { get; } = [];
    public List<string> DeletedFolders { get; } = [];
    public List<string> Drives { get; } = [];
    public Dictionary<string, List<string>> Leftovers { get; } = [];
    public Dictionary<string, byte[]> IsoContents { get; set; } = [];
    public List<Img> EsdImages { get; private set; } = [];

    public FakeDism Dism { get; private set; }
    public FakeIsoWriter IsoWriter { get; private set; }
    public FakeIsoReader IsoReader { get; private set; }
    IDism IMediaSteps.Dism => Dism;
    IIsoWriter IMediaSteps.IsoWriter => IsoWriter;
    IIsoReader IMediaSteps.IsoReader => IsoReader;

    public long Free { get; set; }
    public string? WorkFolder { get; private set; }
    public CancellationTokenSource? StopDownloadWith { get; set; }
    public bool LockHeldDuringDownload { get; private set; }
    public int DeleteFailures { get; set; }
    public bool DeleteThrowsArgument { get; set; }

    /// <summary>The next deletes refused with access denied on <see cref="DeniedPath"/>.</summary>
    public int DeleteDenials { get; set; }
    public string DeniedPath { get; set; } = "";

    /// <summary>Runs when a delete starts, before any refusal.</summary>
    public Action<string>? Deleting { get; set; }
    public bool ApplyPlantsImage { get; set; }

    /// <summary>The image file on the own ISO: "install.wim", "install.esd" or null for none.</summary>
    public string? OwnImageFile { get; set; }
    public bool OwnBothImages { get; set; }
    public string OwnVersion { get; set; } = "";
    public string OwnArchitecture { get; set; } = "";
    public string OwnLanguage { get; set; } = "en-US";

    /// <summary>A second language of the own ISO's images, listed before the default one; null for none.</summary>
    public string? OwnOtherLanguage { get; set; }
    /// <summary>The boot.wim images of the own ISO, or null for no boot.wim.</summary>
    public List<Img>? OwnBootImages { get; set; }
    public bool WithoutUefi { get; set; }
    public bool PlantOldFiles { get; set; }

    /// <summary>The setup files of the download carry a root Unattend.xml (Microsoft's never do).</summary>
    public bool SetupFilesCarryAnswerFile { get; set; }

    /// <summary>Hive files loaded through <see cref="LoadSystemHive"/> and not unloaded yet.</summary>
    public List<string> LoadedHives { get; } = [];

    public string LogPath => Path.Combine(_root, "media-test.log");

    public void Reset()
    {
        Calls.Clear();
        LogLines.Clear();
        LoadedHives.Clear();
        LoadedWritableHives.Clear();
        Hives.Clear();
        CurrentControlSet = 1;
        HiveDropsWrites = false;
        WritableHiveLoadFails = false;
        StopOnHiveLoad = null;
        Progress.Clear();
        DeletedFolders.Clear();
        IsoContents = [];
        Dism = new FakeDism(this);
        IsoWriter = new FakeIsoWriter(this);
        IsoReader = new FakeIsoReader(this);
        Free = long.MaxValue;
        DeleteFailures = 0;
        DeleteThrowsArgument = false;
        DeleteDenials = 0;
        DeniedPath = "";
        Deleting = null;
        OwnImageFile = "install.wim";
        OwnVersion = "10.0.26300";
        OwnArchitecture = "x64";
        OwnBootImages = [new("Microsoft Windows PE (amd64)", "WindowsPE"), new("Microsoft Windows Setup (amd64)", "WindowsPE", Bootable: true)];
        EsdImages =
        [
            new("Windows Setup Media", null, "<undefined>", "<undefined>"),
            new("Microsoft Windows PE (amd64)", "WindowsPE", Version: "10.0.26100.9711"),
            new("Microsoft Windows Setup (amd64)", "WindowsPE", Version: "10.0.26100.9711"),
            new("Windows 11 Home", "Core"),
            new("Windows 11 Home N", "CoreN"),
            new("Windows 11 Pro", "Professional"),
            new("Windows 11 Pro N", "ProfessionalN"),
        ];
    }

    // ---- fake image files ----

    public void PutImages(string path, IEnumerable<Img> images, string? token = null)
    {
        token ??= Guid.NewGuid().ToString("N");
        _images[token] = images.ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        WriteImageFile(path, token);
    }

    private void WriteImageFile(string path, string token) => File.WriteAllBytes(path, ImageBytes(_images[token], token));

    private const string FixedEsdToken = "fixed-esd";

    /// <summary>The download writes the same bytes each time (<see cref="EsdSha256"/>), as a real download of one catalog file does.</summary>
    public bool FixedEsd { get; set; }

    /// <summary>The SHA-256 of the ESD a download with <see cref="FixedEsd"/> writes, as the catalog would name it.</summary>
    public string EsdSha256() => Convert.ToHexString(SHA256.HashData(ImageBytes(EsdImages, FixedEsdToken))).ToLowerInvariant();

    /// <summary>Work folders <see cref="IsTrustedWorkFolder"/> refuses (not locked to administrators, in the real steps).</summary>
    public HashSet<string> Untrusted { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsTrustedWorkFolder(string folder) =>
        MediaBuild.IsWorkFolderName(Path.GetFileName(folder.TrimEnd('\\'))) && Directory.Exists(folder) && !Untrusted.Contains(folder.TrimEnd('\\'));

    /// <summary>Header as in a real WIM: "MSWIM", header size 208, image count at 44, boot index at 120.</summary>
    private static byte[] ImageBytes(List<Img> images, string token)
    {
        var header = new byte[HeaderSize];
        "MSWIM\0\0\0"u8.CopyTo(header);
        BitConverter.TryWriteBytes(header.AsSpan(8), (uint)HeaderSize);
        BitConverter.TryWriteBytes(header.AsSpan(44), (uint)images.Count);
        BitConverter.TryWriteBytes(header.AsSpan(120), (uint)(images.FindLastIndex(i => i.Bootable) + 1));
        return [.. header, .. Encoding.UTF8.GetBytes(token)];
    }

    private static string TokenOf(byte[] content) => Encoding.UTF8.GetString(content.AsSpan(HeaderSize));

    public List<Img> ImagesAt(string path) =>
        File.Exists(path) && _images.TryGetValue(TokenOf(File.ReadAllBytes(path)), out var list)
            ? list
            : throw new DismException(2, "Error: 2\n\nThe system cannot find the file specified.");

    /// <summary>DISM adds to an existing destination file.</summary>
    public void AddImage(string path, Img image)
    {
        if (!File.Exists(path))
        {
            PutImages(path, [image]);
            return;
        }
        var token = TokenOf(File.ReadAllBytes(path));
        _images[token].Add(image);
        WriteImageFile(path, token);
    }

    public List<Img> ImagesOf(byte[] content) => _images[TokenOf(content)];

    /// <summary>
    /// What Windows PE's image holds of interest here: the SYSTEM hive, whose fake content is the value of Setup\UnattendFile
    /// ("" for none), plus <paramref name="extra"/> files.
    /// </summary>
    public static IReadOnlyDictionary<string, byte[]> PeFiles(string unattendFile = "", params (string Path, string Content)[] extra)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { [@"Windows\System32\config\SYSTEM"] = Encoding.UTF8.GetBytes(unattendFile) };
        foreach (var (path, content) in extra) files[path] = Encoding.UTF8.GetBytes(content);
        return files;
    }

    /// <summary>The files a mount of image <paramref name="index"/> of <paramref name="path"/> shows.</summary>
    public IReadOnlyDictionary<string, byte[]> FilesOf(string path, int index) => ImagesAt(path)[index - 1].Files ?? PeFiles();

    /// <summary>A commit: the image gets <paramref name="files"/> and the file a new token, as DISM rewrites the WIM.</summary>
    public void Commit(string path, int index, IReadOnlyDictionary<string, byte[]> files, bool breakHeader)
    {
        var images = ImagesAt(path).ToList();
        images[index - 1] = images[index - 1] with { Files = files };
        if (breakHeader) images = images.Select(i => i with { Bootable = false }).ToList();
        PutImages(path, images);
    }

    public static void Put(string folder, string relative, string content, bool readOnly = false)
    {
        var path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        if (readOnly) File.SetAttributes(path, FileAttributes.ReadOnly);
    }

    /// <summary>What index 1 of a Windows ESD unpacks to (and what an ISO holds besides its images).</summary>
    public void WriteSetupFiles(string folder)
    {
        Put(folder, @"boot\etfsboot.com", "bios boot");
        if (!WithoutUefi)
        {
            Put(folder, @"efi\microsoft\boot\efisys.bin", "uefi boot");
            Put(folder, @"efi\boot\bootx64.efi", "uefi loader");
        }
        Put(folder, @"sources\setup.exe", "setup");
        Put(folder, "setup.exe", "setup");
        if (SetupFilesCarryAnswerFile) Put(folder, "Unattend.xml", "<old/>");
    }

    private static bool IsHeldOpen(string path)
    {
        try
        {
            using var _ = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    // ---- IMediaSteps ----

    public Task DownloadAsync(EsdFile file, string target, IProgress<(long Done, long Total)>? p, CancellationToken ct)
    {
        Calls.Add("Download");
        LockHeldDuringDownload = IsHeldOpen(Path.Combine(WorkFolder!, MediaBuild.LockFileName));
        if (StopDownloadWith is { } stop)
        {
            File.WriteAllText(target + ".part", "half");
            stop.Cancel();
            ct.ThrowIfCancellationRequested();
        }
        p?.Report((file.Size / 2, file.Size));
        PutImages(target, EsdImages, FixedEsd ? FixedEsdToken : null);
        return Task.CompletedTask;
    }

    /// <summary>Like the real one, the folder lets only one account in (here this user, protected from inheritance).</summary>
    public WorkFolder NewWorkFolder(string outputIso)
    {
        Calls.Add("NewWorkFolder");
        WorkFolder = Path.Combine(_root, "TuneroMedia." + System.Security.Cryptography.RandomNumberGenerator.GetHexString(8, lowercase: true));
        var folder = Directory.CreateDirectory(WorkFolder);
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(security);
        return Media.WorkFolder.Hold(WorkFolder);
    }

    public void DeleteWorkFolder(string folder)
    {
        Calls.Add("DeleteWorkFolder");
        Deleting?.Invoke(folder);
        if (DeleteThrowsArgument) throw new ArgumentException("refused");
        if (DeleteDenials > 0)
        {
            DeleteDenials--;
            // The message of the refusal in VM 4b: a file of the image that DISM no longer listed.
            throw new UnauthorizedAccessException($"Access to the path '{DeniedPath}' is denied.");
        }
        if (DeleteFailures > 0)
        {
            DeleteFailures--;
            throw new IOException("in use");
        }
        DeletedFolders.Add(folder);
        if (folder.StartsWith(_root, StringComparison.OrdinalIgnoreCase)) TestFolders.Delete(folder);
    }

    public long FreeBytes(string path) => Free;

    public IEnumerable<string> LocalDrives() => Drives;

    public IEnumerable<string> LeftoverWorkFolders(string drive) => Leftovers.TryGetValue(drive, out var list) ? list : [];

    /// <summary>The command lines of the running dism.exe processes.</summary>
    public List<string> DismRunning { get; } = [];

    /// <summary>They end at this look (-1: never); <see cref="DismEnded"/> runs then.</summary>
    public int DismEndsAfterLooks { get; set; } = -1;

    public Action? DismEnded { get; set; }
    public Action? DismLooked { get; set; }
    public int DismLooks { get; private set; }

    /// <summary>A dism.exe runs whose command line cannot be read.</summary>
    public bool DismUnreadable { get; set; }

    public IReadOnlyList<string>? DismCommandLines()
    {
        DismLooks++;
        if (DismUnreadable) return null;
        DismLooked?.Invoke();
        if (DismRunning.Count > 0 && DismEndsAfterLooks >= 0 && DismLooks >= DismEndsAfterLooks)
        {
            DismRunning.Clear();
            Calls.Add("DISM ended");
            DismEnded?.Invoke();
        }
        return DismRunning.ToList();
    }

    public IOfflineHive LoadSystemHive(string file)
    {
        Calls.Add("LoadHive");
        Assert.True(Path.IsPathFullyQualified(file), $"{file} is not absolute");
        if (!File.Exists(file)) throw new IOException($"{file} could not be loaded as a registry hive: The system cannot find the file specified.");
        LoadedHives.Add(file);
        return new FakeHive(this, file, File.ReadAllText(file));
    }

    // ---- writable hives of a mounted install.wim ----

    /// <summary>The hives loaded through <see cref="LoadWritableHive"/> (by name: SYSTEM, SOFTWARE), kept after they are unloaded so a test can read what was written.</summary>
    public Dictionary<string, FakeWritableHive> Hives { get; } = [];

    /// <summary>Hive names loaded and not unloaded yet.</summary>
    public List<string> LoadedWritableHives { get; } = [];

    /// <summary>Select\Current of the fake SYSTEM hive; null: the value is missing.</summary>
    public int? CurrentControlSet { get; set; } = 1;

    /// <summary>A write is dropped, so the read-back differs.</summary>
    public bool HiveDropsWrites { get; set; }
    public bool WritableHiveLoadFails { get; set; }

    /// <summary>Cancelled when a writable hive is loaded.</summary>
    public CancellationTokenSource? StopOnHiveLoad { get; set; }

    public IWritableHive LoadWritableHive(string file)
    {
        Assert.True(Path.IsPathFullyQualified(file), $"{file} is not absolute");
        var name = Path.GetFileName(file);
        Assert.EndsWith(@"\Windows\System32\config\" + name, file);
        Calls.Add("LoadWritableHive " + name);
        if (WritableHiveLoadFails) throw new IOException($"{file} could not be loaded as a registry hive: Access is denied.");
        var hive = new FakeWritableHive(this, name);
        Hives[name] = hive;
        LoadedWritableHives.Add(name);
        StopOnHiveLoad?.Cancel();
        return hive;
    }

    /// <summary>The hive's own unload gives up (a handle stays open) and leaves it loaded; the leftover unload then works.</summary>
    public bool HiveUnloadGivesUp { get; set; }

    public void UnloadLeftoverHives()
    {
        Calls.Add("UnloadLeftoverHives");
        LoadedHives.Clear();
        LoadedWritableHives.Clear();
    }

    public void Log(string line) => LogLines.Add(line);

    private sealed class FakeHive(FakeMediaSteps steps, string file, string unattendFile) : IOfflineHive
    {
        private bool _unloaded;

        public string? SetupValue(string name)
        {
            Assert.False(_unloaded, "the hive was read after it was unloaded");
            return name == "UnattendFile" && unattendFile.Length > 0 ? unattendFile : null;
        }

        public void Dispose()
        {
            if (_unloaded) return;
            _unloaded = true;
            steps.Calls.Add("UnloadHive");
            if (!steps.HiveUnloadGivesUp) steps.LoadedHives.Remove(file);
        }
    }
}

/// <summary>A registry hive of the mounted image, in memory: values by key and name.</summary>
internal sealed class FakeWritableHive(FakeMediaSteps steps, string name) : IWritableHive
{
    private readonly Dictionary<(string Key, string Name), int> _values = new();
    private bool _unloaded;

    public int? Get(string key, string valueName) => _values.TryGetValue((key, valueName), out var v) ? v : null;

    public string ControlSet =>
        steps.CurrentControlSet is { } n ? $"ControlSet{n:D3}" : throw new IOException(@"The Select\Current value of the SYSTEM hive is missing.");

    public void SetDword(string key, string valueName, int value)
    {
        Assert.False(_unloaded, "the hive was written after it was unloaded");
        if (!steps.HiveDropsWrites) _values[(key, valueName)] = value;
    }

    public int? GetDword(string key, string valueName)
    {
        Assert.False(_unloaded, "the hive was read after it was unloaded");
        return Get(key, valueName);
    }

    public void Unload()
    {
        if (_unloaded) return;
        _unloaded = true;
        steps.Calls.Add("UnloadWritableHive " + name);
        if (steps.HiveUnloadGivesUp) throw new IOException($"The image hive {name} could not be unloaded: a handle stays open.");
        steps.LoadedWritableHives.Remove(name);
    }

    public void Dispose()
    {
        try
        {
            Unload();
        }
        catch (IOException)
        {
            // Dispose never throws: the hive stays loaded for the leftover unload.
        }
    }
}

internal sealed class FakeDism(FakeMediaSteps steps) : IDism
{
    public List<string> Provisioned { get; set; } = [];

    /// <summary>/Apply-Image fails with a DISM error that a retry can fix (a full disk).</summary>
    public bool ApplyFails { get; set; }

    /// <summary>The capabilities and features the image holds (name to state), as /Get-Capabilities and /Get-Features list them.</summary>
    public Dictionary<string, string> Capabilities { get; set; } = [];
    public Dictionary<string, string> Features { get; set; } = [];
    public bool RemoveCapabilityFails { get; set; }
    public bool ProvisionedThrows { get; set; }
    public bool MountThrows { get; set; }
    public bool MountedImagesThrows { get; set; }
    public bool Healthy { get; set; } = true;
    /// <summary>/StartComponentCleanup fails with this DISM error code.</summary>
    public int? ComponentCleanupFails { get; set; }
    public int UnmountFailures { get; set; }
    public CancellationTokenSource? StopOnRemove { get; set; }
    public List<string> Mounted { get; } = [];
    public List<string> Unmounted { get; } = [];
    public Func<string, Img, Img>? ExportTamper { get; set; }
    public string? DoubleExportInto { get; set; }

    /// <summary>A mount of this image file (by name) fails, or is stopped by <see cref="StopOnMount"/> once it is mounted.</summary>
    public string? MountFailsFor { get; set; }
    public string? StopOnMountOf { get; set; }
    public CancellationTokenSource? StopOnMount { get; set; }

    /// <summary>A commit writes a header without a boot index, or changes the files on the way.</summary>
    public bool CommitBreaksHeader { get; set; }
    public Action<Dictionary<string, byte[]>>? CommitTamper { get; set; }

    private readonly Dictionary<string, (string Image, int Index, bool ReadOnly)> _mounts = new(StringComparer.OrdinalIgnoreCase);

    private static string Name(string path) => Path.GetFileName(path);

    private static void Absolute(string path) => Assert.True(Path.IsPathFullyQualified(path), $"{path} is not absolute");

    public Task<string> GetWimInfoAsync(string image, int? index, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Absolute(image);
        steps.Calls.Add($"WimInfo {Name(image)}" + (index is { } i ? $" {i}" : ""));
        var images = steps.ImagesAt(image);
        var text = new StringBuilder("Deployment Image Servicing and Management tool\nVersion: 10.0.26100.9549\n\nDetails for image : " + image + "\n\n");
        if (index is null)
        {
            for (var n = 0; n < images.Count; n++)
                text.Append($"Index : {n + 1}\nName : {images[n].Name}\nDescription : {images[n].Name}\nSize : 1.000 bytes\n\n");
        }
        else
        {
            if (index < 1 || index > images.Count) throw new DismException(87, "Error: 87\n\nThe specified image does not exist in the WIM.");
            var img = images[index.Value - 1];
            var version = img.Version.Split('.');
            // DISM's "WIM Bootable" line says No even for boot images (real 26H2 output); the header holds the boot index.
            text.Append($"Index : {index}\nName : {img.Name}\nDescription : {img.Name}\nSize : 1.000 bytes\nWIM Bootable : No\n");
            text.Append($"Architecture : {img.Architecture}\nHal : <undefined>\n");
            text.Append(version.Length >= 3
                ? $"Version : {string.Join('.', version.Take(3))}\nServicePack Build : {(version.Length > 3 ? version[3] : "1")}\n"
                : "Version : <undefined>\nServicePack Build : <undefined>\n");
            text.Append($"ServicePack Level : 0\nEdition : {img.Edition ?? "<undefined>"}\n");
            text.Append("Installation : Client\nLanguages :\n");
            if (img.OtherLanguage is { } other) text.Append($"\t{other}\n");
            text.Append($"\t{img.Language} (Default)\n");
        }
        text.Append("\nThe operation completed successfully.\n");
        return Task.FromResult(text.ToString());
    }

    public Task ApplyAsync(string image, int index, string target, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Absolute(image);
        Absolute(target);
        steps.Calls.Add($"Apply {Name(image)} {index}");
        if (ApplyFails) throw new DismException(112, "Error: 112\n\nThere is not enough space on the disk.");
        steps.WriteSetupFiles(target);
        if (steps.ApplyPlantsImage) steps.PutImages(Path.Combine(target, "sources", "install.wim"), [new Img("Windows 11 Pro", "Professional")]);
        p?.Report(50);
        return Task.CompletedTask;
    }

    public Task ExportAsync(string source, int index, string target, bool bootable, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Absolute(source);
        Absolute(target);
        steps.Calls.Add($"Export {Name(source)} {index} {Name(target)}" + (bootable ? " bootable" : ""));
        var img = steps.ImagesAt(source)[index - 1] with { Bootable = bootable };
        if (ExportTamper is not null) img = ExportTamper(target, img);
        steps.AddImage(target, img);
        if (string.Equals(Name(target), DoubleExportInto, StringComparison.OrdinalIgnoreCase)) steps.AddImage(target, img);
        p?.Report(50);
        return Task.CompletedTask;
    }

    public Task ExportRecoveryAsync(string source, int index, string target, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Absolute(source);
        Absolute(target);
        steps.Calls.Add($"ExportRecovery {Name(source)} {index} {Name(target)}");
        steps.AddImage(target, steps.ImagesAt(source)[index - 1]);
        if (DoubleRecoveryExport) steps.AddImage(target, steps.ImagesAt(source)[index - 1]);
        p?.Report(50);
        return Task.CompletedTask;
    }

    /// <summary>The export writes the image twice into install.esd (DISM adds to an existing file).</summary>
    public bool DoubleRecoveryExport { get; set; }

    public Task MountAsync(string image, int index, string mountDir, bool readOnly, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Absolute(image);
        Absolute(mountDir);
        Assert.True(Directory.Exists(mountDir), "the mount folder must exist");
        Assert.Empty(Directory.EnumerateFileSystemEntries(mountDir));
        steps.Calls.Add($"Mount {Name(image)} {index}" + (readOnly ? " readonly" : ""));
        if (MountThrows || string.Equals(Name(image), MountFailsFor, StringComparison.OrdinalIgnoreCase))
            throw new DismException(5, "Error: 5\n\nAccess is denied.");
        Mounted.Add(mountDir);
        _mounts[mountDir] = (image, index, readOnly);
        foreach (var (relative, content) in steps.FilesOf(image, index))
        {
            var path = Path.Combine(mountDir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
        }
        p?.Report(50);
        if (StopOnMount is { } stop && string.Equals(Name(image), StopOnMountOf, StringComparison.OrdinalIgnoreCase))
        {
            stop.Cancel();
            ct.ThrowIfCancellationRequested();
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> ProvisionedAsync(string mountDir, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("Provisioned");
        if (ProvisionedThrows) throw new DismException(87, "Error: 87\n\nThe parameter is incorrect.");
        return Task.FromResult<IReadOnlyList<string>>(Provisioned);
    }

    public Task RemoveProvisionedAsync(string mountDir, string packageName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add($"Remove {packageName}");
        if (StopOnRemove is { } stop)
        {
            stop.Cancel();
            ct.ThrowIfCancellationRequested();
        }
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<string, string>> CapabilitiesAsync(string mountDir, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("Capabilities");
        return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Capabilities, StringComparer.OrdinalIgnoreCase));
    }

    public Task RemoveCapabilityAsync(string mountDir, string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add($"RemoveCapability {name}");
        if (RemoveCapabilityFails) throw new DismException(87, "Error: 87\n\nThe parameter is incorrect.");
        return Task.CompletedTask;
    }

    public Task<IReadOnlyDictionary<string, string>> FeaturesAsync(string mountDir, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("Features");
        return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Features, StringComparer.OrdinalIgnoreCase));
    }

    public Task DisableFeatureAsync(string mountDir, string name, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add($"DisableFeature {name}");
        return Task.CompletedTask;
    }

    public Task ComponentCleanupAsync(string mountDir, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("ComponentCleanup");
        if (ComponentCleanupFails is { } code) throw new DismException(code, $"Error: 0x{code:x8}");
        return Task.CompletedTask;
    }

    public Task<string> CheckHealthAsync(string mountDir, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("CheckHealth");
        return Task.FromResult(Healthy
            ? "Image Version: 10.0.26300.9711\n\nNo component store corruption detected.\nThe operation completed successfully.\n"
            : "Image Version: 10.0.26300.9711\n\nThe component store is repairable.\nThe operation completed successfully.\n");
    }

    public Task UnmountAsync(string mountDir, bool commit, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add($"Unmount {(commit ? "commit" : "discard")}");
        if (UnmountFailures > 0)
        {
            UnmountFailures--;
            throw new DismException(5, "Error: 5\n\nAccess is denied.");
        }
        // An image that needs a remount (the PC restarted while it was mounted) cannot be unmounted before it.
        if (Status.TryGetValue(mountDir, out var status) && status != "Ok")
            throw new DismException(5, $"Error: 5\n\nThe image is not usable ({status}).");
        // A hive loaded from the image keeps its file open: DISM cannot unmount it.
        if (steps.LoadedHives.Any(h => h.StartsWith(mountDir + @"\", StringComparison.OrdinalIgnoreCase)))
            throw new DismException(5, "Error: 0xc1420117\n\nThe directory could not be completely unmounted.");
        if (_mounts.Remove(mountDir, out var mount))
        {
            if (commit)
            {
                Assert.False(mount.ReadOnly, "a read-only mount was committed");
                var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in Directory.EnumerateFiles(mountDir, "*", SearchOption.AllDirectories))
                    files[Path.GetRelativePath(mountDir, file)] = File.ReadAllBytes(file);
                CommitTamper?.Invoke(files);
                steps.Commit(mount.Image, mount.Index, files, CommitBreaksHeader);
            }
            // DISM leaves the empty mount folder behind.
            foreach (var entry in new DirectoryInfo(mountDir).EnumerateFileSystemInfos())
            {
                if (entry is DirectoryInfo d) d.Delete(recursive: true);
                else
                {
                    entry.Attributes = FileAttributes.Normal;
                    entry.Delete();
                }
            }
        }
        Unmounted.Add(mountDir);
        Mounted.RemoveAll(m => string.Equals(m, mountDir, StringComparison.OrdinalIgnoreCase));
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<MountedImage>> MountedImagesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("MountedImages");
        if (MountedImagesThrows) throw new DismException(5, "Error: 5\n\nAccess is denied.");
        return Task.FromResult<IReadOnlyList<MountedImage>>(Mounted.Select(m => new MountedImage(m, Status.GetValueOrDefault(m, "Ok"))).ToList());
    }

    /// <summary>The Status that Get-MountedImageInfo shows for a mount folder ("Ok" when not set here).</summary>
    public Dictionary<string, string> Status { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool RemountFails { get; set; }

    public Task RemountAsync(string mountDir, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Absolute(mountDir);
        steps.Calls.Add("Remount");
        if (RemountFails) throw new DismException(5, "Error: 5\n\nAccess is denied.");
        Status.Remove(mountDir);
        return Task.CompletedTask;
    }

    /// <summary>What /Cleanup-Mountpoints does: unmount an image DISM no longer lists, or bring it back into the list.</summary>
    public Action? CleanupDoes { get; set; }

    public Task CleanupMountpointsAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("CleanupMountpoints");
        CleanupDoes?.Invoke();
        return Task.CompletedTask;
    }
}

internal sealed class FakeIsoWriter(FakeMediaSteps steps) : IIsoWriter
{
    public CancellationTokenSource? StopWith { get; set; }
    public Action? BeforeWrite { get; set; }
    public string? Target { get; private set; }

    /// <summary>The write fails halfway (IMAPI2 error), leaving its partial file.</summary>
    public bool Fails { get; set; }

    public Task WriteAsync(string mediaFolder, string isoPath, string volumeName, IProgress<double>? p, CancellationToken ct)
    {
        steps.Calls.Add("WriteIso");
        BeforeWrite?.Invoke();
        if (Fails)
        {
            File.WriteAllText(isoPath + ".part", "half an ISO");
            throw new IOException("The ISO could not be written.");
        }
        Target = isoPath;
        if (StopWith is { } stop)
        {
            File.WriteAllText(isoPath + ".part", "half an ISO");
            stop.Cancel();
            ct.ThrowIfCancellationRequested();
        }
        var contents = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(mediaFolder, "*", SearchOption.AllDirectories))
            contents[Path.GetRelativePath(mediaFolder, file)] = File.ReadAllBytes(file);
        steps.IsoContents = contents;
        File.WriteAllText(isoPath, "ISO " + volumeName);
        p?.Report(1.0);
        return Task.CompletedTask;
    }
}

internal sealed class FakeIsoReader(FakeMediaSteps steps) : IIsoReader
{
    public int? AttachError { get; set; }
    public bool BootCatalogOk { get; set; } = true;

    /// <summary>The build never reads ISO info (the page does, before it).</summary>
    public Task<IsoInfo> ReadInfoAsync(string isoPath, CancellationToken ct) => throw new NotSupportedException();
    public List<string> Mismatch { get; set; } = [];
    public List<string> Verified { get; } = [];
    public string? VerifiedIso { get; private set; }

    public Task<string> CopyMediaAsync(string isoPath, string targetFolder, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("CopyMedia");
        if (AttachError is { } error) throw new IsoAttachException(error, $"The ISO could not be opened: error {error}.");
        steps.WriteSetupFiles(targetFolder);
        if (steps.OwnBootImages is { } boot) steps.PutImages(Path.Combine(targetFolder, "sources", "boot.wim"), boot);
        Img[] editions =
        [
            new("Windows 11 Home", "Core", steps.OwnArchitecture, steps.OwnVersion, Language: steps.OwnLanguage, OtherLanguage: steps.OwnOtherLanguage),
            new("Windows 11 Pro", "Professional", steps.OwnArchitecture, steps.OwnVersion, Language: steps.OwnLanguage, OtherLanguage: steps.OwnOtherLanguage),
        ];
        if (steps.OwnImageFile is { } name) steps.PutImages(Path.Combine(targetFolder, "sources", name), editions);
        if (steps.OwnBothImages)
        {
            steps.PutImages(Path.Combine(targetFolder, "sources", "install.wim"), editions);
            steps.PutImages(Path.Combine(targetFolder, "sources", "install.esd"), editions);
        }
        if (steps.PlantOldFiles)
        {
            FakeMediaSteps.Put(targetFolder, "autounattend.xml", "<old/>", readOnly: true);
            FakeMediaSteps.Put(targetFolder, "Unattend.xml", "<old/>", readOnly: true);
            FakeMediaSteps.Put(targetFolder, @"sources\autounattend.xml", "<old/>", readOnly: true);
            FakeMediaSteps.Put(targetFolder, @"sources\Unattend.XML", "<old/>");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Setup\Tunero\Tunero.exe", "old Tunero", readOnly: true);
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Setup\Tunero\old.txt", "old");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Setup\Scripts\keep.cmd", "rem keep");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Panther\unattend.xml", "<old/>", readOnly: true);
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Panther\AutoUnattend.XML", "<old/>");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Panther\Unattend\Unattend.xml", "<old/>");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Panther\Unattend\AutoUnattend.xml", "<old/>");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\System32\Sysprep\unattend.xml", "<old/>");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$$\Panther\notes.txt", "keep");
            // $1 is copied to the root of the Windows drive, where Setup also looks for Unattend.xml and Autounattend.xml.
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$1\Autounattend.xml", "<old/>");
            FakeMediaSteps.Put(targetFolder, @"sources\$OEM$\$1\keep.txt", "keep");
        }
        p?.Report(1.0);
        return Task.FromResult(targetFolder);
    }

    public Task<IsoCheck> VerifyAsync(string isoPath, string mediaFolder, IReadOnlyList<string> relativeFiles, IProgress<double>? p, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        steps.Calls.Add("VerifyIso");
        Assert.True(File.Exists(isoPath));
        VerifiedIso = isoPath;
        Verified.AddRange(relativeFiles);
        var mismatched = relativeFiles.Where(f => !File.Exists(Path.Combine(mediaFolder, f))).Concat(Mismatch).ToList();
        return Task.FromResult(new IsoCheck(BootCatalogOk, mismatched));
    }
}
