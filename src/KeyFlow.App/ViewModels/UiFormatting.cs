using System.Windows.Media;
using KeyFlow.Core;
using KeyFlow.Core.Models;

namespace KeyFlow.App.ViewModels;

public sealed record StepTypeOption(StepType Value, string Label, string Glyph, string Hint)
{
    public override string ToString() => Label;
}

public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}

public static class UiBrushes
{
    public static readonly Brush Accent = Frozen("#5D8BFF");
    public static readonly Brush AccentHover = Frozen("#739BFF");
    public static readonly Brush Success = Frozen("#44D7A0");
    public static readonly Brush Warning = Frozen("#FFC069");
    public static readonly Brush Danger = Frozen("#FF738B");
    public static readonly Brush Muted = Frozen("#A8B5CB");
    public static readonly Brush TextPrimary = Frozen("#EDF3FC");
    public static readonly Brush TextSecondary = Frozen("#A8B5CB");
    public static readonly Brush Border = Frozen("#263248");

    public static SolidColorBrush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}

public static class UiText
{
    public static readonly IReadOnlyList<StepTypeOption> StepTypes = new[]
    {
        new StepTypeOption(StepType.KeyTap, "键盘 · 单击", "键", "按下并松开一个按键"),
        new StepTypeOption(StepType.MouseClick, "鼠标 · 点击", "鼠", "在当前位置或指定坐标点击"),
        new StepTypeOption(StepType.Delay, "等待", "候", "停顿指定毫秒后继续"),
        new StepTypeOption(StepType.KeyDown, "键盘 · 按下", "键", "按住按键不松开"),
        new StepTypeOption(StepType.KeyUp, "键盘 · 抬起", "键", "松开之前按住的按键"),
        new StepTypeOption(StepType.MouseDown, "鼠标 · 按下", "鼠", "按住鼠标键"),
        new StepTypeOption(StepType.MouseUp, "鼠标 · 抬起", "鼠", "松开鼠标键"),
        new StepTypeOption(StepType.MouseMove, "鼠标 · 移动", "鼠", "移动到绝对坐标或相对偏移"),
        new StepTypeOption(StepType.MouseWheel, "鼠标 · 滚轮", "轮", "向上或向下滚动")
    };

    public static readonly IReadOnlyList<Choice<MouseButton>> MouseButtons = new[]
    {
        new Choice<MouseButton>(MouseButton.Left, "左键"),
        new Choice<MouseButton>(MouseButton.Right, "右键"),
        new Choice<MouseButton>(MouseButton.Middle, "中键"),
        new Choice<MouseButton>(MouseButton.X1, "侧键 X1"),
        new Choice<MouseButton>(MouseButton.X2, "侧键 X2")
    };

    public static readonly IReadOnlyList<Choice<CoordinateMode>> MouseButtonCoordinates = new[]
    {
        new Choice<CoordinateMode>(CoordinateMode.Current, "当前位置（不移动）"),
        new Choice<CoordinateMode>(CoordinateMode.Absolute, "屏幕绝对坐标（像素）"),
        new Choice<CoordinateMode>(CoordinateMode.Relative, "相对当前位置偏移（像素）")
    };

    public static readonly IReadOnlyList<Choice<CoordinateMode>> MouseMoveCoordinates = new[]
    {
        new Choice<CoordinateMode>(CoordinateMode.Absolute, "屏幕绝对坐标（像素）"),
        new Choice<CoordinateMode>(CoordinateMode.Relative, "相对当前位置偏移（像素）")
    };

    public static string StepTitle(StepType type) => type switch
    {
        StepType.KeyTap => "键盘单击",
        StepType.KeyDown => "键盘按下",
        StepType.KeyUp => "键盘抬起",
        StepType.MouseClick => "鼠标点击",
        StepType.MouseDown => "鼠标按下",
        StepType.MouseUp => "鼠标抬起",
        StepType.MouseMove => "鼠标移动",
        StepType.MouseWheel => "鼠标滚轮",
        StepType.Delay => "等待",
        _ => "动作"
    };

    public static string StepBadge(StepType type) => type switch
    {
        StepType.KeyTap or StepType.KeyDown or StepType.KeyUp => "键",
        StepType.MouseClick or StepType.MouseDown or StepType.MouseUp or StepType.MouseMove => "鼠",
        StepType.MouseWheel => "轮",
        StepType.Delay => "候",
        _ => "?"
    };

    public static Brush BadgeForeground(StepType type) => type switch
    {
        StepType.KeyTap or StepType.KeyDown or StepType.KeyUp => UiBrushes.Frozen("#8CB4FF"),
        StepType.MouseClick or StepType.MouseDown or StepType.MouseUp or StepType.MouseMove => UiBrushes.Frozen("#55E0D0"),
        StepType.MouseWheel => UiBrushes.Frozen("#C5B8FF"),
        StepType.Delay => UiBrushes.Frozen("#FFD086"),
        _ => UiBrushes.Muted
    };

