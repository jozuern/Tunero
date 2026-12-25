using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Optimizer.Core.Logging;

namespace Optimizer.Core.Interop;

/// <summary>What the start window shows, and how.</summary>
/// <param name="Title">The large line: the name of the app.</param>
/// <param name="Text">The line under it: what happens now.</param>
/// <param name="Dark">Dark mode; high contrast replaces both.</param>
/// <param name="TextScale">The size of the app's content (1 = 100 %), on top of the monitor's scaling.</param>
public sealed record SplashLook(string Title, string Text, bool Dark, double TextScale = 1);

/// <summary>
/// The small window of the first second: WPF needs more than a second before it draws anything, plain Windows calls need
/// none of it. It has its own thread, so the start behind it neither waits for it nor holds it up. It never takes the
/// focus, has no taskbar button and closes itself after <see cref="Limit"/>, whatever the start does.
/// </summary>
public sealed unsafe partial class SplashWindow
{
    /// <summary>A start that hangs must not leave a window behind that says it is working.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(15);

    // At 100 %, in pixels.
    private const int Width = 400, Padding = 24, Top = 32, IconSize = 64, IconGap = 12, TitleHeight = 40, TextGap = 4, Bottom = 32;
    private const int IconFrame = 256;

    private const string ClassName = "Tunero.Start";

    // The window procedure is a static function: Windows calls it for the one window of this process.
    private static SplashWindow? _current;

    private readonly Func<SplashLook> _look;
    private readonly bool _offScreen;
    private readonly Lock _gate = new();
    private SplashLook? _shown;
    private double _scale = 1;
    private nint _window;
    private bool _closed;

    private SplashWindow(Func<SplashLook> look, bool offScreen) => (_look, _offScreen) = (look, offScreen);

    /// <summary>When the window was drawn; null while it is not (or when it never was: closed first, or refused).</summary>
    public DateTime? ShownAt { get; private set; }

    /// <summary>Shows the window from a thread of its own and returns at once.</summary>
    /// <param name="look">Read on that thread.</param>
    /// <param name="offScreen">A measuring run: below the screen, as the app's own windows then are.</param>
    public static SplashWindow Show(Func<SplashLook> look, bool offScreen = false)
    {
        var splash = new SplashWindow(look, offScreen);
        _current = splash;
        new Thread(splash.Run) { IsBackground = true, Name = "start window" }.Start();
        return splash;
    }

    /// <summary>Closes the window, from any thread; one that is not open yet does not open any more.</summary>
    public void Close()
    {
        lock (_gate)
        {
            _closed = true;
            if (_window != 0) PostMessage(_window, WM_CLOSE, 0, 0);
        }
    }

