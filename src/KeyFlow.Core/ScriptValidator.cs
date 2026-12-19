using KeyFlow.Core.Models;

namespace KeyFlow.Core;

public enum ValidationSeverity
{
    Warning,
    Error
}

public sealed record ValidationIssue(ValidationSeverity Severity, string Message, int? StepIndex = null);

public static class ScriptValidator
{
    public const int MaxDelayMs = 3_600_000;
    public const int MaxSteps = 500;
    public const int MaxClicks = 1_000;
    public const int MinCoordinate = -100_000;
    public const int MaxCoordinate = 100_000;

    public static IReadOnlyList<ValidationIssue> Validate(ScriptDocument script)
    {
        var issues = new List<ValidationIssue>();

        if (script.FormatVersion != 1)
            issues.Add(new(ValidationSeverity.Error, $"不支持的脚本版本 formatVersion={script.FormatVersion}。"));
        if (string.IsNullOrWhiteSpace(script.Name))
            issues.Add(new(ValidationSeverity.Error, "脚本名称不能为空。"));
        else if (script.Name.Length > 60)
            issues.Add(new(ValidationSeverity.Error, "脚本名称不能超过 60 个字符。"));
        if (script.LoopCount < 0 || script.LoopCount > 1_000_000_000)
            issues.Add(new(ValidationSeverity.Error, "循环次数必须在 0～1000000000 之间（0 表示无限循环）。"));
        CheckRange(issues, script.LoopIntervalMs, 0, MaxDelayMs, "每轮间隔");

        if (script.Steps is null || script.Steps.Count == 0)
        {
            issues.Add(new(ValidationSeverity.Error, "脚本至少需要一个动作。"));
            return issues;
        }
        if (script.Steps.Count > MaxSteps)
            issues.Add(new(ValidationSeverity.Error, $"单个脚本最多支持 {MaxSteps} 个动作，当前有 {script.Steps.Count} 个。"));

        for (int i = 0; i < script.Steps.Count; i++)
        {
            var step = script.Steps[i];
            if (step is null)
            {
                issues.Add(new(ValidationSeverity.Error, $"第 {i + 1} 步为空。", i));
                continue;
            }
            ValidateStep(step, i, issues);
        }

        return issues;
    }

    public static bool HasErrors(IEnumerable<ValidationIssue> issues) =>
        issues.Any(i => i.Severity == ValidationSeverity.Error);

    private static void ValidateStep(ScriptStep step, int index, List<ValidationIssue> issues)
    {
        string prefix = $"第 {index + 1} 步";
        if (!Enum.IsDefined(step.Type))
        {
            issues.Add(new(ValidationSeverity.Error, $"{prefix}的类型无效。", index));
            return;
        }

        if (step.DelayAfterMs < 0 || step.DelayAfterMs > MaxDelayMs)
            issues.Add(new(ValidationSeverity.Error, $"{prefix}的等待/后摇时长必须在 0～{MaxDelayMs} ms 之间。", index));
        if (step.Modifiers is { Count: > 0 } && step.Type is not (StepType.KeyTap or StepType.KeyDown or StepType.KeyUp))
            issues.Add(new(ValidationSeverity.Error, $"{prefix}不是键盘动作，不能设置修饰键。", index));

        switch (step.Type)
        {
            case StepType.KeyTap:
            case StepType.KeyDown:
            case StepType.KeyUp:
                if (!KeyCatalog.IsValid(step.Key))
                    issues.Add(new(ValidationSeverity.Error, $"{prefix}的按键「{step.Key}」无效，请重新选择。", index));
                ValidateModifiers(step, prefix, index, issues);
                if (step.Type == StepType.KeyTap)
                    CheckRange(issues, step.HoldMs ?? StepDefaults.DefaultKeyHoldMs, 1, 60_000, $"{prefix}的按住时长", index);
                break;

            case StepType.MouseClick:
                ValidateButton(step, prefix, index, issues);
                ValidateCoordinate(step, prefix, index, issues, allowCurrent: true);
                CheckRange(issues, step.HoldMs ?? StepDefaults.DefaultMouseHoldMs, 1, 60_000, $"{prefix}的按住时长", index);
                CheckRange(issues, step.Clicks ?? 1, 1, MaxClicks, $"{prefix}的点击次数", index);
                CheckRange(issues, step.ClickIntervalMs ?? 0, 0, MaxDelayMs, $"{prefix}的点击间隔", index);
                if ((step.Clicks ?? 1) > 1 && (step.ClickIntervalMs ?? 0) == 0 && (step.HoldMs ?? StepDefaults.DefaultMouseHoldMs) > 0)
                    issues.Add(new(ValidationSeverity.Warning, $"{prefix}没有设置点击间隔，将按按住时长连续点击。", index));
                break;

            case StepType.MouseDown:
            case StepType.MouseUp:
                ValidateButton(step, prefix, index, issues);
                ValidateCoordinate(step, prefix, index, issues, allowCurrent: true);
                break;

            case StepType.MouseMove:
                ValidateCoordinate(step, prefix, index, issues, allowCurrent: false);
                break;

            case StepType.MouseWheel:
                int notches = step.ScrollNotches ?? 1;
                if (notches == 0 || notches < -1000 || notches > 1000)
                    issues.Add(new(ValidationSeverity.Error, $"{prefix}的滚轮格数必须在 -1000～1000 之间且不能为 0。", index));
                break;

            case StepType.Delay:
                break;
        }
    }

