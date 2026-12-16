using System.Diagnostics;

namespace Optimizer.Core.Storage;

/// <summary>What a scan learned about an entry.</summary>
/// <remarks>
/// <see cref="ReparsePoint"/>: a link (junction, symbolic link, mount point: a reparse point whose tag is a name
/// surrogate), file or folder; a folder that is one is not entered. <see cref="NonLinkReparse"/>: any other reparse point,
/// or one whose tag could not be read: a OneDrive placeholder, a file Windows compressed (WOF) or deduplicated; a folder
/// that is one is entered. <see cref="CloudSync"/>: with <see cref="NonLinkReparse"/>, the tag is a cloud files tag
/// (OneDrive and other sync apps). The Recycle Bin move refuses every reparse point, so the page refuses them first
/// (<see cref="RecycleRules.CheckEntry"/>).
/// </remarks>
[Flags]
public enum EntryFlags : byte
{
    None = 0, Folder = 1, System = 2, CloudOnly = 4, ReparsePoint = 8, Unreadable = 16, NonLinkReparse = 32, CloudSync = 64,
}

/// <summary>Reparse tags as both readers classify them.</summary>
public static class ReparseTags
{
    private const uint AttrReparse = 0x400;
    /// <summary>Tag bit of links (junction, mount point, symlink).</summary>
    public const uint NameSurrogate = 0x2000_0000;

    /// <summary>IO_REPARSE_TAG_CLOUD and CLOUD_1 to CLOUD_F (0x9000x01A): the cloud files filter, OneDrive's placeholders among them.</summary>
    public static bool IsCloud(uint tag) => (tag & 0xFFFF_0FFF) == 0x9000_001A;

    /// <summary>
    /// The reparse flags of an entry with these attributes and tag: <see cref="EntryFlags.ReparsePoint"/> for a link,
    /// <see cref="EntryFlags.NonLinkReparse"/> (and <see cref="EntryFlags.CloudSync"/> for a cloud tag) for any other
    /// reparse point, also one whose tag is not known (0).
    /// </summary>
    public static EntryFlags Flags(uint attributes, uint tag) =>
        (attributes & AttrReparse) == 0 ? EntryFlags.None
        : (tag & NameSurrogate) != 0 ? EntryFlags.ReparsePoint
        : EntryFlags.NonLinkReparse | (IsCloud(tag) ? EntryFlags.CloudSync : EntryFlags.None);
}

/// <summary>Which reader produced a tree: the file table (fast, needs admin) or a plain folder walk.</summary>
public enum ScanReader { FileTable, Folders }

/// <summary>Bytes and file count of one extension (lower case, no dot) across the tree.</summary>
public sealed record TypeTotal(string Extension, FileGroup Group, long Bytes, int Count);

/// <summary>
/// Result of a storage scan. Entries are indexes into parallel arrays (a drive can hold millions of files, so no
/// object per entry); a removed entry keeps its slot and is skipped. Created through <see cref="Builder"/>.
/// </summary>
public sealed class DiskTree
{
    private readonly string[] _name;
    private readonly int[] _parent;
    private readonly long[] _size;
    private readonly long[] _allocated;
    private readonly int[] _files;
    private readonly DateTime[] _lastWrite;
    private readonly EntryFlags[] _flags;
    private readonly bool[] _removed;
    private readonly List<int>?[] _children;

    private DiskTree(string rootPath, int count, string[] name, int[] parent, long[] size, long[] allocated, int[] files,
        DateTime[] lastWrite, EntryFlags[] flags, List<int>?[] children, ScanReader reader, TimeSpan elapsed, int lost,
        long cloudOnlyBytes, int cloudOnlyFiles)
    {
        CloudOnlyBytes = cloudOnlyBytes;
        CloudOnlyFiles = cloudOnlyFiles;
        RootPath = rootPath;
        Count = count;
        _name = name; _parent = parent; _size = size; _allocated = allocated; _files = files;
        _lastWrite = lastWrite; _flags = flags; _children = children;
        _removed = new bool[name.Length];
        Reader = reader;
        Elapsed = elapsed;
        Lost = lost;
    }

