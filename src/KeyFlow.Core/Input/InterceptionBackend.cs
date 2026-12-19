using System.Runtime.InteropServices;
using System.Text;
using KeyFlow.Core.Models;

namespace KeyFlow.Core.Input;

/// <summary>
/// Optional kernel-filter backend powered by the bundled Interception library.
/// It sends strokes through a real keyboard/mouse device stack, so games that ignore
/// user-mode SendInput can receive them. Requires the signed Interception filter driver.
/// </summary>
public sealed class InterceptionBackend : IInputBackend
{
    private const ushort KeyDownState = 0x00;
    private const ushort KeyUpState = 0x01;
    private const ushort KeyE0 = 0x02;

    private const ushort MouseLeftDown = 0x001;
    private const ushort MouseLeftUp = 0x002;
    private const ushort MouseRightDown = 0x004;
    private const ushort MouseRightUp = 0x008;
    private const ushort MouseMiddleDown = 0x010;
    private const ushort MouseMiddleUp = 0x020;
    private const ushort MouseButton4Down = 0x040;
    private const ushort MouseButton4Up = 0x080;
    private const ushort MouseButton5Down = 0x100;
    private const ushort MouseButton5Up = 0x200;
    private const ushort MouseWheelState = 0x400;

    private const ushort MouseMoveAbs = 0x001;
    private const ushort MouseVirtualDesktop = 0x002;

    private IntPtr _context;
    private bool _disposed;

    public string Id => "interception";
    public int KeyboardDevice { get; }
    public int MouseDevice { get; }
    public string KeyboardHardwareId { get; }
    public string MouseHardwareId { get; }
    public IReadOnlyList<string> Devices { get; }

    private InterceptionBackend(IntPtr context, int keyboardDevice, int mouseDevice,
        string keyboardHardwareId, string mouseHardwareId, IReadOnlyList<string> devices)
    {
        _context = context;
        KeyboardDevice = keyboardDevice;
        MouseDevice = mouseDevice;
        KeyboardHardwareId = keyboardHardwareId;
        MouseHardwareId = mouseHardwareId;
        Devices = devices;
    }

    public static bool TryCreate(out InterceptionBackend? backend, out string error)
    {
        backend = null;
        IntPtr context = IntPtr.Zero;
        try
        {
            context = InterceptionNative.interception_create_context();
        }
        catch (DllNotFoundException)
        {
            error = "找不到 interception.dll。请确认发布目录完整（interception.dll 应与 KeyFlow.exe 放在同一目录）。";
            return false;
        }
        catch (BadImageFormatException)
        {
            error = "interception.dll 位数与当前进程不匹配，请使用随附的 64 位版本。";
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            error = "interception.dll 版本不兼容：缺少必要的导出函数。";
            return false;
        }

        if (context == IntPtr.Zero)
        {
            error = "未检测到 Interception 驱动。请打开「输入引擎」安装驱动，并按提示重启电脑。";
            return false;
        }

        try
        {
            int keyboardDevice = 0;
            int mouseDevice = 0;
            string keyboardId = "";
            string mouseId = "";
            var devices = new List<string>();

            for (int device = 1; device <= 20; device++)
            {
                string hardwareId = ReadHardwareId(context, device);
                if (string.IsNullOrWhiteSpace(hardwareId))
                    continue;
                bool keyboard = device <= 10;
                devices.Add($"{(keyboard ? "键盘" : "鼠标")} #{device}：{hardwareId}");
                if (keyboard && keyboardDevice == 0)
                {
                    keyboardDevice = device;
                    keyboardId = hardwareId;
                }
                else if (!keyboard && mouseDevice == 0)
                {
                    mouseDevice = device;
                    mouseId = hardwareId;
                }
            }

            // Some filter slots have no hardware id until used. Device 1/11 is the first slot.
            if (keyboardDevice == 0) keyboardDevice = 1;
            if (mouseDevice == 0) mouseDevice = 11;

            backend = new InterceptionBackend(context, keyboardDevice, mouseDevice, keyboardId, mouseId, devices);
            error = "";
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            InterceptionNative.interception_destroy_context(context);
            error = $"无法枚举 Interception 设备：{ex.Message}";
            return false;
        }
    }

    public static InputEngineProbe Probe()
    {
        if (TryCreate(out _, out string error))
        {
            return new InputEngineProbe(InputBackendKind.Interception, true,
                "已就绪 · 驱动正在运行",
                "Interception 驱动可用：输入由内核过滤驱动送入真实键鼠设备栈。");
        }
        return new InputEngineProbe(InputBackendKind.Interception, false, "未安装驱动", error);
    }

    private static string ReadHardwareId(IntPtr context, int device)
    {
        byte[] buffer = new byte[512];
        uint length = InterceptionNative.interception_get_hardware_id(context, device, buffer, (uint)buffer.Length);
        if (length == 0)
            return "";
        int usable = (int)Math.Min(length, (uint)buffer.Length);
        string value = Encoding.Unicode.GetString(buffer, 0, usable);
        int nullIndex = value.IndexOf('\0');
        if (nullIndex >= 0) value = value[..nullIndex];
        return value.Trim();
    }

