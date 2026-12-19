using System.Runtime.InteropServices;
using System.Windows.Threading;
using KeyFlow.Core;

namespace KeyFlow.App.Services;

public sealed record CapturedKeyChord(string MainKey, IReadOnlyList<string> Modifiers)
{
    public string Display => KeyChord.Format(MainKey, Modifiers);
}

/// <summary>
/// Listens to the next physical key press or chord with a WH_KEYBOARD_LL hook.
/// While active all hardware key events are swallowed so shortcuts such as Ctrl+Q
/// cannot reach the editor/other apps. Esc alone cancels (Esc can still be chosen
/// from the key dropdown, or used as a main key together with modifiers).
/// </summary>
public sealed class KeyCaptureService : IDisposable
{
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int VkEscape = 0x1B;
    private const uint LlkhfExtended = 0x01;

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    private readonly Dispatcher _dispatcher;
    private readonly HashSet<int> _pressedVirtualKeys = new();
    private HookProc? _hookProc;
    private IntPtr _hook;
    private CapturedKeyChord? _result;
    private bool _chordCaptured;
    private bool _ending;
    private int _unsupportedVk = -1;

    public KeyCaptureService()
    {
        _dispatcher = Dispatcher.CurrentDispatcher;
    }

    public bool IsCapturing { get; private set; }
    public event Action<string>? LiveTextChanged;
    public event Action<CapturedKeyChord>? Completed;
    public event Action<string>? Cancelled;

    public bool Start()
    {
        if (IsCapturing) return true;
        _pressedVirtualKeys.Clear();
        _result = null;
        _chordCaptured = false;
        _ending = false;
        _unsupportedVk = -1;
        _hookProc = HookCallback;
        _hook = SetWindowsHookExW(WhKeyboardLl, _hookProc, GetModuleHandleW(null), 0);
        if (_hook == IntPtr.Zero)
        {
            _hookProc = null;
            return false;
        }
        IsCapturing = true;
        LiveTextChanged?.Invoke("");
        return true;
    }

    public void Cancel(string reason = "已取消按键读取")
    {
        if (!IsCapturing) return;
        IsCapturing = false;
        _ending = false;
        Unhook();
        _pressedVirtualKeys.Clear();
        _result = null;
        _chordCaptured = false;
        _unsupportedVk = -1;
        Cancelled?.Invoke(reason);
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0 || !IsCapturing)
            return CallNextHookEx(_hook, nCode, wParam, lParam);

        var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
        int message = wParam.ToInt32();
        bool isDown = message is WmKeyDown or WmSysKeyDown;
        bool isUp = message is WmKeyUp or WmSysKeyUp;
        if (!isDown && !isUp)
            return CallNextHookEx(_hook, nCode, wParam, lParam);

        if (_ending)
            return (IntPtr)1;

        int vk = (int)info.VkCode;
        if (isDown)
        {
            if (_chordCaptured)
                return (IntPtr)1;

            string? modifier = ModifierForVirtualKey(vk);
            if (modifier is not null)
            {
                _pressedVirtualKeys.Add(vk);
                PublishModifiers();
                return (IntPtr)1;
            }

            if (vk == VkEscape && ActiveModifiers().Count == 0)
            {
                _pressedVirtualKeys.Clear();
                _result = null;
                _unsupportedVk = -1;
                _ending = true;
                _dispatcher.BeginInvoke(new Action(FinalizeCapture));
                return (IntPtr)1;
            }

            bool extended = (info.Flags & LlkhfExtended) != 0;
            var key = KeyCatalog.FindByVirtualKey(vk, (int)info.ScanCode, extended);
            _pressedVirtualKeys.Add(vk);
            if (key is null)
            {
                _result = null;
                _unsupportedVk = vk;
                _ending = true;
                _dispatcher.BeginInvoke(new Action(FinalizeCapture));
                return (IntPtr)1;
            }

            _result = new CapturedKeyChord(key.Name, ActiveModifiers());
            _chordCaptured = true;
            LiveTextChanged?.Invoke("已读取：" + _result.Display + " · 松开按键后应用");
            return (IntPtr)1;
        }

        _pressedVirtualKeys.Remove(vk);
        if (_chordCaptured)
        {
            if (_pressedVirtualKeys.Count == 0)
            {
                _ending = true;
                _dispatcher.BeginInvoke(new Action(FinalizeCapture));
            }
            return (IntPtr)1;
        }
        PublishModifiers();
        return (IntPtr)1;
    }

    private void FinalizeCapture()
    {
        if (!IsCapturing) return;
        IsCapturing = false;
        _ending = false;
        var result = _result;
        int unsupported = _unsupportedVk;
        Unhook();
        _pressedVirtualKeys.Clear();
        _result = null;
        _chordCaptured = false;
        _unsupportedVk = -1;

        if (result is not null)
            Completed?.Invoke(result);
        else if (unsupported >= 0)
            Cancelled?.Invoke($"按键 0x{unsupported:X2} 暂不支持读取，请用下拉列表手动选择");
        else
            Cancelled?.Invoke("已取消按键读取");
    }

    private void Unhook()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
        _hookProc = null;
    }

    private void PublishModifiers()
    {
        var modifiers = ActiveModifiers();
        LiveTextChanged?.Invoke(modifiers.Count == 0 ? "" : "已按住：" + KeyChord.FormatModifiers(modifiers));
    }

    private List<string> ActiveModifiers()
    {
        var values = new List<string>();
        foreach (int vk in _pressedVirtualKeys)
        {
            string? modifier = ModifierForVirtualKey(vk);
            if (modifier is not null) values.Add(modifier);
        }
        return KeyChord.NormalizeModifiers(values);
    }

    private static string? ModifierForVirtualKey(int vk) => vk switch
    {
        0xA0 or 0xA1 or 0x10 => "LeftShift",
        0xA2 or 0xA3 or 0x11 => "LeftCtrl",
        0xA4 or 0xA5 or 0x12 => "LeftAlt",
        0x5B or 0x5C => "LeftWin",
        _ => null
    };

    public void Dispose()
    {
        IsCapturing = false;
        _ending = false;
        Unhook();
        _pressedVirtualKeys.Clear();
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookExW(int idHook, HookProc lpfn, IntPtr hMod, uint threadId);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hHook, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hHook);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);
}
