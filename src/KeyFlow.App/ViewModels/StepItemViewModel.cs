using System.Windows.Media;
using KeyFlow.Core;
using KeyFlow.Core.Models;

namespace KeyFlow.App.ViewModels;

public sealed class StepItemViewModel : ObservableObject
{
    private readonly Action _edited;
    private ScriptStep _model;
    private int _index;

    public StepItemViewModel(ScriptStep model, Action edited)
    {
        _model = model;
        _edited = edited;
    }

    public ScriptStep Model => _model;

    public int Index
    {
        get => _index;
        internal set
        {
            if (_index == value) return;
            _index = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IndexText));
        }
    }

    public string IndexText => (_index + 1).ToString("00");

    public StepType Type
    {
        get => _model.Type;
        set
        {
            if (_model.Type == value) return;
            _model = StepDefaults.Create(value);
            NotifyAndPersist();
        }
    }

    public string Key
    {
        get => _model.Key ?? "";
        set
        {
            if (_model.Key == value) return;
            _model.Key = value;
            // A main key cannot also be one of this step's modifiers.
            string? mainModifier = KeyChord.NormalizeModifier(value);
            if (mainModifier is not null && _model.Modifiers is not null)
            {
                var remaining = KeyChord.NormalizeModifiers(_model.Modifiers)
                    .Where(m => !string.Equals(m, mainModifier, StringComparison.OrdinalIgnoreCase)).ToList();
                _model.Modifiers = remaining.Count > 0 ? remaining : null;
            }
            NotifyAndPersist();
        }
    }

    public bool HasCtrl
    {
        get => HasModifier("LeftCtrl");
        set => SetModifier("LeftCtrl", value);
    }

    public bool HasShift
    {
        get => HasModifier("LeftShift");
        set => SetModifier("LeftShift", value);
    }

    public bool HasAlt
    {
        get => HasModifier("LeftAlt");
        set => SetModifier("LeftAlt", value);
    }

    public bool HasWin
    {
        get => HasModifier("LeftWin");
        set => SetModifier("LeftWin", value);
    }

    private bool HasModifier(string canonical) =>
        KeyChord.NormalizeModifiers(_model.Modifiers).Contains(canonical);

    private void SetModifier(string canonical, bool enabled)
    {
        if (enabled && string.Equals(KeyChord.NormalizeModifier(_model.Key), canonical, StringComparison.OrdinalIgnoreCase))
        {
            // Revert the toggle: Ctrl/Q/Shift/Alt/Win cannot be both main key and modifier.
            OnPropertyChanged(string.Empty);
            return;
        }
        var modifiers = KeyChord.NormalizeModifiers(_model.Modifiers);
        if (enabled)
        {
            if (modifiers.Contains(canonical)) return;
            modifiers.Add(canonical);
        }
        else
        {
            if (!modifiers.Remove(canonical)) return;
        }
        modifiers = KeyChord.NormalizeModifiers(modifiers);
        _model.Modifiers = modifiers.Count > 0 ? modifiers : null;
        NotifyAndPersist();
    }

    /// <summary>Writes a main key and modifiers together (used by the “capture key” flow).</summary>
    public void SetKeyChord(string mainKey, IEnumerable<string>? modifiers)
    {
        _model.Key = mainKey;
        var normalized = KeyChord.NormalizeModifiers(modifiers);
        string? mainModifier = KeyChord.NormalizeModifier(mainKey);
        if (mainModifier is not null)
            normalized.RemoveAll(m => string.Equals(m, mainModifier, StringComparison.OrdinalIgnoreCase));
        _model.Modifiers = normalized.Count > 0 ? normalized : null;
        NotifyAndPersist();
    }

    public int HoldMs
    {
        get => _model.HoldMs ?? (_model.Type == StepType.MouseClick ? StepDefaults.DefaultMouseHoldMs : StepDefaults.DefaultKeyHoldMs);
        set
        {
            int clamped = Math.Clamp(value, 1, 60_000);
            if (_model.HoldMs == clamped) return;
            _model.HoldMs = clamped;
            NotifyAndPersist();
        }
    }

    public MouseButton Button
    {
        get => _model.Button ?? MouseButton.Left;
        set
        {
            if (_model.Button == value) return;
            _model.Button = value;
            NotifyAndPersist();
        }
    }

    public CoordinateMode Coordinate
    {
        get => _model.Coordinate ?? (_model.Type == StepType.MouseMove ? CoordinateMode.Absolute : CoordinateMode.Current);
        set
        {
            if (_model.Coordinate == value) return;
            _model.Coordinate = value;
            if (value != CoordinateMode.Current)
            {
                _model.X ??= 0;
                _model.Y ??= 0;
            }
            NotifyAndPersist();
        }
    }

    public int X
    {
        get => _model.X ?? 0;
        set
        {
            int clamped = Math.Clamp(value, ScriptValidator.MinCoordinate, ScriptValidator.MaxCoordinate);
            if (_model.X == clamped) return;
            _model.X = clamped;
            NotifyAndPersist();
        }
    }

    public int Y
    {
        get => _model.Y ?? 0;
        set
        {
            int clamped = Math.Clamp(value, ScriptValidator.MinCoordinate, ScriptValidator.MaxCoordinate);
            if (_model.Y == clamped) return;
            _model.Y = clamped;
            NotifyAndPersist();
        }
    }

    public int Clicks
    {
        get => _model.Clicks ?? 1;
        set
        {
            int clamped = Math.Clamp(value, 1, ScriptValidator.MaxClicks);
            if (_model.Clicks == clamped) return;
            _model.Clicks = clamped;
            NotifyAndPersist();
        }
    }

    public int ClickIntervalMs
    {
        get => _model.ClickIntervalMs ?? 0;
        set
        {
            int clamped = Math.Clamp(value, 0, ScriptValidator.MaxDelayMs);
            if (_model.ClickIntervalMs == clamped) return;
            _model.ClickIntervalMs = clamped;
            NotifyAndPersist();
        }
    }

    public int ScrollNotches
    {
        get => _model.ScrollNotches ?? 1;
        set
        {
            int clamped = Math.Clamp(value, -1000, 1000);
            if (_model.ScrollNotches == clamped) return;
            _model.ScrollNotches = clamped;
            NotifyAndPersist();
        }
    }

    public int DelayAfterMs
    {
        get => _model.DelayAfterMs;
        set
        {
            int clamped = Math.Clamp(value, 0, ScriptValidator.MaxDelayMs);
            if (_model.DelayAfterMs == clamped) return;
            _model.DelayAfterMs = clamped;
            NotifyAndPersist();
        }
    }

    public void SetAbsolutePosition(int x, int y)
    {
        _model.Coordinate = CoordinateMode.Absolute;
        _model.X = Math.Clamp(x, ScriptValidator.MinCoordinate, ScriptValidator.MaxCoordinate);
        _model.Y = Math.Clamp(y, ScriptValidator.MinCoordinate, ScriptValidator.MaxCoordinate);
        NotifyAndPersist();
    }

    public string Title => UiText.StepTitle(_model.Type);
    public string Summary => UiText.DescribeStep(_model);
    public string Badge => UiText.StepBadge(_model.Type);
    public Brush BadgeBackground => UiText.BadgeBackground(_model.Type);
    public Brush BadgeForeground => UiText.BadgeForeground(_model.Type);
    public string TimingText => _model.DelayAfterMs > 0 ? $"后摇 {_model.DelayAfterMs} ms" : "";
    public bool ShowTiming => _model.Type != StepType.Delay && _model.DelayAfterMs > 0;

    public bool IsKeyType => _model.Type is StepType.KeyTap or StepType.KeyDown or StepType.KeyUp;
    public bool IsKeyTap => _model.Type == StepType.KeyTap;
    public bool IsMouseButtonType => _model.Type is StepType.MouseClick or StepType.MouseDown or StepType.MouseUp;
    public bool IsMouseClick => _model.Type == StepType.MouseClick;
    public bool IsMouseMove => _model.Type == StepType.MouseMove;
    public bool IsMouseWheel => _model.Type == StepType.MouseWheel;
    public bool IsDelay => _model.Type == StepType.Delay;
    public bool IsMousePositionedButton => IsMouseButtonType;
    public bool SupportsCoordinate => _model.Type is StepType.MouseClick or StepType.MouseDown or StepType.MouseUp or StepType.MouseMove;
    public bool ShowCoordinates => SupportsCoordinate && Coordinate != CoordinateMode.Current;
    public string DelayFieldLabel => IsDelay ? "等待时长（毫秒）" : "动作后等待 / 后摇（毫秒）";
    public string DelayHint => IsDelay ? "等待结束后才会执行下一个动作。" : "动作完成后等待多久，再继续下一步。留空式的 0 表示不等待。";

    private void NotifyAndPersist()
    {
        OnPropertyChanged(string.Empty);
        _edited();
    }
}
