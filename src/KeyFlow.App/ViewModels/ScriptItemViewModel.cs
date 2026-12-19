using System.Collections.ObjectModel;
using System.IO;
using KeyFlow.Core;
using KeyFlow.Core.Models;

namespace KeyFlow.App.ViewModels;

public sealed class ScriptItemViewModel : ObservableObject
{
    private readonly ScriptDocument _document;
    private readonly Action _changed;

    public ScriptItemViewModel(string filePath, ScriptDocument document, Action changed)
    {
        FilePath = filePath;
        _document = document;
        _changed = changed;
        Steps = new ObservableCollection<StepItemViewModel>(
            document.Steps.Select(s => new StepItemViewModel(s, OnStepEdited)));
        Reindex();
    }

    public string FilePath { get; }
    public string FileName => Path.GetFileName(FilePath);
    public ScriptDocument Document => _document;
    public ObservableCollection<StepItemViewModel> Steps { get; }
    public bool IsBuiltIn => KeyFlow.Core.BuiltInScripts.OrderedFileNames.Contains(FileName, StringComparer.OrdinalIgnoreCase);

    public string Name
    {
        get => _document.Name;
        set
        {
            value ??= "";
            if (_document.Name == value) return;
            _document.Name = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SidebarMeta));
            _changed();
        }
    }

    public int LoopCount
    {
        get => _document.LoopCount;
        set
        {
            int clamped = Math.Clamp(value, 0, 1_000_000_000);
            if (_document.LoopCount == clamped) return;
            _document.LoopCount = clamped;
            OnPropertyChanged();
            OnLoopMetaChanged();
            _changed();
        }
    }

    public int LoopIntervalMs
    {
        get => _document.LoopIntervalMs;
        set
        {
            int clamped = Math.Clamp(value, 0, ScriptValidator.MaxDelayMs);
            if (_document.LoopIntervalMs == clamped) return;
            _document.LoopIntervalMs = clamped;
            OnPropertyChanged();
            _changed();
        }
    }

    public string HeaderMeta
    {
        get
        {
            string loop = LoopCount == 0 ? "无限循环" : $"循环 {LoopCount} 次";
            string interval = LoopIntervalMs > 0 ? $" · 轮间 {LoopIntervalMs} ms" : "";
            return $"{Steps.Count} 个动作 · {loop}{interval} · 单轮约 {UiText.FormatDuration(EstimateSingleLoopMs())}";
        }
    }

    public string SidebarMeta => $"{Steps.Count} 个动作 · {(LoopCount == 0 ? "∞ 无限循环" : $"循环 {LoopCount} 次")}";

    public int EstimateSingleLoopMs() => Steps.Sum(s => UiText.EstimateStepMs(s.Model));

    public StepItemViewModel InsertStep(int index, ScriptStep step)
    {
        var vm = new StepItemViewModel(step, OnStepEdited);
        index = Math.Clamp(index, 0, Steps.Count);
        Steps.Insert(index, vm);
        Reindex();
        OnStepEdited();
        return vm;
    }

    public void RemoveStepAt(int index)
    {
        if (index < 0 || index >= Steps.Count) return;
        Steps.RemoveAt(index);
        Reindex();
        OnStepEdited();
    }

    public void MoveStep(int from, int to)
    {
        if (from < 0 || from >= Steps.Count || to < 0 || to >= Steps.Count || from == to)
            return;
        Steps.Move(from, to);
        Reindex();
        OnStepEdited();
    }

    public ScriptDocument ToModelSnapshot() => new()
    {
        FormatVersion = 1,
        Name = _document.Name,
        Description = _document.Description,
        LoopCount = _document.LoopCount,
        LoopIntervalMs = _document.LoopIntervalMs,
        Steps = Steps.Select(s => s.Model.Clone()).ToList()
    };

    private void OnStepEdited()
    {
        OnPropertyChanged(nameof(HeaderMeta));
        OnPropertyChanged(nameof(SidebarMeta));
        _changed();
    }

    private void OnLoopMetaChanged()
    {
        OnPropertyChanged(nameof(HeaderMeta));
        OnPropertyChanged(nameof(SidebarMeta));
    }

    private void Reindex()
    {
        for (int i = 0; i < Steps.Count; i++)
            Steps[i].Index = i;
    }
}
