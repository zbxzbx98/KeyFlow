using System.IO;
using System.Windows;
using System.Windows.Threading;
using KeyFlow.App.Services;
using KeyFlow.App.ViewModels;

namespace KeyFlow.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            TryWriteCrashLog(args.ExceptionObject?.ToString() ?? "未知异常");
        };

        string dataDirectory = ResolveDataDirectory(e.Args);
        var paths = new AppPaths(dataDirectory);
        try
        {
            paths.EnsureDirectories();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法创建数据目录：\n{dataDirectory}\n\n{ex.Message}\n\n请检查目录权限，或使用 --data-dir 指定工作区内的可写目录。",
                "KeyFlow 启动失败", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var viewModel = new MainViewModel(paths);
        var window = new MainWindow(viewModel, paths);
        MainWindow = window;
        window.Show();
    }

    private static string ResolveDataDirectory(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--data-dir", StringComparison.OrdinalIgnoreCase))
            {
                string candidate = Path.GetFullPath(args[i + 1]);
                return candidate;
            }
        }
        return Path.Combine(AppContext.BaseDirectory, "data");
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        TryWriteCrashLog(e.Exception.ToString());
        MessageBox.Show($"KeyFlow 遇到未处理的错误：\n{e.Exception.Message}\n\n错误已写入数据目录的 logs 文件夹。",
            "KeyFlow 错误", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private static void TryWriteCrashLog(string text)
    {
        try
        {
            string logDir = Path.Combine(AppContext.BaseDirectory, "data", "logs");
            Directory.CreateDirectory(logDir);
            File.AppendAllText(Path.Combine(logDir, "crash.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}{Environment.NewLine}");
        }
        catch { /* logging must never crash the app */ }
    }
}
