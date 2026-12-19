using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using KeyFlow.App.Services;
using KeyFlow.App.ViewModels;

namespace KeyFlow.App.Windows;

public partial class LogWindow : Window
{
    private readonly AppLog _log;

    public LogWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _log = viewModel.Log;
        LogList.ItemsSource = _log.Entries;
        UpdateCount();
        Loaded += (_, _) =>
        {
            if (_log.Entries.Count > 0) LogList.ScrollIntoView(_log.Entries[^1]);
        };
        _log.Entries.CollectionChanged += OnEntriesChanged;
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateCount();
    }

    private void UpdateCount()
    {
        if (CountText is not null)
            CountText.Text = $"内存中最近 {_log.Entries.Count} 条 · 完整日志已写入 logs 文件夹";
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_log.ExportText());
            CopyButton.Content = "已复制";
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.6) };
                timer.Tick += (_, _) => { timer.Stop(); CopyButton.Content = "复制日志"; };
                timer.Start();
            }));
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "复制失败：" + ex.Message, "KeyFlow", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void TitleArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not System.Windows.Controls.Button)
        {
            try { DragMove(); } catch (InvalidOperationException) { }
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _log.Entries.CollectionChanged -= OnEntriesChanged;
        base.OnClosed(e);
    }
}