    public string RootPath { get; }
    public ScanReader Reader { get; }
    public TimeSpan Elapsed { get; }
    /// <summary>Entries the reader could not see (access denied, vanished while scanning).</summary>
    public int Lost { get; }
    /// <summary>Slots used, including removed entries.</summary>
    public int Count { get; }
    public int Root => 0;

    /// <summary>
    /// Files that are online only (OneDrive and other cloud folders): they take no space on this PC, so they count as 0
    /// bytes and no file in every size, and the largest files and file types leave them out. Their full size is here.
    /// Counted at their full size, a OneDrive folder of online photos looked like the biggest thing on a full drive.
    /// </summary>
    public long CloudOnlyBytes { get; }

    public int CloudOnlyFiles { get; }

    private bool IsCloudOnlyFile(int i) => (_flags[i] & (EntryFlags.CloudOnly | EntryFlags.Folder)) == EntryFlags.CloudOnly;

    public string Name(int i) => _name[i];
    public int Parent(int i) => _parent[i];
    public long Size(int i) => _size[i];
    /// <summary>Space on disk; -1 when unknown for this entry or any entry below it.</summary>
    public long Allocated(int i) => _allocated[i];
    /// <summary>1 for a file (0 for one that is online only); for a folder the number of files below it (folders are not counted).</summary>
    public int Files(int i) => _files[i];
    public DateTime LastWriteUtc(int i) => _lastWrite[i];
    public EntryFlags Flags(int i) => _flags[i];
    public bool IsFolder(int i) => (_flags[i] & EntryFlags.Folder) != 0;
    /// <summary>Removed by <see cref="Remove"/> (itself or a folder above it): the page drops what it showed of it.</summary>
    public bool IsRemoved(int i) => _removed[i];
    public FileGroup Group(int i) => IsFolder(i) ? FileGroup.Other : FileTypes.GroupOf(Path.GetExtension(_name[i].AsSpan()));

    public IEnumerable<int> Children(int i) => _children[i] is { } list ? list.ToArray() : [];

    /// <summary>Number of children, without the copy <see cref="Children"/> makes (the treemap reads them on every layout).</summary>
    public int ChildCount(int i) => _children[i]?.Count ?? 0;

    /// <summary>The k-th child, largest first; k below <see cref="ChildCount"/>.</summary>
    public int Child(int i, int k) => _children[i]![k];

    public string FullPath(int i)
    {
        if (i == Root) return RootPath;
        var parts = new Stack<string>();
        for (var n = i; n != Root; n = _parent[n]) parts.Push(_name[n]);
        return Path.Combine(RootPath, string.Join('\\', parts));
    }

    /// <summary>
    /// Unlinks an entry (and everything below it) and subtracts it from every ancestor. Each ancestor then moves back
    /// among its siblings, so every child list stays largest first (the treemap and the folder list rely on it).
    /// </summary>
    public void Remove(int i)
    {
        if (i == Root || _removed[i]) return;
        var size = _size[i];
        var allocated = _allocated[i];
        var files = IsCloudOnlyFile(i) ? 0 : _files[i];
        for (var p = _parent[i]; p >= 0; p = _parent[p])
        {
            _size[p] -= size;
            _files[p] -= files;
            // An unknown ancestor stays unknown: the other unknown entries are not tracked.
            if (_allocated[p] >= 0 && allocated >= 0) _allocated[p] -= allocated;
        }
        _children[_parent[i]]!.Remove(i);
        MarkRemoved(i);
        for (var c = _parent[i]; c != Root; c = _parent[c]) Sink(c);
    }

    /// <summary>Moves a folder that shrank past the siblings that are now larger (or as large and added earlier).</summary>
    private void Sink(int c)
    {
        var list = _children[_parent[c]]!;
        var k = list.IndexOf(c);
        while (k + 1 < list.Count && (_size[list[k + 1]] > _size[c] || (_size[list[k + 1]] == _size[c] && list[k + 1] < c)))
        {
            list[k] = list[k + 1];
            k++;
        }
        list[k] = c;
    }

