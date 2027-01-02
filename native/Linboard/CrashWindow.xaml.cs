using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Linboard;

public partial class CrashWindow : Window
{
    private readonly string _details;

    public CrashWindow(Exception? exception, string source)
    {
        InitializeComponent();
        var version = typeof(MainWindow).Assembly.GetName().Version;
        _details =
            $"来源：{source}\n" +
            $"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n" +
            $"版本：{version?.Major}.{version?.Minor}.{version?.Build}\n" +
            $"日志：{App.ErrorLogPath}\n\n" +
            (exception?.ToString() ?? "未知错误");
        DetailsBox.Text = _details;
        LogPathText.Text = "日志：" + App.ErrorLogPath;
    }

    private void CopyBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_details);
            CopyBtn.Content = "已复制";
        }
        catch
        {
            CopyBtn.Content = "复制失败";
        }
    }

    private void OpenLogBtn_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = App.ErrorLogPath;
            if (File.Exists(path))
            {
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            else
            {
                MessageBox.Show(
                    this,
                    "还没有生成日志文件。",
                    "望月白板",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch
        {
            MessageBox.Show(
                this,
                "无法打开日志文件，请手动查看：" + App.ErrorLogPath,
                "望月白板",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
