using System.ComponentModel;
using System.Runtime.InteropServices;
using KeyFlow.Core.Models;

namespace KeyFlow.Core.Input;

/// <summary>
/// User-mode Windows SendInput backend. Keyboard input is emitted as hardware scan codes
/// (not legacy keybd_event virtual keys). It works for normal apps and some games, but games
/// that read raw HID / DirectInput hardware state can ignore it; use Interception for those.
/// </summary>
public sealed class SendInputBackend : IInputBackend
{
    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;

    private const uint KeyEventExtendedKey = 0x0001;
    private const uint KeyEventKeyUp = 0x0002;
    private const uint KeyEventScanCode = 0x0008;

    private const uint MouseEventMove = 0x0001;
    private const uint MouseEventLeftDown = 0x0002;
    private const uint MouseEventLeftUp = 0x0004;
    private const uint MouseEventRightDown = 0x0008;
    private const uint MouseEventRightUp = 0x0010;
    private const uint MouseEventMiddleDown = 0x0020;
    private const uint MouseEventMiddleUp = 0x0040;
    private const uint MouseEventXDown = 0x0080;
    private const uint MouseEventXUp = 0x0100;
    private const uint MouseEventWheel = 0x0800;
    private const uint MouseEventAbsolute = 0x8000;
    private const uint MouseEventVirtualDesk = 0x4000;

    public string Id => "sendInput";

    public void KeyDown(KeyDefinition key) => SendKey(key, up: false);
    public void KeyUp(KeyDefinition key) => SendKey(key, up: true);

    private static void SendKey(KeyDefinition key, bool up)
    {
        uint flags = KeyEventScanCode;
        if (key.Extended) flags |= KeyEventExtendedKey;
        if (up) flags |= KeyEventKeyUp;

        var input = new NativeInput
        {
            Type = InputKeyboard,
            Union = new NativeInputUnion
            {
                Keyboard = new NativeKeyboardInput
                {
                    VirtualKey = 0,
                    ScanCode = (ushort)key.ScanCode,
                    Flags = flags
                }
            }
        };
        SendOne(input, $"键盘按键 {key.Name}");
    }

    public void MouseMove(CoordinateMode mode, int x, int y)
    {
        NativeMouseInput mouse;
        if (mode == CoordinateMode.Relative)
        {
            mouse = new NativeMouseInput { Dx = x, Dy = y, Flags = MouseEventMove };
        }
        else if (mode == CoordinateMode.Absolute)
        {
            ScreenMapping.ToAbsolute(x, y, out int nx, out int ny);
            mouse = new NativeMouseInput
            {
                Dx = nx, Dy = ny,
                Flags = MouseEventMove | MouseEventAbsolute | MouseEventVirtualDesk
            };
        }
        else
        {
            return;
        }

        SendOne(new NativeInput { Type = InputMouse, Union = new NativeInputUnion { Mouse = mouse } }, "鼠标移动");
    }

    public void MouseButtonDown(MouseButton button) => SendMouseButton(button, down: true);
    public void MouseButtonUp(MouseButton button) => SendMouseButton(button, down: false);

    private static void SendMouseButton(MouseButton button, bool down)
    {
        uint flags;
        uint data = 0;
        switch (button)
        {
            case MouseButton.Left: flags = down ? MouseEventLeftDown : MouseEventLeftUp; break;
            case MouseButton.Right: flags = down ? MouseEventRightDown : MouseEventRightUp; break;
            case MouseButton.Middle: flags = down ? MouseEventMiddleDown : MouseEventMiddleUp; break;
            case MouseButton.X1: flags = down ? MouseEventXDown : MouseEventXUp; data = 1; break;
            case MouseButton.X2: flags = down ? MouseEventXDown : MouseEventXUp; data = 2; break;
            default: throw new ArgumentOutOfRangeException(nameof(button), button, "未知鼠标键。");
        }
        SendOne(new NativeInput
        {
            Type = InputMouse,
            Union = new NativeInputUnion
            {
                Mouse = new NativeMouseInput { MouseData = data, Flags = flags }
            }
        }, $"鼠标{button}");
    }

    public void MouseWheel(int notches)
    {
        SendOne(new NativeInput
        {
            Type = InputMouse,
            Union = new NativeInputUnion
            {
                Mouse = new NativeMouseInput
                {
                    MouseData = unchecked((uint)(notches * 120)),
                    Flags = MouseEventWheel
                }
            }
        }, "鼠标滚轮");
    }

    private static void SendOne(NativeInput input, string what)
    {
        NativeInput[] inputs = { input };
        int size = Marshal.SizeOf<NativeInput>();
        uint sent = SendInput(1, inputs, size);
        if (sent != 1)
        {
            int error = Marshal.GetLastWin32Error();
            string detail = error != 0 ? new Win32Exception(error).Message : "系统未返回具体错误";
            throw new InputBackendException(
                $"{what}发送失败（{detail}）。通常是目标程序权限更高，请以管理员身份运行 KeyFlow 后重试。");
        }
    }

    public void Dispose() { }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeInput
    {
        public uint Type;
        public NativeInputUnion Union;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct NativeInputUnion
    {
        [FieldOffset(0)] public NativeMouseInput Mouse;
        [FieldOffset(0)] public NativeKeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeKeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint numberOfInputs, [In] NativeInput[] inputs, int sizeOfInput);
}

internal static class ScreenMapping
{
    public static void ToAbsolute(int x, int y, out int normalizedX, out int normalizedY)
    {
        int left = GetSystemMetrics(76);   // SM_XVIRTUALSCREEN
        int top = GetSystemMetrics(77);    // SM_YVIRTUALSCREEN
        int width = GetSystemMetrics(78);  // SM_CXVIRTUALSCREEN
        int height = GetSystemMetrics(79); // SM_CYVIRTUALSCREEN
        if (width <= 1 || height <= 1)
        {
            left = 0;
            top = 0;
            width = Math.Max(2, GetSystemMetrics(0));
            height = Math.Max(2, GetSystemMetrics(1));
        }

        normalizedX = (int)Math.Round((x - left) * 65535.0 / (width - 1), MidpointRounding.AwayFromZero);
        normalizedY = (int)Math.Round((y - top) * 65535.0 / (height - 1), MidpointRounding.AwayFromZero);
        normalizedX = Math.Clamp(normalizedX, 0, 65535);
        normalizedY = Math.Clamp(normalizedY, 0, 65535);
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
