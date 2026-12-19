using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using KeyFlow.App.Services;
using KeyFlow.Core;
using KeyFlow.Core.Execution;
using KeyFlow.Core.Input;
using KeyFlow.Core.Models;

namespace KeyFlow.App.ViewModels;

public enum StartOutcome
{
    Started,
    AlreadyBusy,
    NoScript,
    ValidationFailed,
    EngineUnavailable,
    Error
}

public sealed record ImportOutcome(bool Success, string Message, IReadOnlyList<string> Warnings);
public sealed record ExportOutcome(bool Success, string Message, string ExportedPath = "");

public sealed class MainViewModel : ObservableObject
{
    private readonly AppPaths _paths;
    private readonly Dispatcher _dispatcher;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _progressTimer;
    private readonly HotkeySuppression _suppression;
    private readonly bool _isAdmin;

    private ScriptItemViewModel? _selectedScript;
    private StepItemViewModel? _selectedStep;
    private bool _isBusy;
    private int _selectedEngineIndex;

    private string _statusKind = "idle";
    private string _statusText = "待机";
    private string _footerText = "";
    private string _runProgressText = "等待开始";
    private string _saveStateText = "已自动保存";
    private string _engineStatusText = "";
    private string _engineStatusDetail = "";
    private Brush _engineStatusBrush = UiBrushes.Success;
    private string _cursorText = "光标 --, --";

    private ScriptRunner? _runner;
    private CancellationTokenSource? _cts;
    private Task? _runWorkerTask;
    private Task? _runMonitorTask;
    private RunOptions _activeOptions = new();
    private RunResult? _runResult;
    private Exception? _runException;
    private int _runLoopCount;
    private int _stepCountForRun;
    private bool _stopRequested;
    private string _lastRunningScriptName = "";

    public MainViewModel(AppPaths paths)
    {
        _paths = paths;
        _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
        Repository = new ScriptRepository(paths.DataDirectory);
        Settings = SettingsStore.Load(paths.SettingsPath);
        Settings.Normalize();
        _settings = Settings;
        Log = new AppLog(_dispatcher, paths.LogsDirectory);
        _suppression = new HotkeySuppression();
        Hotkeys = new HotkeyService(_suppression);
        _isAdmin = AdminHelper.IsElevated();
        Scripts = new ObservableCollection<ScriptItemViewModel>();

        _saveTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(450)
        };
        _saveTimer.Tick += (_, _) => SaveNow();

        _progressTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        _progressTimer.Tick += (_, _) => UpdateProgress();

