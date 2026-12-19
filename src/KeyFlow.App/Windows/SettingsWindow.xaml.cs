using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using KeyFlow.App.Services;
using KeyFlow.App.ViewModels;

namespace KeyFlow.App.Windows;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _working;
    private readonly bool _isAdmin;
    private readonly string _dataDirectory;

    public SettingsWindow(AppSettings current, bool isAdmin, string dataDirectory)
    {
        InitializeComponent();
        _working = current.Clone();
        _isAdmin = isAdmin;
        _dataDirectory = dataDirectory;

        StartHotkeyBox.ItemsSource = HotkeyCatalog.Allowed;
        StopHotkeyBox.ItemsSource = HotkeyCatalog.Allowed;
        StartHotkeyBox.SelectedItem = _working.StartHotkey;
        StopHotkeyBox.SelectedItem = _working.StopHotkey;
        StartDelayBox.Value = _working.UiStartDelayMs;

        if (_isAdmin)
        {
            AdminDot.Fill = UiBrushes.Success;
            AdminTitle.Text = "当前以管理员身份运行";
            AdminTitle.Foreground = UiBrushes.Success;
            AdminDescription.Text = "管理员权限可以匹配以管理员身份运行的游戏，标准 SendInput 与 Interception 都可正常使用。";
            RestartAdminButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            AdminDot.Fill = UiBrushes.Warning;
            AdminTitle.Text = "当前为标准用户权限";
            AdminTitle.Foreground = UiBrushes.Warning;
            AdminDescription.Text = "若目标游戏以管理员身份运行，Windows 会拦截标准 SendInput。可以重启为管理员，或使用 Interception 驱动级通道。";
        }
    }

    public void WriteBackTo(AppSettings target)
    {
        target.StartHotkey = _working.StartHotkey;
        target.StopHotkey = _working.StopHotkey;
        target.UiStartDelayMs = _working.UiStartDelayMs;
        target.Normalize();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        string start = StartHotkeyBox.SelectedItem as string ?? "";
        string stop = StopHotkeyBox.SelectedItem as string ?? "";
        if (!HotkeyCatalog.IsAllowed(start) || !HotkeyCatalog.IsAllowed(stop))
        {
            MessageDialog.Show(this, "热键无效", "请从列表中选择 F1–F12 作为热键。", "知道了");
            return;
        }
        if (start == stop)
        {
            MessageDialog.Show(this, "热键冲突", "开始热键和停止热键不能相同，请为它们选择不同的功能键。", "知道了");
            return;
        }
        _working.StartHotkey = start;
        _working.StopHotkey = stop;
        _working.UiStartDelayMs = Math.Clamp(StartDelayBox.Value, 0, 10_000);
        DialogResult = true;
        Close();
    }

    private void ResetDefaultsButton_Click(object sender, RoutedEventArgs e)
    {
        StartHotkeyBox.SelectedItem = "F8";
        StopHotkeyBox.SelectedItem = "F9";
        StartDelayBox.Value = 1500;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void RestartAdminButton_Click(object sender, RoutedEventArgs e)
    {
        if (AdminHelper.TryRestartElevated(_dataDirectory, out string error))
            return;
        if (!string.IsNullOrEmpty(error) && error != "已取消管理员授权。")
            MessageDialog.Show(this, "无法以管理员身份重启", error, "知道了");
    }

    private void TitleArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch (InvalidOperationException) { }
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }
}