    public IReadOnlyList<int> LargestFiles(int count) =>
        Files().OrderByDescending(i => _size[i]).Take(Math.Max(0, count)).ToArray();

    /// <summary>One pass over the files; an extension becomes a string once, not once per file.</summary>
    public IReadOnlyList<TypeTotal> TypeTotals()
    {
        var totals = new Dictionary<string, (long Bytes, int Count)>(StringComparer.Ordinal);
        var lookup = totals.GetAlternateLookup<ReadOnlySpan<char>>();
        Span<char> buffer = stackalloc char[MaxName];
        foreach (var i in Files())
        {
            var ext = LowerExtension(i, buffer);
            lookup[ext] = lookup.TryGetValue(ext, out var t) ? (t.Bytes + _size[i], t.Count + 1) : (_size[i], 1);
        }
        return totals.Select(t => new TypeTotal(t.Key, FileTypes.GroupOf(t.Key), t.Value.Bytes, t.Value.Count))
            .OrderByDescending(t => t.Bytes)
            .ToArray();
    }

    public IReadOnlyList<int> LargestFilesOfType(string extension, int count)
    {
        var key = (extension ?? "").TrimStart('.').ToLowerInvariant();
        var matches = new List<int>();
        Span<char> buffer = stackalloc char[MaxName];
        foreach (var i in Files())
            if (LowerExtension(i, buffer).SequenceEqual(key)) matches.Add(i);
        return matches.OrderByDescending(i => _size[i]).Take(Math.Max(0, count)).ToArray();
    }

    /// <summary>The files that lie on the disk: not removed, not online only.</summary>
    private IEnumerable<int> Files()
    {
        for (var i = 1; i < Count; i++)
            if (!_removed[i] && (_flags[i] & (EntryFlags.Folder | EntryFlags.CloudOnly)) == 0) yield return i;
    }

    /// <summary>Longest name NTFS and FAT allow: every extension fits the buffer of <see cref="LowerExtension"/>.</summary>
    private const int MaxName = 256;

    /// <summary>The extension of a file, lower case without the dot, written to <paramref name="buffer"/> (a longer one is copied).</summary>
    private ReadOnlySpan<char> LowerExtension(int i, Span<char> buffer)
    {
        var ext = Path.GetExtension(_name[i].AsSpan()).TrimStart('.');
        var n = ext.ToLowerInvariant(buffer);
        return n >= 0 ? buffer[..n] : ext.ToString().ToLowerInvariant();
    }

    private void MarkRemoved(int i)
    {
        var stack = new Stack<int>();
        stack.Push(i);
        while (stack.Count > 0)
        {
            var n = stack.Pop();
            _removed[n] = true;
            if (_children[n] is { } list) foreach (var c in list) stack.Push(c);
        }
    }

    /// <summary>Collects entries during a scan; parents must be added before their children. Not thread safe.</summary>
    public sealed class Builder
    {
        private readonly string _rootPath;
        private string[] _name;
        private int[] _parent;
        private long[] _size;
        private long[] _allocated;
        private DateTime[] _lastWrite;
        private EntryFlags[] _flags;
        private int _count;

        /// <param name="capacity">Entries expected, the root included (the file table reader knows them in advance).</param>
        public Builder(string rootPath, int capacity = 1024)
        {
            _rootPath = rootPath;
            capacity = Math.Max(capacity, 1);
            _name = new string[capacity];
            _parent = new int[capacity];
            _size = new long[capacity];
            _allocated = new long[capacity];
            _lastWrite = new DateTime[capacity];
            _flags = new EntryFlags[capacity];
            Append(-1, rootPath, 0, 0, default, EntryFlags.Folder);
        }

        public int Root => 0;

        public int AddFolder(int parent, string name, DateTime lastWriteUtc, EntryFlags flags) =>
            Append(parent, name, 0, 0, lastWriteUtc, flags | EntryFlags.Folder);

