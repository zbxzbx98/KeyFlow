using System.Text.Json.Serialization;

namespace KeyFlow.Core.Models;

public enum StepType
{
    KeyTap,
    KeyDown,
    KeyUp,
    MouseClick,
    MouseDown,
    MouseUp,
    MouseMove,
    MouseWheel,
    Delay
}

public enum MouseButton
{
    Left,
    Right,
    Middle,
    X1,
    X2
}

public enum CoordinateMode
{
    Current,
    Absolute,
    Relative
}

/// <summary>
/// One structured action. Unused parameters stay null so exported scripts stay readable.
/// </summary>
public sealed class ScriptStep
{
    public StepType Type { get; set; } = StepType.KeyTap;
    public string? Key { get; set; }
    /// <summary>Optional keyboard modifiers (LeftCtrl / LeftShift / LeftAlt / LeftWin), applied around Key.</summary>
    public List<string>? Modifiers { get; set; }
    public int? HoldMs { get; set; }
    public MouseButton? Button { get; set; }
    public CoordinateMode? Coordinate { get; set; }
    public int? X { get; set; }
    public int? Y { get; set; }
    public int? Clicks { get; set; }
    public int? ClickIntervalMs { get; set; }
    public int? ScrollNotches { get; set; }
    public int DelayAfterMs { get; set; }

    public ScriptStep Clone()
    {
        var copy = (ScriptStep)MemberwiseClone();
        copy.Modifiers = Modifiers is null ? null : new List<string>(Modifiers);
        return copy;
    }
}

public sealed class ScriptDocument
{
    public int FormatVersion { get; set; } = 1;
    public string Name { get; set; } = "未命名脚本";
    public string Description { get; set; } = "";
    /// <summary>0 means infinite.</summary>
    public int LoopCount { get; set; } = 1;
    public int LoopIntervalMs { get; set; }
    public List<ScriptStep> Steps { get; set; } = new();

    public ScriptDocument Clone() => new()
    {
        FormatVersion = FormatVersion,
        Name = Name,
        Description = Description,
        LoopCount = LoopCount,
        LoopIntervalMs = LoopIntervalMs,
        Steps = Steps.Select(s => s.Clone()).ToList()
    };
}

public static class StepDefaults
{
    public const int DefaultKeyHoldMs = 40;
    public const int DefaultMouseHoldMs = 25;
    public const int DefaultClickIntervalMs = 30;

    public static ScriptStep Create(StepType type)
    {
        return type switch
        {
            StepType.KeyTap => new ScriptStep
            {
                Type = type, Key = "W", HoldMs = DefaultKeyHoldMs, DelayAfterMs = 80
            },
            StepType.KeyDown => new ScriptStep { Type = type, Key = "W", DelayAfterMs = 0 },
            StepType.KeyUp => new ScriptStep { Type = type, Key = "W", DelayAfterMs = 0 },
            StepType.MouseClick => new ScriptStep
            {
                Type = type, Button = MouseButton.Left, Coordinate = CoordinateMode.Current,
                HoldMs = DefaultMouseHoldMs, Clicks = 1, ClickIntervalMs = DefaultClickIntervalMs,
                DelayAfterMs = 80
            },
            StepType.MouseDown => new ScriptStep
            {
                Type = type, Button = MouseButton.Left, Coordinate = CoordinateMode.Current,
                DelayAfterMs = 0
            },
            StepType.MouseUp => new ScriptStep
            {
                Type = type, Button = MouseButton.Left, Coordinate = CoordinateMode.Current,
                DelayAfterMs = 0
            },
            StepType.MouseMove => new ScriptStep
            {
                Type = type, Coordinate = CoordinateMode.Absolute, X = 0, Y = 0, DelayAfterMs = 0
            },
            StepType.MouseWheel => new ScriptStep
            {
                Type = type, ScrollNotches = 1, DelayAfterMs = 0
            },
            StepType.Delay => new ScriptStep { Type = type, DelayAfterMs = 500 },
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "未知的动作类型")
        };
    }
}
