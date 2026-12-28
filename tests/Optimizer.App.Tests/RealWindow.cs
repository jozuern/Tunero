using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Optimizer.App.Views;
using Xunit.Abstractions;

[assembly: TestCollectionOrderer("Optimizer.App.Tests.RealWindowsLast", "Optimizer.App.Tests")]

namespace Optimizer.App.Tests;

/// <summary>
/// The app's window as a user has it, for what only the window decides: which handler gets a key first, where WPF leaves
/// the focus. It opens on a Windows desktop of its own that is never shown, so nothing appears in front of anybody and
/// no other program loses the focus; there it is in front and gets its keys as on the real one. Its view model is a
/// <see cref="WindowFixture"/>. The process can have one <see cref="Application"/> only, and after its end WPF opens no
/// window any more: it is made for the first of these tests, which run after all others (<see cref="RealWindowsLast"/>).
/// </summary>
public sealed class RealWindow : IDisposable
{
    private readonly Thread _thread;
    private static IntPtr _desktop;
    private readonly TaskCompletionSource<(Dispatcher Dispatcher, App App)> _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public RealWindow()
    {
        _thread = new Thread(Live) { IsBackground = true, Name = "window tests" };
        _thread.Start();
    }

    private void Live()
    {
        var desktop = IntPtr.Zero;
        try
        {
            // A name of its own: two runs at the same time would otherwise share the desktop and take each other's focus.
            desktop = CreateDesktop($"TuneroTests{Environment.ProcessId}", IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);
            if (desktop == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
            if (!SetThreadDesktop(desktop)) throw new System.ComponentModel.Win32Exception();
            _desktop = desktop;
            // Only now: a thread that starts as STA has a window of COM's already, and Windows moves no thread with a window.
            Thread.CurrentThread.TrySetApartmentState(ApartmentState.Unknown);
            Thread.CurrentThread.SetApartmentState(ApartmentState.STA);
            _started.SetResult((Dispatcher.CurrentDispatcher, Application()));
        }
        catch (Exception ex)
        {
            _started.SetException(ex);
            return;
        }
        Dispatcher.Run();
        CloseDesktop(desktop);
    }

    /// <summary>The app with its styles, without its start: that would read this PC and open its own window.</summary>
    private static App Application()
    {
        var posted = new List<DispatcherOperation>();
        void Note(object? sender, DispatcherHookEventArgs e) => posted.Add(e.Operation);
        Dispatcher.CurrentDispatcher.Hooks.OperationPosted += Note;
        var app = new App();
        Dispatcher.CurrentDispatcher.Hooks.OperationPosted -= Note;
        foreach (var start in posted) start.Abort();
        app.InitializeComponent();
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        return app;
    }

    /// <summary>Opens the window on <paramref name="fixture"/> after its first scan, runs <paramref name="test"/> on its thread and closes it.</summary>
    internal void Run(WindowFixture fixture, Func<MainWindow, Task> test)
    {
        var (dispatcher, app) = _started.Task.GetAwaiter().GetResult();
        dispatcher.InvokeAsync(async () =>
        {
            await fixture.Vm.ScanAsync();
            var window = new MainWindow(fixture.Vm);
            var (width, height) = (window.Width, window.Height);
            window.SourceInitialized += (_, _) =>
            {
                System.Windows.Interop.HwndSource.FromHwnd(new System.Windows.Interop.WindowInteropHelper(window).Handle)!.AddHook(AnySize);
                // The app has just fitted the window into the screen: on a small one, as a build server has, it is smaller
                // then and maximized, and a maximized window ignores a new width. Every test starts from the same size.
                window.WindowState = WindowState.Normal;
                (window.Width, window.Height) = (width, height);
            };
            app.MainWindow = window;
            try
            {
                window.Show();
                await Settle();
                await test(window);
            }
            finally
            {
                window.Close();
                app.MainWindow = null;
            }
        }).Task.Unwrap().WaitAsync(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Windows makes no window larger than the screen, and a build server's has 1024 x 768: a test that asks for 2200 px would
    /// look at a window of 1040 there. This lets the window have the size it asks for on every PC.
    /// </summary>
    private static IntPtr AnySize(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int getMinMaxInfo = 0x0024, maxTrackSize = 4 * 8;
        if (message == getMinMaxInfo)
        {
            Marshal.WriteInt32(lParam, maxTrackSize, 8000);
            Marshal.WriteInt32(lParam, maxTrackSize + 4, 8000);
        }
        return IntPtr.Zero;
    }

    /// <summary>Asks the window from outside, as a screen reader does: on a thread of its own, through Windows, while the window lives on.</summary>
    internal static Task<T> FromOutside<T>(Func<T> ask)
    {
        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        new Thread(() =>
        {
            try
            {
                if (!SetThreadDesktop(_desktop)) throw new System.ComponentModel.Win32Exception();
                answer.SetResult(ask());
            }
            catch (Exception ex)
            {
                answer.SetException(ex);
            }
        }) { IsBackground = true, Name = "screen reader" }.Start();
        return answer.Task;
    }

    /// <summary>The same for one control in a window of its own, with the app's styles.</summary>
    internal void Run(Func<FrameworkElement> content, Func<Task> test)
    {
        var (dispatcher, app) = _started.Task.GetAwaiter().GetResult();
        dispatcher.InvokeAsync(async () =>
        {
            var window = new Window { Content = content(), Width = 900, Height = 600 };
            app.MainWindow = window;
            try
            {
                window.Show();
                await Settle();
                await test();
            }
            finally
            {
                window.Close();
                app.MainWindow = null;
            }
        }).Task.Unwrap().WaitAsync(TimeSpan.FromSeconds(60)).GetAwaiter().GetResult();
    }

    /// <summary>Waits until the window has nothing left to do.</summary>
    internal static async Task Settle() => await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.SystemIdle);

    /// <summary>
    /// After the window's width or its panes changed: the navigation slides for a moment, and what stands beside it changes its
    /// width with every step. Ends once the width was the same for a fifth of a second.
    /// </summary>
    internal static async Task StandsStill(FrameworkElement element)
    {
        await Settle();
        var (width, same) = (element.ActualWidth, 0);
        for (var i = 0; same < 5; i++)
        {
            Assert.True(i < 250, $"the width of {element.GetType().Name} still changes after 10 seconds");
            await Task.Delay(40);
            await Settle();
            same = element.ActualWidth == width ? same + 1 : 0;
            width = element.ActualWidth;
        }
    }

    /// <summary>Presses a key as the keyboard does: it goes to what has the focus, through every handler on the way.</summary>
    internal static async Task Press(Key key, ModifierKeys with = ModifierKeys.None)
    {
        var window = System.Windows.Application.Current.MainWindow!;
        var states = new byte[256];
        if (with.HasFlag(ModifierKeys.Control)) states[0x11] = states[0xA2] = 0x80;
        if (with.HasFlag(ModifierKeys.Shift)) states[0x10] = states[0xA0] = 0x80;
        SetKeyboardState(states);
        try
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            SendMessage(handle, KeyDown, KeyInterop.VirtualKeyFromKey(key), 1);
            // The space bar presses a button or a switch when it is let go.
            if (key == Key.Space) SendMessage(handle, KeyUp, KeyInterop.VirtualKeyFromKey(key), unchecked((int)0xC0000001));
        }
        finally
        {
            SetKeyboardState(new byte[256]);
        }
        await Settle();
    }

    /// <summary>Types a text into what has the focus.</summary>
    internal static async Task Type(string text)
    {
        var window = new System.Windows.Interop.WindowInteropHelper(System.Windows.Application.Current.MainWindow!).Handle;
        foreach (var letter in text) SendMessage(window, Character, letter, 1);
        await Settle();
    }

    /// <summary>Waits until <paramref name="condition"/> holds and the window has settled.</summary>
    internal static async Task Until(Func<bool> condition, string what)
    {
        await SingleThread.Until(condition, what);
        await Settle();
    }

    public void Dispose()
    {
        if (_started.Task.IsCompletedSuccessfully)
        {
            var (dispatcher, app) = _started.Task.Result;
            dispatcher.Invoke(() => app.Shutdown());
        }
        _thread.Join(TimeSpan.FromSeconds(10));
    }

    private const uint GenericAll = 0x10000000;
    private const int KeyDown = 0x0100, KeyUp = 0x0101, Character = 0x0102;

    [DllImport("user32.dll", EntryPoint = "CreateDesktopW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetThreadDesktop(IntPtr desktop);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetKeyboardState(byte[] states);

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr window, int message, nint key, nint details);
}

/// <summary>The tests on <see cref="RealWindow"/>: alone, like those of <see cref="ChangeGateCollection"/>.</summary>
[CollectionDefinition(nameof(RealWindowCollection), DisableParallelization = true)]
public sealed class RealWindowCollection : ICollectionFixture<RealWindow>;

/// <summary>Every other collection first, in the order xunit has without this (its default is a new one each run), then the real window.</summary>
public sealed class RealWindowsLast : ITestCollectionOrderer
{
    public IEnumerable<ITestCollection> OrderTestCollections(IEnumerable<ITestCollection> collections) =>
        collections.OrderBy(c => c.DisplayName == nameof(RealWindowCollection)).ThenBy(c => c.UniqueID);
}