    private void Run()
    {
        try
        {
            var look = _look();
            _shown = look;
            // The monitor the main window opens on: the one with the pointer (WPF's CenterScreen).
            GetCursorPos(out var pointer);
            var monitor = MonitorFromPoint(pointer, MONITOR_DEFAULTTONEAREST);
            _scale = (GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1) * look.TextScale;
            var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
            GetMonitorInfo(monitor, ref info);
            var (width, height) = Size(look, _scale);
            var x = (info.rcWork.Left + info.rcWork.Right - width) / 2;
            var y = (info.rcWork.Top + info.rcWork.Bottom - height) / 2;
            if (_offScreen) (x, y) = (0, GetSystemMetrics(SM_YVIRTUALSCREEN) + GetSystemMetrics(SM_CYVIRTUALSCREEN) + 100);

            var module = GetModuleHandle(null);
            fixed (char* name = ClassName)
            {
                var type = new WNDCLASSEXW
                {
                    cbSize = (uint)sizeof(WNDCLASSEXW), lpfnWndProc = &Procedure, hInstance = module, lpszClassName = name,
                    hCursor = LoadCursor(0, IDC_APPSTARTING),
                };
                if (RegisterClassEx(in type) == 0) return;
            }
            lock (_gate)
            {
                if (_closed) return;
                _window = CreateWindowEx(WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, ClassName, $"{look.Title}. {look.Text}", WS_POPUP, x, y, width, height, 0, 0, module, 0);
            }
            if (_window == 0) return;
            var corners = DWMWCP_ROUND;
            _ = DwmSetWindowAttribute(_window, DWMWA_WINDOW_CORNER_PREFERENCE, in corners, sizeof(int));
            SetTimer(_window, 1, (uint)Limit.TotalMilliseconds, 0);
            ShowWindow(_window, SW_SHOWNOACTIVATE);
            UpdateWindow(_window);
            ShownAt = DateTime.Now;
            while (GetMessage(out var message, 0, 0, 0) > 0) DispatchMessage(in message);
        }
        catch (Exception ex)
        {
            // Decoration of the start: whatever fails here, the app starts without it.
            Log.Warn("app", $"the start window failed: {ex.Message}");
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Procedure(nint window, uint message, nint w, nint l)
    {
        // An exception must not leave an unmanaged callback: it would end the process.
        try
        {
            switch (message)
            {
                case WM_PAINT when _current is { _shown: { } look } splash:
                    var dc = BeginPaint(window, out var paint);
                    if (GetClientRect(window, out var area)) Paint(dc, look, splash._scale, area.Right, area.Bottom);
                    EndPaint(window, in paint);
                    return 0;
                case WM_ERASEBKGND:
                    return 1;
                case WM_TIMER:
                    DestroyWindow(window);
                    return 0;
                case WM_DESTROY:
                    if (_current is { } closing)
                    {
                        lock (closing._gate) closing._window = 0;
                    }
                    PostQuitMessage(0);
                    return 0;
            }
        }
        catch (Exception ex)
        {
            Log.Warn("app", $"the start window failed: {ex.Message}");
        }
        return DefWindowProc(window, message, w, l);
    }

    /// <summary>The window's content as a picture (32 bits a pixel, blue first, no transparency), without a window.</summary>
    public static (int Width, int Height, byte[] Pixels) Render(SplashLook look, double scale)
    {
        scale *= look.TextScale;
        var (width, height) = Size(look, scale);
        var pixels = new byte[width * height * 4];
        WithBitmap(0, width, height, (dc, bits) =>
        {
            Paint(dc, look, scale, width, height);
            GdiFlush();
            Marshal.Copy(bits, pixels, 0, pixels.Length);
        });
        return (width, height, pixels);
    }

    private static int Px(int value, double scale) => (int)Math.Round(value * scale);

    /// <summary>The window is as high as its text needs: one line, or two with a longer language or a wider font.</summary>
    private static (int Width, int Height) Size(SplashLook look, double scale)
    {
        var text = 0;
        WithBitmap(0, 1, 1, (dc, _) => text = Draw(dc, look.Text, TextFont, false, scale, 0, new RECT { Left = Px(Padding, scale), Right = Px(Width - Padding, scale) }, measure: true));
        return (Px(Width, scale), Px(Top + IconSize + IconGap + TitleHeight + TextGap + Bottom, scale) + text);
    }

    private static void Paint(nint dc, SplashLook look, double scale, int width, int height)
    {
        var (back, title, text) = Colors(look.Dark);
        Fill(dc, back, width, height);
        PaintIcon(dc, back, (width - Px(IconSize, scale)) / 2, Px(Top, scale), Px(IconSize, scale));
        var y = Px(Top + IconSize + IconGap, scale);
        var line = new RECT { Left = Px(Padding, scale), Top = y, Right = width - Px(Padding, scale), Bottom = y + Px(TitleHeight, scale) };
        Draw(dc, look.Title, TitleFont, true, scale, title, line, measure: false);
        line.Top = line.Bottom + Px(TextGap, scale);
        line.Bottom = height;
        Draw(dc, look.Text, TextFont, false, scale, text, line, measure: false);
    }

    /// <summary>Windows 11's window and text colors in the app's two themes; high contrast brings its own.</summary>
    private static (uint Back, uint Title, uint Text) Colors(bool dark)
    {
        var contrast = new HIGHCONTRASTW { cbSize = (uint)sizeof(HIGHCONTRASTW) };
        if (SystemParametersInfo(SPI_GETHIGHCONTRAST, contrast.cbSize, ref contrast, 0) && (contrast.dwFlags & HCF_HIGHCONTRASTON) != 0)
            return (GetSysColor(COLOR_WINDOW), GetSysColor(COLOR_WINDOWTEXT), GetSysColor(COLOR_WINDOWTEXT));
        return dark ? (0x202020u, 0xFFFFFFu, 0xCFCFCFu) : (0xF3F3F3u, 0x1A1A1Au, 0x5C5C5Cu);
    }

    private static void Fill(nint dc, uint color, int width, int height)
    {
        var brush = CreateSolidBrush(color);
        FillRect(dc, new RECT { Right = width, Bottom = height }, brush);
        DeleteObject(brush);
    }

    /// <summary>The exe's own icon, from its largest frame: Windows scales a smaller one up coarsely.</summary>
    private static void PaintIcon(nint dc, uint back, int x, int y, int size)
    {
        var icon = LoadImage(GetModuleHandle(null), ApplicationIcon, IMAGE_ICON, IconFrame, IconFrame, 0);
        if (icon == 0) return;
        WithBitmap(dc, IconFrame, IconFrame, (from, _) =>
        {
            Fill(from, back, IconFrame, IconFrame);
            DrawIconEx(from, 0, 0, icon, IconFrame, IconFrame, 0, 0, DI_NORMAL);
            SetStretchBltMode(dc, HALFTONE);
            StretchBlt(dc, x, y, size, size, from, 0, 0, IconFrame, IconFrame, SRCCOPY);
        });
        DestroyIcon(icon);
    }

    // Windows 11's fonts; where one is missing, Windows takes the closest it has.
    private static readonly (string Name, int Size, int Weight) TitleFont = ("Segoe UI Variable Display", 28, 600), TextFont = ("Segoe UI Variable Text", 14, 400);

    /// <summary>Draws centered text, wrapped between words unless it is one line; returns the height it needs.</summary>
    private static int Draw(nint dc, string text, (string Name, int Size, int Weight) type, bool oneLine, double scale, uint color, RECT area, bool measure)
    {
        var font = CreateFont(-Px(type.Size, scale), 0, 0, 0, type.Weight, 0, 0, 0, DEFAULT_CHARSET, 0, 0, CLEARTYPE_QUALITY, 0, type.Name);
        var before = SelectObject(dc, font);
        SetBkMode(dc, TRANSPARENT);
        SetTextColor(dc, color);
        var height = DrawText(dc, text, text.Length, ref area, DT_CENTER | DT_NOPREFIX | (oneLine ? DT_SINGLELINE | DT_VCENTER : DT_WORDBREAK) | (measure ? DT_CALCRECT : 0));
        SelectObject(dc, before);
        DeleteObject(font);
        return height;
    }

    /// <summary>Runs <paramref name="use"/> with a drawing context in memory and the address of its pixels (top row first).</summary>
    private static void WithBitmap(nint like, int width, int height, Action<nint, nint> use)
    {
        var dc = CreateCompatibleDC(like);
        var header = new BITMAPINFOHEADER { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 };
        var bitmap = CreateDIBSection(dc, in header, 0, out var bits, 0, 0);
        try
        {
            if (bitmap == 0) return;
            var before = SelectObject(dc, bitmap);
            use(dc, bits);
            SelectObject(dc, before);
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }

    // ---------- user32, gdi32, dwmapi, shcore ----------

    private const uint WS_POPUP = 0x80000000, WS_EX_TOPMOST = 0x8, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const uint WM_DESTROY = 0x2, WM_PAINT = 0xF, WM_CLOSE = 0x10, WM_ERASEBKGND = 0x14, WM_TIMER = 0x113;
    private const int SW_SHOWNOACTIVATE = 4, SM_YVIRTUALSCREEN = 77, SM_CYVIRTUALSCREEN = 79, COLOR_WINDOW = 5, COLOR_WINDOWTEXT = 8;
    private const uint MONITOR_DEFAULTTONEAREST = 2, SPI_GETHIGHCONTRAST = 0x42, HCF_HIGHCONTRASTON = 1;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33, DWMWCP_ROUND = 2;
    private const nint IDC_APPSTARTING = 32650, ApplicationIcon = 32512;   // the number the compiler gives ApplicationIcon
    private const uint IMAGE_ICON = 1, DI_NORMAL = 3, SRCCOPY = 0xCC0020;
    private const int HALFTONE = 4, TRANSPARENT = 1;
    private const uint DEFAULT_CHARSET = 1, CLEARTYPE_QUALITY = 5;
    private const uint DT_CENTER = 0x1, DT_VCENTER = 0x4, DT_WORDBREAK = 0x10, DT_SINGLELINE = 0x20, DT_CALCRECT = 0x400, DT_NOPREFIX = 0x800;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG { public nint hwnd; public uint message; public nint wParam, lParam; public uint time; public POINT pt; public uint lPrivate; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public uint cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT { public nint hdc; public int fErase; public RECT rcPaint; public int fRestore, fIncUpdate; public fixed byte rgbReserved[32]; }

    [StructLayout(LayoutKind.Sequential)]
    private struct HIGHCONTRASTW { public uint cbSize, dwFlags; public nint lpszDefaultScheme; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth, biHeight;
        public ushort biPlanes, biBitCount;
        public uint biCompression, biSizeImage;
        public int biXPelsPerMeter, biYPelsPerMeter;
        public uint biClrUsed, biClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WNDCLASSEXW
    {
        public uint cbSize, style;
        public delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint> lpfnWndProc;
        public int cbClsExtra, cbWndExtra;
        public nint hInstance, hIcon, hCursor, hbrBackground;
        public char* lpszMenuName, lpszClassName;
        public nint hIconSm;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string? name);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)]
    private static partial ushort RegisterClassEx(in WNDCLASSEXW type);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial nint CreateWindowEx(uint exStyle, string type, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint module, nint parameter);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    private static partial nint DefWindowProc(nint window, uint message, nint w, nint l);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShowWindow(nint window, int show);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateWindow(nint window);

    [LibraryImport("user32.dll")]
    private static partial nuint SetTimer(nint window, nuint id, uint milliseconds, nint procedure);

    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    private static partial int GetMessage(out MSG message, nint window, uint first, uint last);

    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    private static partial nint DispatchMessage(in MSG message);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint w, nint l);

    [LibraryImport("user32.dll")]
    private static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetClientRect(nint window, out RECT area);

    [LibraryImport("user32.dll")]
    private static partial nint BeginPaint(nint window, out PAINTSTRUCT paint);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool EndPaint(nint window, in PAINTSTRUCT paint);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out POINT point);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromPoint(POINT point, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MONITORINFO info);

    [LibraryImport("shcore.dll")]
    private static partial int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("user32.dll")]
    private static partial uint GetSysColor(int index);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint action, uint size, ref HIGHCONTRASTW value, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "LoadCursorW")]
    private static partial nint LoadCursor(nint module, nint name);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW")]
    private static partial nint LoadImage(nint module, nint name, uint type, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DrawIconEx(nint dc, int x, int y, nint icon, int width, int height, uint step, nint brush, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll")]
    private static partial int FillRect(nint dc, in RECT area, nint brush);

    [LibraryImport("user32.dll", EntryPoint = "DrawTextW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int DrawText(nint dc, string text, int length, ref RECT area, uint format);

    [LibraryImport("gdi32.dll", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut,
        uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string name);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateSolidBrush(uint color);

    [LibraryImport("gdi32.dll")]
    private static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    private static partial int SetBkMode(nint dc, int mode);

    [LibraryImport("gdi32.dll")]
    private static partial uint SetTextColor(nint dc, uint color);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DeleteDC(nint dc);

    [LibraryImport("gdi32.dll")]
    private static partial nint CreateDIBSection(nint dc, in BITMAPINFOHEADER header, uint usage, out nint bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    private static partial int SetStretchBltMode(nint dc, int mode);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool StretchBlt(nint dc, int x, int y, int width, int height, nint from, int fromX, int fromY, int fromWidth, int fromHeight, uint operation);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GdiFlush();

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);
}
