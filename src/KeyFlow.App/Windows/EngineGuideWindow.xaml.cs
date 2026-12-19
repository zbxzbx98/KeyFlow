using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KeyFlow.App.Services;
using KeyFlow.App.ViewModels;
using KeyFlow.Core.Input;
using Microsoft.Win32;

namespace KeyFlow.App.Windows;

public partial class EngineGuideWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly AppPaths _paths;
    private readonly string _installerPath;
    private string _feedback = "";
    private Brush _feedbackBrush = UiBrushes.TextSecondary;

    public EngineGuideWindow(MainViewModel viewModel, AppPaths paths)
    {
        InitializeComponent();
        _vm = viewModel;
        _paths = paths;
        _installerPath = Path.Combine(paths.EngineDriverDirectory, "install-interception.exe");
        InstallButton.IsEnabled = File.Exists(_installerPath);
        if (!File.Exists(_installerPath))
            SetFeedback("未找到随附的 Driver\\install-interception.exe。请先完整解压发布目录，再重新打开本窗口。", UiBrushes.Danger);
        UpdateUi();
    }

    private void UpdateUi()
    {
        var kind = _vm.SelectedEngineKind;
        var probe = _vm.CurrentEngineProbe;
        CurrentEngineText.Text = kind == InputBackendKind.SendInput ? "标准 · SendInput 扫描码" : "增强 · Interception 驱动";
        if (kind == InputBackendKind.SendInput)
        {
            StatusText.Text = _vm.IsAdmin ? "已就绪 · 管理员权限" : "已就绪 · 标准权限";
            StatusText.Foreground = _vm.IsAdmin ? UiBrushes.Success : UiBrushes.Warning;
            StatusDot.Fill = StatusText.Foreground;
            StatusDetailText.Text = _vm.EngineStatusDetail;
        }
        else
        {
            StatusText.Text = probe.StatusText;
            StatusText.Foreground = probe.Available ? UiBrushes.Success : UiBrushes.Warning;
            StatusDot.Fill = StatusText.Foreground;
            StatusDetailText.Text = probe.Detail;
        }

        bool admin = _vm.IsAdmin;
        AdminDot.Fill = admin ? UiBrushes.Success : UiBrushes.Warning;
        AdminText.Foreground = admin ? UiBrushes.Success : UiBrushes.Warning;
        AdminText.Text = admin
            ? "KeyFlow 当前以管理员身份运行。"
            : "KeyFlow 当前为标准用户权限；安装驱动或向管理员游戏发送标准输入需要提升权限。";
        RestartAdminButton.Visibility = admin ? Visibility.Collapsed : Visibility.Visible;
        FeedbackText.Text = _feedback;
        FeedbackText.Foreground = _feedbackBrush;
    }

    private void SetFeedback(string text, Brush brush)
    {
        _feedback = text;
        _feedbackBrush = brush;
        if (FeedbackText is not null)
        {
            FeedbackText.Text = text;
            FeedbackText.Foreground = brush;
        }
    }

    private void RecheckButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.RefreshEngineStatus();
        var probe = _vm.CurrentEngineProbe;
        if (_vm.SelectedEngineKind == InputBackendKind.Interception)
        {
            if (probe.Available)
                SetFeedback("检测成功：Interception 驱动正在运行，增强通道可以使用。", UiBrushes.Success);
            else
                SetFeedback("仍未检测到 Interception 驱动。" + probe.Detail, UiBrushes.Warning);
        }
        else
        {
            SetFeedback("已重新检测标准通道。若要使用 Interception，请先在左侧把输入引擎切换到增强模式，再安装并重启。", UiBrushes.TextSecondary);
        }
        UpdateUi();
    }

    private void InstallButton_Click(object sender, RoutedEventArgs e)
    {
        if (!File.Exists(_installerPath))
        {
            SetFeedback("未找到官方安装程序：" + _installerPath, UiBrushes.Danger);
            return;
        }
        bool go = MessageDialog.Show(this, "安装 Interception 驱动",
            "接下来会启动随附的官方安装程序，并请求管理员权限（UAC）。\n\n" +
            "确认后安装程序会安装键盘/鼠标过滤驱动；安装成功后必须重启 Windows 才能生效。\n\n" +
            "安装前建议关闭正在玩的对局，重启后再回来切换引擎。",
            "继续安装", "取消");
        if (!go) return;

        try
        {
            var start = new ProcessStartInfo
            {
                FileName = _installerPath,
                Arguments = "/install",
                WorkingDirectory = _paths.EngineDriverDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(start);
            SetFeedback("已请求管理员权限启动安装程序。请在安装窗口完成安装；看到成功后重启 Windows，再回到 KeyFlow 点「重新检测」。", UiBrushes.Warning);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            SetFeedback("已取消管理员授权，未进行安装。", UiBrushes.TextSecondary);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            SetFeedback("启动安装程序失败：" + ex.Message, UiBrushes.Danger);
        }
    }

    private void CopyInstallButton_Click(object sender, RoutedEventArgs e) => CopyCommand("/install");
    private void CopyUninstallButton_Click(object sender, RoutedEventArgs e) => CopyCommand("/uninstall");

    private void CopyCommand(string argument)
    {
        string command = $"\"{_installerPath}\" {argument}";
        try
        {
            Clipboard.SetText(command);
            SetFeedback("命令已复制。请在「以管理员身份运行」的命令提示符中粘贴执行；完成后重启 Windows。" + Environment.NewLine + command, UiBrushes.TextSecondary);
        }
        catch (Exception ex)
        {
            SetFeedback("无法写入剪贴板：" + ex.Message, UiBrushes.Danger);
        }
    }

    private void RestartAdminButton_Click(object sender, RoutedEventArgs e)
    {
        if (AdminHelper.TryRestartElevated(_paths.DataDirectory, out string error))
            return;
        if (!string.IsNullOrEmpty(error) && error != "已取消管理员授权。")
            SetFeedback(error, UiBrushes.Danger);
    }

    private void Hyperlink_RequestNavigate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetFeedback("无法打开浏览器：" + ex.Message, UiBrushes.Danger);
        }
        e.Handled = true;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void TitleArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch (InvalidOperationException) { }
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
    }
}
