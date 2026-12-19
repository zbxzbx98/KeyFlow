using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace KeyFlow.App.Services;

public sealed class LogEntry
{
    public string Time { get; init; } = "";
    public string Level { get; init; } = "信息";
    public string Message { get; init; } = "";

    public Brush LevelBrush => Level switch
    {
        "成功" => Freeze("#44D7A0"),
        "警告" => Freeze("#FFC069"),
        "错误" => Freeze("#FF738B"),
        "操作" => Freeze("#76A2FF"),
        _ => Freeze("#A8B5CB")
    };

    private static readonly Dictionary<string, SolidColorBrush> Cache = new();
    private static Brush Freeze(string color)
    {
        if (!Cache.TryGetValue(color, out var brush))
        {
            brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            Cache[color] = brush;
        }
        return brush;
    }
}

public sealed class AppLog
{
    private const int MaxInMemory = 400;
    private readonly Dispatcher _dispatcher;
    private readonly string _logDirectory;
    private readonly object _fileLock = new();

    public ObservableCollection<LogEntry> Entries { get; } = new();

    public AppLog(Dispatcher dispatcher, string logDirectory)
    {
        _dispatcher = dispatcher;
        _logDirectory = logDirectory;
    }

    public void Info(string message) => Write("信息", message);
    public void Success(string message) => Write("成功", message);
    public void Warn(string message) => Write("警告", message);
    public void Error(string message) => Write("错误", message);

    private void Write(string level, string message)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.BeginInvoke(new Action(() => Write(level, message)));
            return;
        }
        var entry = new LogEntry { Time = DateTime.Now.ToString("HH:mm:ss"), Level = level, Message = message };
        Entries.Add(entry);
        while (Entries.Count > MaxInMemory)
            Entries.RemoveAt(0);
        try
        {
            Directory.CreateDirectory(_logDirectory);
            string file = Path.Combine(_logDirectory, $"keyflow-{DateTime.Now:yyyyMMdd}.log");
            string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}{Environment.NewLine}";
            lock (_fileLock)
                File.AppendAllText(file, line, new UTF8Encoding(false));
        }
        catch
        {
            // Log persistence is best effort; the in-memory log remains available.
        }
    }

    public string ExportText()
    {
        var sb = new StringBuilder();
        foreach (var entry in Entries)
            sb.AppendLine($"[{entry.Time}] [{entry.Level}] {entry.Message}");
        return sb.ToString();
    }
}
