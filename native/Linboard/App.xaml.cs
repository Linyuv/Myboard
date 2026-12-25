using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace Linboard;

public partial class App : Application
{
    private const string MutexName = @"Local\Linboard.SingleInstance";
    private const string ShowEventName = @"Local\Linboard.Show";
    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private bool _ownsMutex;
    private bool _mainRevealed;

    public App()
    {
        DispatcherUnhandledException += (_, args) =>
            LogException("DispatcherUnhandledException", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogException("UnhandledException", args.ExceptionObject as Exception);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, MutexName, out var createdNew);
        if (!createdNew)
        {
            try
            {
                using var showEvent = EventWaitHandle.OpenExisting(ShowEventName);
                showEvent.Set();
            }
            catch
            {
                // 已存在实例但事件不可用时，直接退出即可。
            }
            Shutdown();
            return;
        }

        _ownsMutex = true;
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        var uiDispatcher = Dispatcher;

        var listener = new Thread(new ThreadStart(() =>
        {
            while (true)
            {
                try
                {
                    _showEvent.WaitOne();
                }
                catch
                {
                    break;
                }
                try
                {
                    uiDispatcher.BeginInvoke(new Action(BringMainWindowToFront));
                }
                catch
                {
                    break;
                }
            }
        }));
        listener.IsBackground = true;
        listener.Name = "LinboardSingleInstance";
        listener.Start();

        var splash = new SplashWindow();
        splash.Show();

        var main = new MainWindow { Opacity = 0 };
        MainWindow = main;
        main.ContentRendered += (_, _) => RevealMain(main, splash);
        main.Show();
        Dispatcher.BeginInvoke(
            new Action(() => RevealMain(main, splash)),
            DispatcherPriority.ApplicationIdle);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _showEvent?.Dispose();
        }
        catch
        {
            // 忽略退出清理中的异常。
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

    private void BringMainWindowToFront()
    {
        if (MainWindow is not MainWindow main) return;
        if (main.WindowState == WindowState.Minimized)
        {
            main.WindowState = WindowState.Maximized;
        }
        main.Show();
        main.Activate();
        main.Topmost = true;
        main.Topmost = false;
    }

    private void RevealMain(MainWindow main, SplashWindow splash)
    {
        if (_mainRevealed) return;
        _mainRevealed = true;
        main.Opacity = 1;
        try
        {
            if (splash.IsVisible)
            {
                splash.Close();
            }
        }
        catch
        {
            // 启动窗可能已随主窗体渲染自动关闭。
        }
        main.Activate();
    }

    private static void LogException(string source, Exception? exception)
    {
        try
        {
            var path = Environment.GetEnvironmentVariable("LINBOARD_ERROR_LOG");
            if (string.IsNullOrWhiteSpace(path))
            {
                path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Linboard",
                    "last-error.log");
            }
            var folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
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
}