    public static Brush BadgeBackground(StepType type) => type switch
    {
        StepType.KeyTap or StepType.KeyDown or StepType.KeyUp => UiBrushes.Frozen("#1D3158"),
        StepType.MouseClick or StepType.MouseDown or StepType.MouseUp or StepType.MouseMove => UiBrushes.Frozen("#173C3B"),
        StepType.MouseWheel => UiBrushes.Frozen("#2C2852"),
        StepType.Delay => UiBrushes.Frozen("#382F21"),
        _ => UiBrushes.Frozen("#273247")
    };

    public static string ButtonLabel(MouseButton button) => button switch
    {
        MouseButton.Left => "左键",
        MouseButton.Right => "右键",
        MouseButton.Middle => "中键",
        MouseButton.X1 => "侧键 X1",
        MouseButton.X2 => "侧键 X2",
        _ => button.ToString()
    };

    public static string CoordinateLabel(CoordinateMode mode, int? x, int? y)
    {
        return mode switch
        {
            CoordinateMode.Current => "当前位置",
            CoordinateMode.Absolute => $"绝对坐标 ({x ?? 0}, {y ?? 0})",
            CoordinateMode.Relative => $"相对偏移 ({Signed(x ?? 0)}, {Signed(y ?? 0)})",
            _ => "未知位置"
        };
    }

    private static string Signed(int value) => value >= 0 ? $"+{value}" : value.ToString();

    public static string DescribeStep(ScriptStep step)
    {
        switch (step.Type)
        {
            case StepType.KeyTap:
                return $"按下 {KeyText(step)}，保持 {step.HoldMs ?? StepDefaults.DefaultKeyHoldMs} ms 后松开";
            case StepType.KeyDown:
                return $"按住 {KeyText(step)} 不松开";
            case StepType.KeyUp:
                return $"松开 {KeyText(step)}";
            case StepType.MouseClick:
            {
                string b = ButtonLabel(step.Button ?? MouseButton.Left);
                string c = CoordinateLabel(step.Coordinate ?? CoordinateMode.Current, step.X, step.Y);
                int clicks = step.Clicks ?? 1;
                if (clicks > 1)
                    return $"{b} · {c} · 连点 {clicks} 次，每次间隔 {step.ClickIntervalMs ?? 0} ms";
                return $"{b} · {c} · 按住 {step.HoldMs ?? StepDefaults.DefaultMouseHoldMs} ms";
            }
            case StepType.MouseDown:
                return $"{ButtonLabel(step.Button ?? MouseButton.Left)} · {CoordinateLabel(step.Coordinate ?? CoordinateMode.Current, step.X, step.Y)} · 保持按下";
            case StepType.MouseUp:
                return $"{ButtonLabel(step.Button ?? MouseButton.Left)} · {CoordinateLabel(step.Coordinate ?? CoordinateMode.Current, step.X, step.Y)} · 松开";
            case StepType.MouseMove:
                return CoordinateLabel(step.Coordinate ?? CoordinateMode.Absolute, step.X, step.Y);
            case StepType.MouseWheel:
            {
                int notches = step.ScrollNotches ?? 1;
                return notches > 0 ? $"向上滚动 {notches} 格" : $"向下滚动 {-notches} 格";
            }
            case StepType.Delay:
                return $"等待 {step.DelayAfterMs} ms 后继续";
            default:
                return "未配置的动作";
        }
    }

    private static string KeyText(ScriptStep step)
    {
        if (string.IsNullOrWhiteSpace(step.Key)) return "（未选择按键）";
        return KeyChord.Format(step.Key, step.Modifiers);
    }

    public static int EstimateStepMs(ScriptStep step)
    {
        int delay = Math.Max(0, step.DelayAfterMs);
        switch (step.Type)
        {
            case StepType.Delay:
                return delay;
            case StepType.KeyTap:
                return Math.Max(0, step.HoldMs ?? StepDefaults.DefaultKeyHoldMs) + delay;
            case StepType.MouseClick:
            {
                int clicks = Math.Max(1, step.Clicks ?? 1);
                int hold = Math.Max(0, step.HoldMs ?? StepDefaults.DefaultMouseHoldMs);
                int interval = Math.Max(0, step.ClickIntervalMs ?? 0);
                return clicks * hold + (clicks - 1) * interval + delay;
            }
            default:
                return delay;
        }
    }

    public static string FormatDuration(long milliseconds)
    {
        if (milliseconds < 0) milliseconds = 0;
        if (milliseconds < 1000) return $"{milliseconds} ms";
        double seconds = milliseconds / 1000.0;
        if (seconds < 60) return $"{seconds:0.##} 秒";
        int minutes = (int)(seconds / 60);
        return $"{minutes} 分 {seconds - minutes * 60:0.#} 秒";
    }
}
