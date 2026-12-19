using System.Diagnostics;
using System.Runtime.InteropServices;
using KeyFlow.Core.Input;
using KeyFlow.Core.Models;

namespace KeyFlow.Core.Execution;

public enum RunnerPhase
{
    Idle = 0,
    Starting = 1,
    Running = 2,
    Completed = 3,
    Cancelled = 4,
    Faulted = 5
}

public sealed class RunOptions
{
    /// <summary>Delay before the first loop; used when starting from the UI button so the user can switch windows.</summary>
    public int StartDelayMs { get; init; }
}

public sealed record RunResult(long CompletedLoops, long ExecutedSteps, TimeSpan Elapsed, bool WasCancelled);

/// <summary>
/// Executes structured scripts with a single sequential input stream. All pressed keys and held mouse
/// buttons are released when the script finishes, fails, or is cancelled.
/// </summary>
public sealed class ScriptRunner
{
    private readonly IInputBackend _backend;
    private readonly List<KeyDefinition> _pressedKeys = new();
    private readonly List<MouseButton> _pressedButtons = new();

    private int _phase = (int)RunnerPhase.Idle;
    private int _currentStepIndex = -1;
    private long _startedTimestamp;
    private long _endedTimestamp;
    private long _currentIteration;
    private long _completedLoops;
    private long _executedSteps;

