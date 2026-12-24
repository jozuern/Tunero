using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Optimizer.Core.Apps;

namespace Optimizer.App.Services;

/// <summary>
/// The icons of programs, read from their own files as data: nothing is started and nothing comes from the internet. Each
/// is read once per session, away from the window's thread and at most two at a time. A file without an icon, one that is
/// not there and one that may not be read (<see cref="IconFile.MayRead"/>) give none, and the page shows its neutral one.
/// </summary>
internal static class ExeIcons
{
    /// <summary>The large size: sharp up to a scale of 200 percent where pages show it at 24.</summary>
    private const int Large = 48;

    private const int Small = 16;

    private static readonly ConcurrentDictionary<(string Path, int Index, int Size), ImageSource?> Cache = new(new KeyComparer());
    private static readonly SemaphoreSlim Readers = new(2);

    /// <summary>The small icon of an exe (the lists of Live readings).</summary>
    public static void Load(string path, Action<ImageSource> show) => Load(new IconFile(path), Small, show);

    /// <summary>The icon for a row of a list. <paramref name="show"/> runs at once when the icon is known, otherwise later on the window's thread.</summary>
    public static void LoadLarge(IconFile file, Action<ImageSource> show) => Load(file, Large, show);

    private static void Load(IconFile file, int size, Action<ImageSource> show)
    {
        var key = (file.Path, file.Index, size);
        if (Cache.TryGetValue(key, out var cached))
        {
            if (cached is not null) show(cached);
            return;
        }
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        Task.Run(async () =>
        {
            await Readers.WaitAsync();
            ImageSource? icon;
            try
            {
                icon = Cache.GetOrAdd(key, _ => Read(file, size));
            }
            finally
            {
                Readers.Release();
            }
            if (icon is not null) _ = dispatcher.BeginInvoke(() => show(icon));
        }).Forget("program icon");
    }

    /// <summary>Null when the file has no icon or it cannot be read.</summary>
    internal static ImageSource? Read(IconFile file, int size)
    {
        if (!file.MayRead()) return null;
        try
        {
            if (SHDefExtractIcon(file.Path, file.Index, 0, out var handle, IntPtr.Zero, (uint)size) != 0 || handle == IntPtr.Zero) return null;
            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(handle, System.Windows.Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally
            {
                DestroyIcon(handle);
            }
        }
        catch (Exception)
        {
            // A damaged icon in somebody's file: the neutral one stays.
            return null;
        }
    }

    private sealed class KeyComparer : IEqualityComparer<(string Path, int Index, int Size)>
    {
        public bool Equals((string Path, int Index, int Size) a, (string Path, int Index, int Size) b) =>
            a.Index == b.Index && a.Size == b.Size && string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Path, int Index, int Size) k) => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(k.Path), k.Index, k.Size);
    }

    /// <param name="sizes">The large icon's size in the low word; the small one (high word) is not asked for.</param>
    /// <returns>0 when an icon was found, 1 when the file has none.</returns>
    [DllImport("shell32.dll", EntryPoint = "SHDefExtractIconW", CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SHDefExtractIcon(string file, int index, uint flags, out IntPtr large, IntPtr small, uint sizes);

    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool DestroyIcon(IntPtr icon);
}