        _selectedEngineIndex = Settings.Engine == "interception" ? 1 : 0;
        LoadScripts();
        RefreshEngineStatus();
        SetStatus("idle", "待机");
        SetFooter(IdleHint);
        Log.Info($"KeyFlow 0.2.0 · 作者 zbxzbx98 · 启动 · 数据目录：{paths.DataDirectory} · 权限：{(_isAdmin ? "管理员" : "标准用户")}");
    }

    public AppPaths Paths => _paths;
    public ScriptRepository Repository { get; }
    public AppSettings Settings { get; }
    public AppLog Log { get; }
    public HotkeyService Hotkeys { get; }
    public ObservableCollection<ScriptItemViewModel> Scripts { get; }
    public IReadOnlyList<StepTypeOption> StepTypes => UiText.StepTypes;
    public IReadOnlyList<Choice<MouseButton>> MouseButtonChoices => UiText.MouseButtons;
    public IReadOnlyList<Choice<CoordinateMode>> MouseButtonCoordinateChoices => UiText.MouseButtonCoordinates;
    public IReadOnlyList<Choice<CoordinateMode>> MouseMoveCoordinateChoices => UiText.MouseMoveCoordinates;
    public IReadOnlyList<string> KeyNames => KeyCatalog.Names;
    public IReadOnlyList<InputBackendInfo> EngineChoices => InputBackendFactory.Infos;
    public bool IsAdmin => _isAdmin;
    public string AdminBadgeText => _isAdmin ? "管理员" : "标准权限";
    public Brush AdminBadgeBrush => _isAdmin ? UiBrushes.Success : UiBrushes.Warning;
    public string AdminBadgeBackground => _isAdmin ? "#173B34" : "#3B2F1E";

    public IReadOnlyList<ValidationIssue> LastValidationIssues { get; private set; } = Array.Empty<ValidationIssue>();
    public string LastEngineError { get; private set; } = "";

    public event Action<StepItemViewModel>? StepFocusRequested;

    public ScriptItemViewModel? SelectedScript
    {
        get => _selectedScript;
        set
        {
            if (ReferenceEquals(_selectedScript, value)) return;
            _selectedScript = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedScript));
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(CanDeleteScript));
            OnPropertyChanged(nameof(CanExportScript));
            SelectedStep = value?.Steps.FirstOrDefault();
            if (value is not null)
            {
                Settings.LastScriptFile = value.FileName;
                SaveSettingsQuietly();
            }
            if (SelectedStep is not null)
                StepFocusRequested?.Invoke(SelectedStep);
        }
    }

    public bool HasSelectedScript => SelectedScript is not null;

    public StepItemViewModel? SelectedStep
    {
        get => _selectedStep;
        set
        {
            if (ReferenceEquals(_selectedStep, value)) return;
            _selectedStep = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedStep));
            RefreshMoveCapabilities();
        }
    }

    public bool HasSelectedStep => SelectedStep is not null;
    public bool IsBusy => _isBusy;
    public bool IsEditingEnabled => !_isBusy;
    public bool CanStart => !_isBusy && SelectedScript is not null;
    public bool CanStop => _isBusy;
    public bool CanDeleteScript => !_isBusy && SelectedScript is not null && Scripts.Count > 1;
    public bool CanExportScript => !_isBusy && SelectedScript is not null;
    public bool CanMoveUp => SelectedStep is not null && SelectedScript is not null && SelectedScript.Steps.IndexOf(SelectedStep) > 0;
    public bool CanMoveDown => SelectedStep is not null && SelectedScript is not null && SelectedScript.Steps.IndexOf(SelectedStep) is int i && i >= 0 && i < SelectedScript.Steps.Count - 1;

    public string StatusKind => _statusKind;
    public string StatusText => _statusText;
    public Brush StatusBackground => _statusKind switch
    {
        "starting" or "stopping" => UiBrushes.Frozen("#382D1B"),
        "running" => UiBrushes.Frozen("#123D33"),
        "success" => UiBrushes.Frozen("#15344C"),
        "cancelled" => UiBrushes.Frozen("#2A2541"),
        "error" => UiBrushes.Frozen("#40202C"),
        _ => UiBrushes.Frozen("#1A2333")
    };
    public Brush StatusForeground => _statusKind switch
    {
        "starting" or "stopping" => UiBrushes.Warning,
        "running" => UiBrushes.Success,
        "success" => UiBrushes.Frozen("#74CCFF"),
        "cancelled" => UiBrushes.Frozen("#C8BBFF"),
        "error" => UiBrushes.Danger,
        _ => UiBrushes.Muted
    };

    public string FooterText => _footerText;
    public string RunProgressText => _runProgressText;
    public string SaveStateText => _saveStateText;
    public string CursorText { get => _cursorText; set => SetProperty(ref _cursorText, value); }

    public string StartButtonText => $"开始  {Settings.StartHotkey}";
    public string StopButtonText => $"停止  {Settings.StopHotkey}";
    public string HotkeyHint => $"全局热键：{Settings.StartHotkey} 开始 · {Settings.StopHotkey} 紧急停止";
    public string IdleHint => $"就绪 · 按 {Settings.StartHotkey} 开始，{Settings.StopHotkey} 随时停止并释放按键";

    public string EngineStatusText { get => _engineStatusText; private set => SetProperty(ref _engineStatusText, value); }
    public string EngineStatusDetail { get => _engineStatusDetail; private set => SetProperty(ref _engineStatusDetail, value); }
    public Brush EngineStatusBrush { get => _engineStatusBrush; private set => SetProperty(ref _engineStatusBrush, value); }

    public int SelectedEngineIndex
    {
        get => _selectedEngineIndex;
        set
        {
            if (value < 0 || value >= EngineChoices.Count || value == _selectedEngineIndex) return;
            _selectedEngineIndex = value;
            _settings.Engine = value == 1 ? "interception" : "sendInput";
            OnPropertyChanged();
            RefreshEngineStatus();
            SaveSettingsQuietly();
            Log.Info($"输入引擎切换为：{EngineChoices[value].DisplayName}");
        }
    }

    public InputBackendKind SelectedEngineKind =>
        _selectedEngineIndex == 1 ? InputBackendKind.Interception : InputBackendKind.SendInput;

    public InputEngineProbe CurrentEngineProbe { get; private set; } =
        InputBackendFactory.Probe(InputBackendKind.SendInput);

    public void RefreshEngineStatus()
    {
        var kind = SelectedEngineKind;
        var probe = InputBackendFactory.Probe(kind);
        CurrentEngineProbe = probe;
        if (kind == InputBackendKind.SendInput)
        {
            EngineStatusText = _isAdmin ? "已就绪 · 管理员权限" : "已就绪 · 标准权限";
            EngineStatusBrush = _isAdmin ? UiBrushes.Success : UiBrushes.Warning;
            EngineStatusDetail = _isAdmin
                ? "标准 SendInput 扫描码通道可用，当前为管理员权限。"
                : "标准通道可用；但目标游戏以管理员身份运行时会拦截本程序的输入。请点击下方「引擎配置」以管理员身份重启，或改用 Interception 驱动。";
        }
        else
        {
            EngineStatusText = probe.StatusText;
            EngineStatusBrush = probe.Available ? UiBrushes.Success : UiBrushes.Warning;
            EngineStatusDetail = probe.Detail;
        }
    }

    public void ApplySettingsAfterDialog()
    {
        OnPropertyChanged(nameof(StartButtonText));
        OnPropertyChanged(nameof(StopButtonText));
        OnPropertyChanged(nameof(HotkeyHint));
        if (!_isBusy) SetFooter(IdleHint);
        RefreshEngineStatus();
        SaveSettingsQuietly();
        Log.Info($"设置已更新 · 开始 {Settings.StartHotkey} / 停止 {Settings.StopHotkey} · 界面启动延迟 {Settings.UiStartDelayMs} ms");
    }

    public void SaveSettingsQuietly()
    {
        try { SettingsStore.Save(_paths.SettingsPath, _settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn("保存设置失败：" + ex.Message);
        }
    }

    private void LoadScripts()
    {
        var load = Repository.EnsureAndLoad();
        foreach (string error in load.Errors)
            Log.Warn(error);
        foreach (var record in load.Records)
            Scripts.Add(new ScriptItemViewModel(record.FilePath, record.Document, ScheduleSave));

        var selected = Scripts.FirstOrDefault(s => string.Equals(s.FileName, Settings.LastScriptFile, StringComparison.OrdinalIgnoreCase))
                       ?? Scripts.FirstOrDefault();
        if (selected is null)
        {
            CreateBlankScriptAndSelect();
        }
        else
        {
            SelectedScript = selected;
        }
    }

    private void ScheduleSave()
    {
        if (SaveStateText != "正在保存…")
        {
            _saveStateText = "正在保存…";
            OnPropertyChanged(nameof(SaveStateText));
        }
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveNow()
    {
        _saveTimer.Stop();
        try
        {
            foreach (var script in Scripts)
                Repository.SaveDocument(script.FilePath, script.ToModelSnapshot());
            if (SaveStateText != "已自动保存")
            {
                _saveStateText = "已自动保存";
                OnPropertyChanged(nameof(SaveStateText));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _saveStateText = "保存失败";
            OnPropertyChanged(nameof(SaveStateText));
            Log.Error("保存脚本失败：" + ex.Message);
        }
    }

    public void CreateNewScript()
    {
        if (_isBusy) return;
        try
        {
            CreateBlankScriptAndSelect();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("新建脚本失败：" + ex.Message);
        }
    }

    private void CreateBlankScriptAndSelect()
    {
        var doc = new ScriptDocument
        {
            Name = MakeUniqueName("新脚本"),
            Description = "",
            LoopCount = 1,
            LoopIntervalMs = 0,
            Steps = { StepDefaults.Create(StepType.KeyTap) }
        };
        string path = Repository.CreateDocument(doc, "script");
        var vm = new ScriptItemViewModel(path, doc, ScheduleSave);
        Scripts.Add(vm);
        SelectedScript = vm;
        Log.Info($"已新建脚本「{vm.Name}」");
    }

    public bool DeleteSelectedScript()
    {
        if (_isBusy || SelectedScript is null || Scripts.Count <= 1) return false;
        var script = SelectedScript;
        int index = Scripts.IndexOf(script);
        try { Repository.DeleteDocument(script.FilePath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log.Error("删除脚本失败：" + ex.Message);
            return false;
        }
        Scripts.Remove(script);
        SelectedScript = Scripts[Math.Min(index, Scripts.Count - 1)];
        Log.Info($"已删除脚本「{script.Name}」");
        return true;
    }

    public ImportOutcome ImportScriptFile(string path)
    {
        if (_isBusy) return new ImportOutcome(false, "脚本运行期间不能导入，请先停止。", Array.Empty<string>());
        try
        {
            string text = TextFileReader.ReadAllText(path);
            var document = ScriptJson.Deserialize(text);
            document.Name = MakeUniqueName(document.Name);
            var issues = ScriptValidator.Validate(document);
            var warnings = new List<string>(issues.Where(i => i.Severity == ValidationSeverity.Warning).Select(i => i.Message));
            if (ScriptValidator.HasErrors(issues))
            {
                string message = string.Join("；", issues.Where(i => i.Severity == ValidationSeverity.Error).Take(4).Select(i => i.Message));
                Log.Error($"导入失败：{message}");
                return new ImportOutcome(false, "导入的脚本未通过校验：" + message, warnings);
            }

            string newPath = Repository.NewScriptPath("import");
            Repository.SaveDocument(newPath, document);
            var vm = new ScriptItemViewModel(newPath, document, ScheduleSave);
            Scripts.Add(vm);
            SelectedScript = vm;
            Log.Success($"已导入「{vm.Name}」 · {vm.Steps.Count} 个动作" + (warnings.Count > 0 ? $" · {warnings.Count} 条提示" : ""));
            foreach (string warning in warnings.Take(20))
                Log.Warn(warning);
            return new ImportOutcome(true, $"已导入「{vm.Name}」，共 {vm.Steps.Count} 个动作，循环{(vm.LoopCount == 0 ? "无限次" : $" {vm.LoopCount} 次")}。", warnings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ScriptFormatException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            Log.Error("导入失败：" + ex.Message);
            return new ImportOutcome(false, "导入失败：" + ex.Message, Array.Empty<string>());
        }
    }

    public ExportOutcome ExportSelectedScript(string destinationPath)
    {
        if (_isBusy) return new ExportOutcome(false, "脚本运行期间不能导出，请先停止。");
        var script = SelectedScript;
        if (script is null) return new ExportOutcome(false, "没有可导出的脚本。");

        SaveNow();
        var document = script.ToModelSnapshot();
        var errors = ScriptValidator.Validate(document)
            .Where(i => i.Severity == ValidationSeverity.Error).Take(4).Select(i => i.Message).ToList();
        if (errors.Count > 0)
        {
            string error = string.Join("；", errors);
            Log.Error($"导出失败：脚本校验未通过 · {error}");
            return new ExportOutcome(false, "当前脚本未通过校验：" + error);
        }

        try
        {
            string fullPath = Path.GetFullPath(destinationPath);
            var occupied = Scripts.FirstOrDefault(s => !ReferenceEquals(s, script) &&
                string.Equals(Path.GetFullPath(s.FilePath), fullPath, StringComparison.OrdinalIgnoreCase));
            if (occupied is not null)
                return new ExportOutcome(false, $"目标文件正被脚本「{occupied.Name}」使用，请换一个文件名或目录。");
            string? directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            string tempPath = fullPath + ".exporting-" + Guid.NewGuid().ToString("N")[..8];
            try
            {
                File.WriteAllText(tempPath, ScriptJson.Serialize(document) + Environment.NewLine, new UTF8Encoding(false));
                File.Move(tempPath, fullPath, true);
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try { File.Delete(tempPath); } catch { /* best effort */ }
                }
            }
            Log.Success($"已导出脚本「{document.Name}」→ {fullPath}");
            return new ExportOutcome(true, $"已导出「{document.Name}」到：\n{fullPath}", fullPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            Log.Error("导出失败：" + ex.Message);
            return new ExportOutcome(false, "导出失败：" + ex.Message);
        }
    }

    private string MakeUniqueName(string? requested)
    {
        string baseName = string.IsNullOrWhiteSpace(requested) ? "导入的脚本" : requested.Trim();
        baseName = baseName.Length > 54 ? baseName[..54] : baseName;
        var existing = new HashSet<string>(Scripts.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        if (!existing.Contains(baseName)) return baseName;
        for (int i = 2; i < 1000; i++)
        {
            string suffix = $" ({i})";
            int maxBase = 60 - suffix.Length;
            string candidate = (baseName.Length > maxBase ? baseName[..maxBase] : baseName) + suffix;
            if (!existing.Contains(candidate)) return candidate;
        }
        return baseName[..Math.Min(baseName.Length, 30)] + " " + Guid.NewGuid().ToString("N")[..6];
    }

    public StepItemViewModel? AddStep(StepType type)
    {
        if (!IsEditingEnabled || SelectedScript is null) return null;
        // Insert right after the selected action so a sequence can be built top-to-bottom.
        // With no selected action (empty script) append at the end, which is index 0.
        int selectedIndex = SelectedStep is null ? -1 : SelectedScript.Steps.IndexOf(SelectedStep);
        int insertIndex = selectedIndex >= 0 ? selectedIndex + 1 : SelectedScript.Steps.Count;
        var step = SelectedScript.InsertStep(insertIndex, StepDefaults.Create(type));
        SelectedStep = step;
        StepFocusRequested?.Invoke(step);
        return step;
    }

    public void DuplicateSelectedStep()
    {
        if (!IsEditingEnabled || SelectedScript is null || SelectedStep is null) return;
        int index = SelectedScript.Steps.IndexOf(SelectedStep);
        var copy = SelectedScript.InsertStep(index + 1, SelectedStep.Model.Clone());
        SelectedStep = copy;
        StepFocusRequested?.Invoke(copy);
    }

    public void DeleteSelectedStep()
    {
        if (!IsEditingEnabled || SelectedScript is null || SelectedStep is null) return;
        int index = SelectedScript.Steps.IndexOf(SelectedStep);
        SelectedScript.RemoveStepAt(index);
        if (SelectedScript.Steps.Count == 0)
        {
            SelectedStep = null;
        }
        else
        {
            var next = SelectedScript.Steps[Math.Min(index, SelectedScript.Steps.Count - 1)];
            SelectedStep = next;
            StepFocusRequested?.Invoke(next);
        }
    }

    public void MoveSelectedStep(int delta)
    {
        if (!IsEditingEnabled || SelectedScript is null || SelectedStep is null) return;
        int from = SelectedScript.Steps.IndexOf(SelectedStep);
        int to = from + delta;
        if (from < 0 || to < 0 || to >= SelectedScript.Steps.Count) return;
        var step = SelectedStep;
        SelectedScript.MoveStep(from, to);
        SelectedStep = step;
        RefreshMoveCapabilities();
        StepFocusRequested?.Invoke(step);
    }

    public void UseCurrentCursorForSelectedStep()
    {
        if (SelectedStep is null || !SelectedStep.SupportsCoordinate) return;
        if (NativeHelpers.TryGetCursorPosition(out int x, out int y))
        {
            SelectedStep.SetAbsolutePosition(x, y);
            Log.Info($"已读取当前光标位置：({x}, {y}) 并写入「{SelectedStep.Title}」");
        }
        else
        {
            Log.Warn("无法读取当前光标位置。");
        }
    }

    private void RefreshMoveCapabilities()
    {
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
    }

    public Task<StartOutcome> StartAsync(bool fromHotkey)
    {
        if (_isBusy) return Task.FromResult(StartOutcome.AlreadyBusy);
        var script = SelectedScript;
        if (script is null) return Task.FromResult(StartOutcome.NoScript);

        SaveNow();
        script = SelectedScript;
        if (script is null) return Task.FromResult(StartOutcome.NoScript);
        var document = script.ToModelSnapshot();
        var issues = ScriptValidator.Validate(document);
        LastValidationIssues = issues;

        if (ScriptValidator.HasErrors(issues))
        {
            string errorText = string.Join("；", issues.Where(i => i.Severity == ValidationSeverity.Error).Take(4).Select(i => i.Message));
            Log.Error("无法开始：脚本校验失败 · " + errorText);
            return Task.FromResult(StartOutcome.ValidationFailed);
        }

        IInputBackend backend;
        try
        {
            backend = InputBackendFactory.Create(SelectedEngineKind);
        }
        catch (InputBackendUnavailableException ex)
        {
            LastEngineError = ex.Message;
            Log.Error("无法启用 Interception 输入引擎：" + ex.Message);
            return Task.FromResult(StartOutcome.EngineUnavailable);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            LastEngineError = ex.Message;
            Log.Error("创建输入引擎失败：" + ex.Message);
            return Task.FromResult(StartOutcome.Error);
        }

        int startVk = HotkeyCatalog.ToVirtualKey(Settings.StartHotkey);
        int stopVk = HotkeyCatalog.ToVirtualKey(Settings.StopHotkey);
        var shielded = new ShieldedInputBackend(backend, _ => _suppression.SuppressBriefly(), startVk, stopVk);
        var runner = new ScriptRunner(shielded);
        var cts = new CancellationTokenSource();
        int startDelay = fromHotkey ? 0 : Math.Max(0, _settings.UiStartDelayMs);
        var options = new RunOptions { StartDelayMs = startDelay };

        _runner = runner;
        _cts = cts;
        _activeOptions = options;
        _runResult = null;
        _runException = null;
        _runLoopCount = document.LoopCount;
        _stepCountForRun = document.Steps.Count;
        _stopRequested = false;
        _lastRunningScriptName = document.Name;

        SetBusy(true);
        SetStatus("starting", "准备中");
        SetFooter(startDelay > 0
            ? $"界面启动延迟 {startDelay} ms：请切到目标窗口，按 {Settings.StopHotkey} 可取消"
            : $"正在启动 · 按 {Settings.StopHotkey} 紧急停止并释放按键");
        SetProgress(startDelay > 0 ? $"{startDelay / 1000.0:0.0} 秒后开始" : "正在启动…");
        Log.Info($"开始运行「{document.Name}」 · {EngineChoices[_selectedEngineIndex].DisplayName} · {document.Steps.Count} 个动作 · {(document.LoopCount == 0 ? "无限循环" : $"循环 {document.LoopCount} 次")}" +
                 (startDelay > 0 ? $" · 界面启动延迟 {startDelay} ms" : ""));
        _progressTimer.Start();

        Task worker = Task.Run(async () =>
        {
            try
            {
                _runResult = await runner.RunAsync(document, options, cts.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _runException = ex;
            }
            finally
            {
                backend.Dispose();
            }
        });
        _runWorkerTask = worker;
        _runMonitorTask = MonitorRunAsync(runner, cts, worker);
        return Task.FromResult(StartOutcome.Started);
    }

    private async Task MonitorRunAsync(ScriptRunner runner, CancellationTokenSource cts, Task worker)
    {
        await Task.Yield();
        try
        {
            await worker;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _runException ??= ex;
        }

        if (!ReferenceEquals(_runner, runner))
            return;

        _progressTimer.Stop();
        var result = _runResult;
        var error = _runException;
        string? cleanup = runner.CleanupError;
        string scriptName = _lastRunningScriptName;

        _runner = null;
        _runWorkerTask = null;
        _cts = null;
        _stopRequested = false;
        cts.Dispose();
        SetBusy(false);

        if (error is not null)
        {
            SetStatus("error", "运行失败");
            SetFooter("运行失败：" + error.Message);
            SetProgress("");
            Log.Error($"运行「{scriptName}」失败：{error.Message}");
        }
        else if (result is null)
        {
            SetStatus("error", "运行失败");
            SetFooter("运行意外结束，未返回结果。");
            SetProgress("");
            Log.Error($"运行「{scriptName}」意外结束。");
        }
        else if (result.WasCancelled)
        {
            SetStatus("cancelled", "已停止");
            SetFooter($"已停止：完成 {result.CompletedLoops} 轮、{result.ExecutedSteps} 个动作，用时 {UiText.FormatDuration((long)result.Elapsed.TotalMilliseconds)}。按住的键已释放。");
            SetProgress("");
            Log.Info($"已停止「{scriptName}」 · 完成 {result.CompletedLoops} 轮、{result.ExecutedSteps} 个动作 · 用时 {UiText.FormatDuration((long)result.Elapsed.TotalMilliseconds)}");
        }
        else
        {
            SetStatus("success", "已完成");
            SetFooter($"已完成 {result.CompletedLoops} 轮 · {result.ExecutedSteps} 个动作 · 用时 {UiText.FormatDuration((long)result.Elapsed.TotalMilliseconds)}");
            SetProgress("");
            Log.Success($"运行完成「{scriptName}」 · {result.CompletedLoops} 轮 · {result.ExecutedSteps} 个动作 · 用时 {UiText.FormatDuration((long)result.Elapsed.TotalMilliseconds)}");
        }

        if (cleanup is not null)
        {
            Log.Warn("释放输入时出现问题：" + cleanup);
            SetFooter(FooterText + " ⚠ 有按键释放异常");
        }
        OnPropertyChanged(nameof(CanDeleteScript));
    }

    public async Task StopAsync()
    {
        if (_cts is null || _runMonitorTask is null) return;
        if (_stopRequested)
        {
            await _runMonitorTask;
            return;
        }
        _stopRequested = true;
        SetStatus("stopping", "停止中");
        SetFooter("正在停止并释放所有按住的键…");
        SetProgress("正在停止…");
        Log.Info("收到停止请求，正在取消脚本并释放按住的键…");
        var monitor = _runMonitorTask;
        try { _cts.Cancel(); }
        catch (ObjectDisposedException) { }
        await monitor;
    }

    private void UpdateProgress()
    {
        var runner = _runner;
        if (runner is null) return;
        var phase = runner.Phase;
        if (phase == RunnerPhase.Starting)
        {
            int remaining = Math.Max(0, _activeOptions.StartDelayMs - (int)runner.Elapsed.TotalMilliseconds);
            if (remaining > 0)
            {
                SetStatus("starting", "准备中");
                SetProgress($"{remaining / 1000.0:0.0} 秒后开始");
                SetFooter($"界面启动延迟中 · 按 {Settings.StopHotkey} 取消");
            }
            else
            {
                SetStatus("running", "运行中");
            }
        }
        else if (phase == RunnerPhase.Running)
        {
            SetStatus("running", "运行中");
            long iteration = runner.CurrentIteration;
            int step = runner.CurrentStepIndex;
            string loop = _runLoopCount == 0 ? $"第 {iteration} 轮（无限）" : $"第 {iteration} / {_runLoopCount} 轮";
            string action = step >= 0 ? $"动作 {step + 1}/{_stepCountForRun}" : $"已完成 {runner.CompletedLoops} 轮";
            SetProgress($"{loop} · {action} · {runner.Elapsed.TotalSeconds:0.0}s");
            SetFooter($"运行中 · 按 {Settings.StopHotkey} 紧急停止并释放按住的键");
        }
    }

    private void SetBusy(bool value)
    {
        if (_isBusy == value) return;
        _isBusy = value;
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsEditingEnabled));
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(CanDeleteScript));
        OnPropertyChanged(nameof(CanExportScript));
        RefreshMoveCapabilities();
    }

    private void SetStatus(string kind, string text)
    {
        if (_statusKind == kind && _statusText == text) return;
        _statusKind = kind;
        _statusText = text;
        OnPropertyChanged(nameof(StatusKind));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StatusBackground));
        OnPropertyChanged(nameof(StatusForeground));
    }

    private void SetFooter(string value)
    {
        if (_footerText == value) return;
        _footerText = value;
        OnPropertyChanged(nameof(FooterText));
    }

    private void SetProgress(string value)
    {
        if (_runProgressText == value) return;
        _runProgressText = value;
        OnPropertyChanged(nameof(RunProgressText));
    }

    public void FinalizeBeforeClose()
    {
        _progressTimer.Stop();
        SaveNow();
        SaveSettingsQuietly();
    }
}