    public ScriptRunner(IInputBackend backend)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
    }

    public RunnerPhase Phase => (RunnerPhase)Volatile.Read(ref _phase);
    public int CurrentStepIndex => Volatile.Read(ref _currentStepIndex);
    public long CurrentIteration => Interlocked.Read(ref _currentIteration);
    public long CompletedLoops => Interlocked.Read(ref _completedLoops);
    public long ExecutedSteps => Interlocked.Read(ref _executedSteps);
    public string? CleanupError { get; private set; }

    public TimeSpan Elapsed
    {
        get
        {
            long start = Interlocked.Read(ref _startedTimestamp);
            if (start == 0) return TimeSpan.Zero;
            long end = Interlocked.Read(ref _endedTimestamp);
            if (end == 0) end = Stopwatch.GetTimestamp();
            return Stopwatch.GetElapsedTime(start, end);
        }
    }

    public async Task<RunResult> RunAsync(ScriptDocument script, RunOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (script.Steps is null || script.Steps.Count == 0)
            throw new ArgumentException("脚本没有可执行的动作。", nameof(script));
        options ??= new RunOptions();

        Interlocked.Exchange(ref _startedTimestamp, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _endedTimestamp, 0);
        Interlocked.Exchange(ref _completedLoops, 0);
        Interlocked.Exchange(ref _executedSteps, 0);
        Interlocked.Exchange(ref _currentIteration, 0);
        Volatile.Write(ref _currentStepIndex, -1);
        Volatile.Write(ref _phase, (int)RunnerPhase.Starting);
        CleanupError = null;

        int timerPeriodSet = 0;
        try
        {
            timerPeriodSet = timeBeginPeriod(1);
        }
        catch (DllNotFoundException) { }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (options.StartDelayMs > 0)
                await DelayAsync(options.StartDelayMs, cancellationToken).ConfigureAwait(false);

            Volatile.Write(ref _phase, (int)RunnerPhase.Running);
            long iteration = 0;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                iteration++;
                Interlocked.Exchange(ref _currentIteration, iteration);

                for (int i = 0; i < script.Steps.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Volatile.Write(ref _currentStepIndex, i);
                    await ExecuteStepAsync(script.Steps[i], cancellationToken).ConfigureAwait(false);
                    Interlocked.Increment(ref _executedSteps);
                }

                Interlocked.Increment(ref _completedLoops);
                cancellationToken.ThrowIfCancellationRequested();

                if (script.LoopCount > 0 && iteration >= script.LoopCount)
                    break;
                if (script.LoopIntervalMs > 0)
                    await DelayAsync(script.LoopIntervalMs, cancellationToken).ConfigureAwait(false);
            }

            Interlocked.Exchange(ref _endedTimestamp, Stopwatch.GetTimestamp());
            Volatile.Write(ref _phase, (int)RunnerPhase.Completed);
            return new RunResult(CompletedLoops, ExecutedSteps, Elapsed, WasCancelled: false);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Exchange(ref _endedTimestamp, Stopwatch.GetTimestamp());
            Volatile.Write(ref _phase, (int)RunnerPhase.Cancelled);
            return new RunResult(CompletedLoops, ExecutedSteps, Elapsed, WasCancelled: true);
        }
        catch
        {
            Interlocked.Exchange(ref _endedTimestamp, Stopwatch.GetTimestamp());
            Volatile.Write(ref _phase, (int)RunnerPhase.Faulted);
            throw;
        }
        finally
        {
            ReleaseAllSafe();
            if (timerPeriodSet == 1)
            {
                try { timeEndPeriod(1); } catch (DllNotFoundException) { }
            }
        }
    }

    private async Task ExecuteStepAsync(ScriptStep step, CancellationToken ct)
    {
        if (step is null)
            throw new InvalidOperationException("脚本中存在空动作。");

        if (step.Type == StepType.Delay)
        {
            await DelayAsync(step.DelayAfterMs, ct).ConfigureAwait(false);
            return;
        }

        switch (step.Type)
        {
            case StepType.KeyTap:
            {
                var keys = KeyChord.ResolveSequence(step.Key, step.Modifiers);
                var pressedHere = new List<KeyDefinition>();
                try
                {
                    foreach (var key in keys)
                    {
                        SendKeyDown(key);
                        pressedHere.Add(key);
                    }
                    await DelayAsync(step.HoldMs ?? StepDefaults.DefaultKeyHoldMs, ct).ConfigureAwait(false);
                }
                finally
                {
                    for (int i = pressedHere.Count - 1; i >= 0; i--)
                        SendKeyUp(pressedHere[i]);
                }
                break;
            }

            case StepType.KeyDown:
                foreach (var key in KeyChord.ResolveSequence(step.Key, step.Modifiers))
                    SendKeyDown(key);
                break;

            case StepType.KeyUp:
            {
                var keys = KeyChord.ResolveSequence(step.Key, step.Modifiers);
                for (int i = keys.Count - 1; i >= 0; i--)
                    SendKeyUp(keys[i]);
                break;
            }

            case StepType.MouseClick:
            {
                MoveIfRequested(step);
                MouseButton button = step.Button ?? throw new InvalidOperationException("鼠标点击缺少鼠标键。");
                int clicks = step.Clicks ?? 1;
                int holdMs = step.HoldMs ?? StepDefaults.DefaultMouseHoldMs;
                int intervalMs = step.ClickIntervalMs ?? 0;
                for (int click = 0; click < clicks; click++)
                {
                    ct.ThrowIfCancellationRequested();
                    SendMouseDown(button);
                    try
                    {
                        await DelayAsync(holdMs, ct).ConfigureAwait(false);
                    }
                    finally
                    {
                        SendMouseUp(button);
                    }
                    if (click < clicks - 1 && intervalMs > 0)
                        await DelayAsync(intervalMs, ct).ConfigureAwait(false);
                }
                break;
            }

            case StepType.MouseDown:
                MoveIfRequested(step);
                SendMouseDown(step.Button ?? throw new InvalidOperationException("鼠标按下缺少鼠标键。"));
                break;

            case StepType.MouseUp:
                MoveIfRequested(step);
                SendMouseUp(step.Button ?? throw new InvalidOperationException("鼠标抬起缺少鼠标键。"));
                break;

            case StepType.MouseMove:
            {
                var mode = step.Coordinate ?? throw new InvalidOperationException("鼠标移动缺少坐标模式。");
                if (mode == CoordinateMode.Current)
                    throw new InvalidOperationException("鼠标移动不能使用当前位置模式。");
                _backend.MouseMove(mode, RequireCoordinate(step.X, "X"), RequireCoordinate(step.Y, "Y"));
                break;
            }

            case StepType.MouseWheel:
                _backend.MouseWheel(step.ScrollNotches ?? 1);
                break;

            default:
                throw new InvalidOperationException($"未知动作类型：{step.Type}");
        }

        if (step.DelayAfterMs > 0)
            await DelayAsync(step.DelayAfterMs, ct).ConfigureAwait(false);
        else
            ct.ThrowIfCancellationRequested();
    }

    private void MoveIfRequested(ScriptStep step)
    {
        if (step.Coordinate is null or CoordinateMode.Current)
            return;
        _backend.MouseMove(step.Coordinate.Value, RequireCoordinate(step.X, "X"), RequireCoordinate(step.Y, "Y"));
    }

    private static int RequireCoordinate(int? value, string name) =>
        value ?? throw new InvalidOperationException($"动作缺少 {name} 坐标。");

    private void SendKeyDown(KeyDefinition key)
    {
        if (!_pressedKeys.Any(k => string.Equals(k.Name, key.Name, StringComparison.OrdinalIgnoreCase)))
            _pressedKeys.Add(key);
        _backend.KeyDown(key);
    }

    private void SendKeyUp(KeyDefinition key)
    {
        _backend.KeyUp(key);
        _pressedKeys.RemoveAll(k => string.Equals(k.Name, key.Name, StringComparison.OrdinalIgnoreCase));
    }

    private void SendMouseDown(MouseButton button)
    {
        if (!_pressedButtons.Contains(button))
            _pressedButtons.Add(button);
        _backend.MouseButtonDown(button);
    }

    private void SendMouseUp(MouseButton button)
    {
        _backend.MouseButtonUp(button);
        _pressedButtons.Remove(button);
    }

    private void ReleaseAllSafe()
    {
        var errors = new List<string>();
        for (int i = _pressedKeys.Count - 1; i >= 0; i--)
        {
            var key = _pressedKeys[i];
            try { _backend.KeyUp(key); }
            catch (Exception ex) { errors.Add($"释放按键 {key.Name} 失败：{ex.Message}"); }
        }
        _pressedKeys.Clear();

        for (int i = _pressedButtons.Count - 1; i >= 0; i--)
        {
            var button = _pressedButtons[i];
            try { _backend.MouseButtonUp(button); }
            catch (Exception ex) { errors.Add($"释放鼠标 {button} 失败：{ex.Message}"); }
        }
        _pressedButtons.Clear();
        if (errors.Count > 0)
        {
            string message = string.Join("；", errors);
            CleanupError = CleanupError is null ? message : CleanupError + "；" + message;
        }
    }

    private static async Task DelayAsync(int milliseconds, CancellationToken ct)
    {
        if (milliseconds <= 0)
        {
            ct.ThrowIfCancellationRequested();
            return;
        }
        await Task.Delay(milliseconds, ct).ConfigureAwait(false);
    }

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern int timeBeginPeriod(int period);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern int timeEndPeriod(int period);
}
