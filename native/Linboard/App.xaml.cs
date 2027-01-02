using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Linboard;

public partial class App : Application
{
    private const string MutexName = @"Local\WangYueBoard.SingleInstance";
    private const string ShowEventName = @"Local\WangYueBoard.Show";
    private const uint MboxOk = 0x00000000;
    private const uint MboxIconError = 0x00000010;
    private const uint MboxSetForeground = 0x00010000;
    private const uint MboxTopmost = 0x00040000;

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showWait;
    private bool _ownsMutex;
    private bool _handlingFatal;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnAppDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    internal static string ErrorLogPath
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("WANGYUE_ERROR_LOG");
            if (string.IsNullOrWhiteSpace(custom))
            {
                custom = Environment.GetEnvironmentVariable("LINBOARD_ERROR_LOG");
            }
            if (!string.IsNullOrWhiteSpace(custom))
            {
                return custom;
            }
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WangYueBoard",
                "last-error.log");
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            _mutex = new Mutex(true, MutexName, out var createdNew);
            if (!createdNew)
            {
                SignalExistingInstance();
                Shutdown();
                return;
            }

            _ownsMutex = true;
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            var dispatcher = Dispatcher;
            _showWait = ThreadPool.RegisterWaitForSingleObject(
                _showEvent,
                (_, _) =>
                {
                    try
                    {
                        dispatcher.BeginInvoke(new Action(BringMainWindowToFront));
                    }
                    catch
                    {
                        // 应用退出期间忽略唤起请求。
                    }
                },
                null,
                Timeout.Infinite,
                false);

            var main = new MainWindow();
            MainWindow = main;
            main.Show();
        }
        catch (Exception ex)
        {
            LogException("程序启动", ex);
            ShowFatalDialog(ex, "程序启动");
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _showWait?.Unregister(null);
        }
        catch
        {
            // 忽略退出清理异常。
        }
        try
        {
            _showEvent?.Dispose();
        }
        catch
        {
            // 忽略退出清理异常。
        }

        if (_ownsMutex)
        {
            try
            {
                _mutex?.ReleaseMutex();
            }
            catch
            {
                // 忽略互斥量释放异常。
            }
        }
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static void SignalExistingInstance()
    {
        try
        {
            using var showEvent = EventWaitHandle.OpenExisting(ShowEventName);
            showEvent.Set();
        }
        catch
        {
            try
            {
                MessageBoxW(
                    IntPtr.Zero,
                    "望月白板已在运行，请切换到已打开的窗口。",
                    "望月白板",
                    MboxOk | MboxIconError | MboxTopmost | MboxSetForeground);
            }
            catch
            {
                // 提醒失败时直接退出即可。
            }
        }
    }

    private void BringMainWindowToFront()
    {
        if (MainWindow is MainWindow main)
        {
            main.BringToFront();
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogException("界面线程未处理异常", e.Exception);
        e.Handled = true;
        if (_handlingFatal)
        {
            Shutdown(1);
            return;
        }
        _handlingFatal = true;
        ShowFatalDialog(e.Exception, "界面线程未处理异常");
        Shutdown(1);
    }

    private void OnAppDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var exception = e.ExceptionObject as Exception;
        LogException("后台线程未处理异常", exception);
        try
        {
            var message =
                "望月白板遇到无法恢复的错误，即将退出。\n\n" +
                (exception?.Message ?? "未知错误") +
                "\n\n日志：" + ErrorLogPath;
            MessageBoxW(
                IntPtr.Zero,
                message,
                "望月白板",
                MboxOk | MboxIconError | MboxTopmost | MboxSetForeground);
        }
        catch
        {
            // 后台线程异常时无法保证弹窗可用，至少已写入日志。
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogException("任务异常", e.Exception);
        e.SetObserved();
    }

    private static void ShowFatalDialog(Exception? exception, string source)
    {
        try
        {
            var window = new CrashWindow(exception, source);
            window.ShowDialog();
        }
        catch
        {
            try
            {
                var message =
                    "望月白板遇到错误，需要退出。\n\n" +
                    (exception?.Message ?? "未知错误") +
                    "\n\n日志：" + ErrorLogPath;
                MessageBoxW(
                    IntPtr.Zero,
                    message,
                    "望月白板",
                    MboxOk | MboxIconError | MboxTopmost);
            }
            catch
            {
                // 最后兜底：不再继续弹窗，避免崩溃循环。
            }
        }
    }

    internal static void LogException(string source, Exception? exception)
    {
        try
        {
            var path = ErrorLogPath;
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }
            if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
            {
                File.Move(path, path + ".old", true);
            }
            File.AppendAllText(
                path,
                $"[{DateTimeOffset.Now:O}] {source}{Environment.NewLine}{exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
            // 错误日志写入失败不应再次触发异常。
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(
        IntPtr hWnd,
        string text,
        string caption,
        uint type);
}
