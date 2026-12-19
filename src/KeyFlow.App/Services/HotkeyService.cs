using System.Runtime.InteropServices;

namespace KeyFlow.App.Services;

/// <summary>Window-independent single-key start/stop hotkeys via RegisterHotKey.</summary>
public sealed class HotkeyService
{
    public const int StartId = 0x4B01;
    public const int StopId = 0x4B02;
    private const int WmHotkey = 0x0312;
    private const uint ModNoRepeat = 0x4000;

    private IntPtr _windowHandle;
    private readonly HotkeySuppression _suppression;

    public HotkeyService(HotkeySuppression suppression)
    {
        _suppression = suppression;
    }

    public event Action<bool>? HotkeyPressed; // true = start, false = stop
    /// <summary>True while the key-capture overlay is listening, so F8/F9 are treated as capture input.</summary>
    public bool Suspended { get; set; }

    public string Register(IntPtr windowHandle, int startVirtualKey, int stopVirtualKey)
    {
        Unregister();
        _windowHandle = windowHandle;
        var failed = new List<string>();
        if (!RegisterHotKey(windowHandle, StartId, ModNoRepeat, (uint)startVirtualKey))
            failed.Add("开始热键");
        if (!RegisterHotKey(windowHandle, StopId, ModNoRepeat, (uint)stopVirtualKey))
            failed.Add("停止热键");
        return failed.Count == 0 ? "" : string.Join("、", failed) + " 注册失败，可能已被其他程序占用；仍可使用界面按钮。";
    }

    public void Unregister()
    {
        if (_windowHandle == IntPtr.Zero) return;
        UnregisterHotKey(_windowHandle, StartId);
        UnregisterHotKey(_windowHandle, StopId);
    }

    public IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            int id = wParam.ToInt32();
            if (id == StartId || id == StopId)
            {
                handled = true;
                if (!_suppression.IsActive && !Suspended)
                    HotkeyPressed?.Invoke(id == StartId);
            }
        }
        return IntPtr.Zero;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

/// <summary>Prevents a script that emits F8/F9 from triggering KeyFlow's own global hotkeys.</summary>
public sealed class HotkeySuppression
{
    private long _suppressUntilTicks;

    public bool IsActive => DateTime.UtcNow.Ticks < Interlocked.Read(ref _suppressUntilTicks);

    public void SuppressBriefly()
    {
        Interlocked.Exchange(ref _suppressUntilTicks, DateTime.UtcNow.AddMilliseconds(400).Ticks);
    }
}
