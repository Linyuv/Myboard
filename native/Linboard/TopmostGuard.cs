using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Linboard;

/// <summary>
/// 把窗口保持在最上层，同时不跟别的置顶浮窗抢层级。
/// 输入法候选窗、安全软件弹窗这类窗口本身也是置顶的；
/// 只要它们在我们上方可见，就停在下面等它们消失，不去硬拉。
/// 只有上方没有任何其他可见窗口时才把自己放回置顶带，避免来回闪烁。
/// </summary>
internal sealed class TopmostGuard : IDisposable
{
    private const int GwlExStyle = -20;
    private const int WsExTopmost = 0x00000008;
    private const uint GwHwndPrev = 3;
    private const int DwmwaCloaked = 14;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint SwpNoSendChanging = 0x0400;
    private const uint RepositionFlags =
        SwpNoSize | SwpNoMove | SwpNoActivate | SwpNoOwnerZOrder | SwpNoSendChanging;

    private static readonly IntPtr HwndTopmost = new(-1);

    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "Progman",
        "WorkerW"
    };

    private readonly Window _window;
    private readonly DispatcherTimer _timer;
    private IntPtr _hwnd;
    private uint _processId;
    private bool _started;
    private bool _disposed;

    public TopmostGuard(Window window)
    {
        _window = window;
        _timer = new DispatcherTimer(DispatcherPriority.Normal)
        {
            Interval = TimeSpan.FromMilliseconds(400)
        };
        _timer.Tick += (_, _) => Check();

        window.SourceInitialized += OnSourceInitialized;
        window.Activated += OnActivated;
        window.Closed += OnClosed;
    }

    /// <summary>回到置顶带最前面，用于第二个实例唤起主窗口。</summary>
    public void Raise()
    {
        if (_hwnd == IntPtr.Zero) return;
        SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, RepositionFlags);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (_started) return;
        _hwnd = new WindowInteropHelper(_window).Handle;
        if (_hwnd == IntPtr.Zero) return;
        _started = true;
        _processId = (uint)Environment.ProcessId;
        SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, RepositionFlags);
        _timer.Start();
    }

    private void OnActivated(object? sender, EventArgs e) => Check();

    private void OnClosed(object? sender, EventArgs e) => Dispose();

    private void Check()
    {
        if (_disposed || !_started || _hwnd == IntPtr.Zero) return;
        if (!_window.IsVisible || _window.WindowState == WindowState.Minimized) return;

        // 上方有别的可见窗口时不动。输入法候选窗、安全软件弹窗等
        // 置顶浮窗在上面时不会被打断，它们消失后窗口自动回到最上层。
        if (HasWindowAbove()) return;
        if (IsTopmost(_hwnd)) return;
        SetWindowPos(_hwnd, HwndTopmost, 0, 0, 0, 0, RepositionFlags);
    }

    private bool HasWindowAbove()
    {
        if (!GetWindowRect(_hwnd, out var mine)) return false;

        for (var h = GetWindow(_hwnd, GwHwndPrev); h != IntPtr.Zero; h = GetWindow(h, GwHwndPrev))
        {
            if (!IsWindowVisible(h) || IsIconic(h)) continue;
            if (IsCloaked(h)) continue;

            _ = GetWindowThreadProcessId(h, out var pid);
            if (pid == _processId) continue;
            if (IsShellWindow(h)) continue;

            if (!GetWindowRect(h, out var other)) continue;
            if (other.Right <= mine.Left || other.Left >= mine.Right ||
                other.Bottom <= mine.Top || other.Top >= mine.Bottom) continue;
            return true;
        }
        return false;
    }

    private static bool IsTopmost(IntPtr hwnd)
    {
        return (GetWindowLongPtr(hwnd, GwlExStyle).ToInt64() & WsExTopmost) != 0;
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        return DwmGetWindowAttribute(hwnd, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 &&
               cloaked != 0;
    }

    private static bool IsShellWindow(IntPtr hwnd)
    {
        var buffer = new StringBuilder(64);
        var length = GetClassName(hwnd, buffer, buffer.Capacity);
        return length > 0 && ShellClasses.Contains(buffer.ToString(0, length));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Stop();
        _window.SourceInitialized -= OnSourceInitialized;
        _window.Activated -= OnActivated;
        _window.Closed -= OnClosed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(
        IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);
}