    private static void ValidateButton(ScriptStep step, string prefix, int index, List<ValidationIssue> issues)
    {
        if (step.Button is null || !Enum.IsDefined(step.Button.Value))
            issues.Add(new(ValidationSeverity.Error, $"{prefix}缺少有效的鼠标键。", index));
    }

    private static void ValidateModifiers(ScriptStep step, string prefix, int index, List<ValidationIssue> issues)
    {
        if (step.Modifiers is null or { Count: 0 })
            return;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? mainModifier = KeyChord.NormalizeModifier(step.Key);
        foreach (string raw in step.Modifiers)
        {
            string? canonical = KeyChord.NormalizeModifier(raw);
            if (canonical is null)
            {
                issues.Add(new(ValidationSeverity.Error, $"{prefix}的修饰键「{raw}」无效，只支持 Ctrl、Shift、Alt、Win。", index));
                continue;
            }
            if (!seen.Add(canonical))
                issues.Add(new(ValidationSeverity.Error, $"{prefix}的修饰键「{KeyChord.FriendlyModifier(canonical)}」重复。", index));
            if (string.Equals(canonical, mainModifier, StringComparison.OrdinalIgnoreCase))
                issues.Add(new(ValidationSeverity.Error, $"{prefix}的主键「{step.Key}」不能同时作为修饰键。", index));
        }
    }

    private static void ValidateCoordinate(ScriptStep step, string prefix, int index, List<ValidationIssue> issues, bool allowCurrent)
    {
        if (step.Coordinate is null || !Enum.IsDefined(step.Coordinate.Value))
        {
            issues.Add(new(ValidationSeverity.Error, $"{prefix}缺少有效的坐标模式。", index));
            return;
        }
        if (step.Coordinate == CoordinateMode.Current)
        {
            if (!allowCurrent)
                issues.Add(new(ValidationSeverity.Error, $"{prefix}是鼠标移动，必须选择屏幕绝对坐标或相对偏移。", index));
            return;
        }
        if (step.X is null || step.Y is null)
        {
            issues.Add(new(ValidationSeverity.Error, $"{prefix}缺少 X 或 Y 坐标。", index));
            return;
        }
        CheckRange(issues, step.X.Value, MinCoordinate, MaxCoordinate, $"{prefix}的 X 坐标", index);
        CheckRange(issues, step.Y.Value, MinCoordinate, MaxCoordinate, $"{prefix}的 Y 坐标", index);
    }

    private static void CheckRange(List<ValidationIssue> issues, int value, int min, int max, string label, int? stepIndex = null)
    {
        if (value < min || value > max)
            issues.Add(new(ValidationSeverity.Error, $"{label}必须在 {min}～{max} 之间，当前为 {value}。", stepIndex));
    }
}