    public void KeyDown(KeyDefinition key) => SendKey(key, down: true);
    public void KeyUp(KeyDefinition key) => SendKey(key, down: false);

    private void SendKey(KeyDefinition key, bool down)
    {
        var stroke = new InterceptionKeyStroke
        {
            Code = (ushort)key.ScanCode,
            State = (ushort)((down ? KeyDownState : KeyUpState) | (key.Extended ? KeyE0 : 0)),
            Information = 0
        };
        ThrowIfDisposed();
        int sent = InterceptionNative.interception_send_key(_context, KeyboardDevice, ref stroke, 1);
        if (sent != 1)
            throw new InputBackendException($"Interception 未能发送键盘按键 {key.Name}。请确认驱动安装完成并重启，或重新选择输入引擎。");
    }

    public void MouseMove(CoordinateMode mode, int x, int y)
    {
        ThrowIfDisposed();
        InterceptionMouseStroke stroke;
        if (mode == CoordinateMode.Relative)
        {
            stroke = new InterceptionMouseStroke { State = 0, Flags = 0, X = x, Y = y, Rolling = 0, Information = 0 };
        }
        else if (mode == CoordinateMode.Absolute)
        {
            ScreenMapping.ToAbsolute(x, y, out int nx, out int ny);
            stroke = new InterceptionMouseStroke
            {
                State = 0,
                Flags = MouseMoveAbs | MouseVirtualDesktop,
                X = nx, Y = ny, Rolling = 0, Information = 0
            };
        }
        else
        {
            return;
        }

        int sent = InterceptionNative.interception_send_mouse(_context, MouseDevice, ref stroke, 1);
        if (sent != 1)
            throw new InputBackendException("Interception 未能发送鼠标移动。请确认驱动状态正常。");
    }

    public void MouseButtonDown(MouseButton button) => SendMouseButton(button, down: true);
    public void MouseButtonUp(MouseButton button) => SendMouseButton(button, down: false);

    private void SendMouseButton(MouseButton button, bool down)
    {
        ThrowIfDisposed();
        ushort state = button switch
        {
            MouseButton.Left => down ? MouseLeftDown : MouseLeftUp,
            MouseButton.Right => down ? MouseRightDown : MouseRightUp,
            MouseButton.Middle => down ? MouseMiddleDown : MouseMiddleUp,
            MouseButton.X1 => down ? MouseButton4Down : MouseButton4Up,
            MouseButton.X2 => down ? MouseButton5Down : MouseButton5Up,
            _ => throw new ArgumentOutOfRangeException(nameof(button), button, "未知鼠标键。")
        };
        var stroke = new InterceptionMouseStroke { State = state, Flags = 0, X = 0, Y = 0, Rolling = 0, Information = 0 };
        int sent = InterceptionNative.interception_send_mouse(_context, MouseDevice, ref stroke, 1);
        if (sent != 1)
            throw new InputBackendException("Interception 未能发送鼠标按键。请确认驱动状态正常。");
    }

    public void MouseWheel(int notches)
    {
        ThrowIfDisposed();
        var stroke = new InterceptionMouseStroke
        {
            State = MouseWheelState,
            Flags = 0,
            Rolling = unchecked((short)(notches * 120)),
            X = 0, Y = 0, Information = 0
        };
        int sent = InterceptionNative.interception_send_mouse(_context, MouseDevice, ref stroke, 1);
        if (sent != 1)
            throw new InputBackendException("Interception 未能发送鼠标滚轮。请确认驱动状态正常。");
    }

    private void ThrowIfDisposed()
    {
        if (_disposed || _context == IntPtr.Zero)
            throw new ObjectDisposedException(nameof(InterceptionBackend));
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_context != IntPtr.Zero)
        {
            InterceptionNative.interception_destroy_context(_context);
            _context = IntPtr.Zero;
        }
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct InterceptionKeyStroke
{
    public ushort Code;
    public ushort State;
    public uint Information;
}

[StructLayout(LayoutKind.Sequential)]
internal struct InterceptionMouseStroke
{
    public ushort State;
    public ushort Flags;
    public short Rolling;
    public int X;
    public int Y;
    public uint Information;
}

internal static class InterceptionNative
{
    private const string Dll = "interception.dll";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr interception_create_context();

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void interception_destroy_context(IntPtr context);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "interception_send")]
    internal static extern int interception_send_key(IntPtr context, int device, ref InterceptionKeyStroke stroke, uint count);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "interception_send")]
    internal static extern int interception_send_mouse(IntPtr context, int device, ref InterceptionMouseStroke stroke, uint count);

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
    internal static extern uint interception_get_hardware_id(IntPtr context, int device, [Out] byte[] buffer, uint size);
}