        /// <param name="allocated">Space on disk, -1 when unknown.</param>
        /// <remarks>An online-only file (<see cref="EntryFlags.CloudOnly"/>) is kept with 0 bytes: see <see cref="DiskTree.CloudOnlyBytes"/>.</remarks>
        public int AddFile(int parent, string name, long size, long allocated, DateTime lastWriteUtc, EntryFlags flags)
        {
            if ((flags & EntryFlags.CloudOnly) == 0) return Append(parent, name, size, allocated, lastWriteUtc, flags & ~EntryFlags.Folder);
            _cloudOnlyBytes += Math.Max(0, size);
            _cloudOnlyFiles++;
            return Append(parent, name, 0, 0, lastWriteUtc, flags & ~EntryFlags.Folder);
        }

        private long _cloudOnlyBytes;
        private int _cloudOnlyFiles;

        /// <summary>Sums sizes, allocated space and file counts bottom-up and orders children by size, largest first. Once only.</summary>
        public DiskTree Build(ScanReader reader, TimeSpan elapsed, int lost = 0) => Build(reader, () => elapsed, lost);

        /// <summary>As <see cref="Build(ScanReader, TimeSpan, int)"/>, with the time read when the tree is done, so it includes the summing and sorting.</summary>
        public DiskTree Build(ScanReader reader, Stopwatch watch, int lost = 0) => Build(reader, () => watch.Elapsed, lost);

        private DiskTree Build(ScanReader reader, Func<TimeSpan> elapsed, int lost)
        {
            var n = _count;
            var size = Fit(_size, n);
            var allocated = Fit(_allocated, n);
            var files = new int[n];
            var children = new List<int>?[n];
            // Each folder's list made once at its final size: millions of entries leave no grown-out lists behind.
            var childCount = new int[n];
            for (var i = 1; i < n; i++) childCount[_parent[i]]++;
            for (var i = 0; i < n; i++)
            {
                if ((_flags[i] & EntryFlags.Folder) != 0) { children[i] = new List<int>(childCount[i]); size[i] = 0; allocated[i] = 0; }
                else files[i] = (_flags[i] & EntryFlags.CloudOnly) == 0 ? 1 : 0;
            }
            // Parents precede children, so one reverse pass finishes every folder before it is added to its own parent.
            for (var i = n - 1; i > 0; i--)
            {
                var p = _parent[i];
                children[p]!.Add(i);
                size[p] += size[i];
                files[p] += files[i];
                allocated[p] = allocated[p] < 0 || allocated[i] < 0 ? -1 : allocated[p] + allocated[i];
            }
            // Largest first, then in the order added; sorted in place.
            Comparison<int> bySize = (a, b) => size[a] != size[b] ? size[b].CompareTo(size[a]) : a.CompareTo(b);
            foreach (var list in children)
                if (list is { Count: > 1 }) list.Sort(bySize);
            return new DiskTree(_rootPath, n, Fit(_name, n), Fit(_parent, n), size, allocated, files, Fit(_lastWrite, n),
                Fit(_flags, n), children, reader, elapsed(), lost, _cloudOnlyBytes, _cloudOnlyFiles);
        }

        /// <summary>
        /// The array itself when it is no more than an eighth too long (presized from a count known in advance), else a
        /// copy of the used part: no copy of millions of entries just to drop a few unused slots.
        /// </summary>
        private static T[] Fit<T>(T[] array, int n) => array.Length - n <= n / 8 ? array : array[..n];

        private int Append(int parent, string name, long size, long allocated, DateTime lastWrite, EntryFlags flags)
        {
            if (_count == _name.Length)
            {
                var cap = _count * 2;
                Array.Resize(ref _name, cap); Array.Resize(ref _parent, cap); Array.Resize(ref _size, cap);
                Array.Resize(ref _allocated, cap); Array.Resize(ref _lastWrite, cap); Array.Resize(ref _flags, cap);
            }
            var i = _count++;
            _name[i] = name; _parent[i] = parent; _size[i] = size; _allocated[i] = allocated;
            _lastWrite[i] = lastWrite; _flags[i] = flags;
            return i;
        }
    }
}
