using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KeyFlow.App.Services;
using KeyFlow.App.ViewModels;
using KeyFlow.App.Windows;
using KeyFlow.Core;
using KeyFlow.Core.Models;
using Microsoft.Win32;

namespace KeyFlow.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly AppPaths _paths;
    private readonly DispatcherTimer _cursorTimer;
    private readonly DispatcherTimer _keyCaptureTimer;
    private readonly KeyCaptureService _keyCapture;
    private HwndSource? _hwndSource;
    private StepItemViewModel? _captureStep;
    private bool _allowClose;
    private bool _closingInProgress;

    public MainWindow(MainViewModel viewModel, AppPaths paths)
    {
        InitializeComponent();
        _vm = viewModel;
        _paths = paths;
        DataContext = viewModel;

        try
        {
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Assets/KeyFlow.ico"));
        }
        catch { /* icon is cosmetic */ }

        _vm.Hotkeys.HotkeyPressed += OnHotkeyPressed;
        _vm.StepFocusRequested += OnStepFocusRequested;

        _keyCapture = new KeyCaptureService();
        _keyCapture.LiveTextChanged += OnKeyCaptureLiveText;
        _keyCapture.Completed += OnKeyCaptureCompleted;
        _keyCapture.Cancelled += OnKeyCaptureCancelled;
        _keyCaptureTimer = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher)
        {
            Interval = TimeSpan.FromSeconds(12)
        };
        _keyCaptureTimer.Tick += (_, _) => _keyCapture.Cancel("读取超时，已取消按键读取");
        Deactivated += (_, _) =>
        {
            if (_keyCapture.IsCapturing)
                _keyCapture.Cancel("窗口失去焦点，已取消按键读取");
        };

        // Keep the window inside the working area on smaller or scaled displays.
        Rect workArea = SystemParameters.WorkArea;
        Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 40));
        Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 40));

        _cursorTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _cursorTimer.Tick += (_, _) => UpdateCursorPosition();
        Loaded += (_, _) => _cursorTimer.Start();
    }

    private void OnHotkeyPressed(bool start)
    {
        if (_keyCapture.IsCapturing) return;
        Dispatcher.BeginInvoke(new Action(async () =>
        {
            if (start) await StartAutomationAsync(fromHotkey: true);
            else await StopAutomationAsync();
        }));
    }

    private void OnStepFocusRequested(StepItemViewModel step)
    {
        if (step is null) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_vm.SelectedScript?.Steps.Contains(step) == true)
                StepsList.ScrollIntoView(step);
        }), DispatcherPriority.Loaded);
    }

    private void UpdateCursorPosition()
    {
        if (NativeHelpers.TryGetCursorPosition(out int x, out int y))
            _vm.CursorText = $"光标 {x}, {y}";
    }

    // ---------- Window chrome ----------

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        NativeHelpers.EnableRoundedCorners(handle);
        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
        RegisterHotkeys();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == 0x0024) // WM_GETMINMAXINFO
            NativeHelpers.ClampMaximizedToWorkArea(hwnd, lParam);
        return _vm.Hotkeys.WndProc(hwnd, msg, wParam, lParam, ref handled);
    }

    private string RegisterHotkeys()
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        string warning = _vm.Hotkeys.Register(handle,
            HotkeyCatalog.ToVirtualKey(_vm.Settings.StartHotkey),
            HotkeyCatalog.ToVirtualKey(_vm.Settings.StopHotkey));
        if (!string.IsNullOrEmpty(warning))
            _vm.Log.Warn(warning);
        return warning;
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_StateChanged(object? sender, EventArgs e)
    {
        bool maximized = WindowState == WindowState.Maximized;
        if (MaximizeIcon is not null)
            MaximizeIcon.Visibility = maximized ? Visibility.Collapsed : Visibility.Visible;
        if (RestoreIcon is not null)
            RestoreIcon.Visibility = maximized ? Visibility.Visible : Visibility.Collapsed;
        if (WindowFrame is not null)
            WindowFrame.Margin = new Thickness(0);
        if (Chrome is not null)
            Chrome.CornerRadius = maximized ? new CornerRadius(0) : new CornerRadius(12);
    }

    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
        {
            _vm.FinalizeBeforeClose();
            return;
        }
        if (!_vm.IsBusy)
        {
            _vm.FinalizeBeforeClose();
            return;
        }

        e.Cancel = true;
        if (_closingInProgress) return;
        _closingInProgress = true;
        _cursorTimer.Stop();
        await _vm.StopAsync();
        _allowClose = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _cursorTimer.Stop();
        _keyCaptureTimer.Stop();
        _keyCapture.Dispose();
        _vm.Hotkeys.Suspended = false;
        _vm.Hotkeys.HotkeyPressed -= OnHotkeyPressed;
        _vm.StepFocusRequested -= OnStepFocusRequested;
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }
        _vm.Hotkeys.Unregister();
        base.OnClosed(e);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool inTextInput = Keyboard.FocusedElement is TextBox or PasswordBox;
        if (e.Key == Key.S && Keyboard.Modifiers == ModifierKeys.Control)
        {
            _vm.SaveNow();
            e.Handled = true;
            return;
        }
        if (inTextInput) return;

        if (e.Key == Key.Delete && _vm.IsEditingEnabled && _vm.SelectedStep is not null)
        {
            _vm.DeleteSelectedStep();
            e.Handled = true;
        }
        else if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control && _vm.IsEditingEnabled && _vm.SelectedStep is not null)
        {
            _vm.DuplicateSelectedStep();
            e.Handled = true;
        }
        else if (e.Key == Key.Up && Keyboard.Modifiers == ModifierKeys.Alt && _vm.IsEditingEnabled && _vm.SelectedStep is not null)
        {
            _vm.MoveSelectedStep(-1);
            e.Handled = true;
        }
        else if (e.Key == Key.Down && Keyboard.Modifiers == ModifierKeys.Alt && _vm.IsEditingEnabled && _vm.SelectedStep is not null)
        {
            _vm.MoveSelectedStep(+1);
            e.Handled = true;
        }
    }

    // ---------- Running ----------

    private async Task StartAutomationAsync(bool fromHotkey)
    {
        if (_keyCapture.IsCapturing) return;
        var outcome = await _vm.StartAsync(fromHotkey);
        switch (outcome)
        {
            case StartOutcome.ValidationFailed:
            {
                var messages = _vm.LastValidationIssues
                    .Where(i => i.Severity == ValidationSeverity.Error)
                    .Take(8)
                    .Select(i => "• " + i.Message);
                MessageDialog.Show(this, "还不能开始运行",
                    "脚本里有需要先修正的内容：\n\n" + string.Join("\n", messages),
                    "知道了");
                break;
            }
            case StartOutcome.EngineUnavailable:
                OpenEngineGuide();
                break;
            case StartOutcome.Error:
                MessageDialog.Show(this, "启动失败", _vm.LastEngineError, "知道了");
                break;
        }
    }

    private async Task StopAutomationAsync()
    {
        await _vm.StopAsync();
    }

    private async void StartButton_Click(object sender, RoutedEventArgs e) => await StartAutomationAsync(false);
    private async void StopButton_Click(object sender, RoutedEventArgs e) => await StopAutomationAsync();

    // ---------- Script library ----------

    private void NewScriptButton_Click(object sender, RoutedEventArgs e) => _vm.CreateNewScript();

    private void DeleteScriptButton_Click(object sender, RoutedEventArgs e)
    {
        var script = _vm.SelectedScript;
        if (script is null || !_vm.CanDeleteScript) return;
        bool confirmed = MessageDialog.Show(this, "删除脚本",
            $"确定删除「{script.Name}」吗？\n\n脚本文件会从数据目录移除，此操作无法撤销。",
            "删除脚本", "取消", danger: true);
        if (confirmed)
            _vm.DeleteSelectedScript();
    }

    private void ImportScriptButton_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "导入 KeyFlow 脚本",
            Filter = "KeyFlow 脚本 (*.kfscript.json;*.json)|*.kfscript.json;*.json|所有文件 (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true) return;
        var outcome = _vm.ImportScriptFile(dialog.FileName);
        if (!outcome.Success)
        {
            MessageDialog.Show(this, "导入失败", outcome.Message, "知道了");
            return;
        }
        if (outcome.Warnings.Count > 0)
        {
            string text = outcome.Message + "\n\n需要注意：\n" + string.Join("\n", outcome.Warnings.Take(8).Select(w => "• " + w));
            if (outcome.Warnings.Count > 8)
                text += $"\n… 另有 {outcome.Warnings.Count - 8} 条提示已写入运行日志。";
            MessageDialog.Show(this, "导入完成（有提示）", text, "知道了");
        }
        else
        {
            MessageDialog.Show(this, "导入完成", outcome.Message + "\n\n已添加为脚本库中的新脚本并自动选中。", "知道了");
        }
    }

    private void ExportScriptButton_Click(object sender, RoutedEventArgs e)
    {
        var script = _vm.SelectedScript;
        if (_vm.IsBusy || script is null) return;
        _vm.SaveNow();
        var dialog = new SaveFileDialog
        {
            Title = "导出当前脚本",
            Filter = "KeyFlow 脚本 (*.kfscript.json)|*.kfscript.json|JSON 文件 (*.json)|*.json",
            FileName = SafeFileName(script.Name) + ".kfscript.json",
            DefaultExt = ".kfscript.json",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != true) return;
        var result = _vm.ExportSelectedScript(dialog.FileName);
        if (result.Success)
            MessageDialog.Show(this, "导出完成", result.Message + "\n\n可以通过左侧「导入脚本」把这个文件重新导入，或发给其他 KeyFlow 用户。", "知道了");
        else
            MessageDialog.Show(this, "导出失败", result.Message, "知道了");
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var builder = new System.Text.StringBuilder();
        foreach (char c in name.Trim())
            builder.Append(invalid.Contains(c) ? '_' : c);
        string result = builder.ToString().Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(result) ? "KeyFlow脚本" : result[..Math.Min(result.Length, 48)];
    }

    // ---------- Editor commands ----------

    private void AddStepButton_Click(object sender, RoutedEventArgs e)
    {
        AddStepPopup.IsOpen = true;
    }

    private void AddStepMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is StepTypeOption option)
        {
            AddStepPopup.IsOpen = false;
            _vm.AddStep(option.Value);
        }
    }

    private void EmptyAddButton_Click(object sender, RoutedEventArgs e) => _vm.AddStep(StepType.KeyTap);
    private void UseCursorButton_Click(object sender, RoutedEventArgs e) => _vm.UseCurrentCursorForSelectedStep();
    private void MoveUpButton_Click(object sender, RoutedEventArgs e) => _vm.MoveSelectedStep(-1);
    private void MoveDownButton_Click(object sender, RoutedEventArgs e) => _vm.MoveSelectedStep(+1);
    private void DuplicateButton_Click(object sender, RoutedEventArgs e) => _vm.DuplicateSelectedStep();
    private void DeleteStepButton_Click(object sender, RoutedEventArgs e) => _vm.DeleteSelectedStep();

    // ---------- Key capture ----------

    private void CaptureKeyButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_vm.IsEditingEnabled || _vm.SelectedStep is null || !_vm.SelectedStep.IsKeyType || _keyCapture.IsCapturing) return;
        AddStepPopup.IsOpen = false;
        _captureStep = _vm.SelectedStep;
        _vm.Hotkeys.Suspended = true;
        if (!_keyCapture.Start())
        {
            _vm.Hotkeys.Suspended = false;
            _captureStep = null;
            _vm.Log.Warn("无法安装键盘读取钩子，读取当前按键失败。");
            MessageDialog.Show(this, "无法读取按键", "无法启动键盘读取。请确认没有其他程序独占拦截键盘，或直接用下拉列表选择主键并点选修饰键。", "知道了");
            return;
        }
        KeyCaptureLiveText.Text = "等待按键…";
        KeyCaptureOverlay.Visibility = Visibility.Visible;
        _keyCaptureTimer.Stop();
        _keyCaptureTimer.Start();
    }

    private void CancelKeyCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        _keyCapture.Cancel("已取消按键读取");
    }

    private void OnKeyCaptureLiveText(string text)
    {
        KeyCaptureLiveText.Text = string.IsNullOrEmpty(text) ? "等待按键…" : text;
    }

    private void OnKeyCaptureCompleted(CapturedKeyChord chord)
    {
        EndKeyCaptureUi();
        var step = _captureStep;
        _captureStep = null;
        if (step is not null && _vm.SelectedScript?.Steps.Contains(step) == true)
        {
            step.SetKeyChord(chord.MainKey, chord.Modifiers);
            _vm.Log.Info($"已读取按键：{chord.Display}");
        }
    }

    private void OnKeyCaptureCancelled(string reason)
    {
        EndKeyCaptureUi();
        _captureStep = null;
        _vm.Log.Info(reason);
    }

    private void EndKeyCaptureUi()
    {
        _keyCaptureTimer.Stop();
        _vm.Hotkeys.Suspended = false;
        KeyCaptureOverlay.Visibility = Visibility.Collapsed;
    }

    // ---------- Dialogs ----------

    private void EngineGuideButton_Click(object sender, RoutedEventArgs e) => OpenEngineGuide();

    private void OpenEngineGuide()
    {
        var window = new EngineGuideWindow(_vm, _paths) { Owner = this };
        window.ShowDialog();
        _vm.RefreshEngineStatus();
    }

    private void LogsButton_Click(object sender, RoutedEventArgs e)
    {
        new LogWindow(_vm) { Owner = this }.ShowDialog();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.IsBusy) return;
        var window = new SettingsWindow(_vm.Settings, _vm.IsAdmin, _paths.DataDirectory) { Owner = this };
        if (window.ShowDialog() == true)
        {
            window.WriteBackTo(_vm.Settings);
            string warning = RegisterHotkeys();
            _vm.ApplySettingsAfterDialog();
            if (!string.IsNullOrEmpty(warning))
                MessageDialog.Show(this, "热键注册提示",
                    warning + "\n\n可以换一组功能键，或继续使用界面上的开始/停止按钮。", "知道了");
        }
    }
}
