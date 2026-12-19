using System.ComponentModel;
using System.Runtime.InteropServices;
using KeyFlow.Core;

namespace KeyFlow.InputProbe;

internal sealed record RawKeyEvent(int MakeCode, int VirtualKey, int Flags, bool IsDown, bool IsExtended, string? KeyName);

internal sealed class RawInputDevice : IMessageFilter, IDisposable
{
    private const int WmInput = 0x00FF;
    private const uint RidInput = 0x10000003;
    private const uint RidevInputSink = 0x00000100;
    private const uint RimTypeMouse = 0;
    private const uint RimTypeKeyboard = 1;
    private readonly Action<RawKeyEvent> _onKey;
    private bool _disposed;

    public RawInputDevice(Control target, IntPtr windowHandle, Action<RawKeyEvent> onKey)
    {
        _onKey = onKey;
        var devices = new[]
        {
            new RawInputDeviceDescriptor { UsagePage = 0x01, Usage = 0x06, Flags = RidevInputSink, Target = windowHandle },
            new RawInputDeviceDescriptor { UsagePage = 0x01, Usage = 0x02, Flags = RidevInputSink, Target = windowHandle }
        };
        int size = Marshal.SizeOf<RawInputDeviceDescriptor>();
        if (!RegisterRawInputDevices(devices, (uint)devices.Length, (uint)size))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "RegisterRawInputDevices 失败");
        Application.AddMessageFilter(this);
    }

    public bool PreFilterMessage(ref Message m)
    {
        if (m.Msg == WmInput && !_disposed)
            ProcessRawInput(m.LParam);
        return false;
    }

    private void ProcessRawInput(IntPtr rawInputHandle)
    {
        uint size = 0;
        int headerSize = Marshal.SizeOf<RawInputHeader>();
        uint got = GetRawInputData(rawInputHandle, RidInput, IntPtr.Zero, ref size, (uint)headerSize);
        if (got == uint.MaxValue || size == 0) return;

        IntPtr buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            got = GetRawInputData(rawInputHandle, RidInput, buffer, ref size, (uint)headerSize);
            if (got == uint.MaxValue || got == 0) return;
            var header = Marshal.PtrToStructure<RawInputHeader>(buffer);
            if (header.Type != RimTypeKeyboard)
                return;

            var keyboard = Marshal.PtrToStructure<RawKeyboard>(IntPtr.Add(buffer, headerSize));
            bool isDown = (keyboard.Flags & 0x01) == 0;
            bool extended = (keyboard.Flags & 0x02) != 0;
            var key = KeyCatalog.All.FirstOrDefault(k => k.ScanCode == keyboard.MakeCode && k.Extended == extended);
            _onKey(new RawKeyEvent(keyboard.MakeCode, keyboard.VirtualKey, keyboard.Flags, isDown, extended, key?.Name));
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Application.RemoveMessageFilter(this);
        try
        {
            var remove = new[]
            {
                new RawInputDeviceDescriptor { UsagePage = 0x01, Usage = 0x06, Flags = 0x00000001, Target = IntPtr.Zero },
                new RawInputDeviceDescriptor { UsagePage = 0x01, Usage = 0x02, Flags = 0x00000001, Target = IntPtr.Zero }
            };
            RegisterRawInputDevices(remove, (uint)remove.Length, (uint)Marshal.SizeOf<RawInputDeviceDescriptor>());
        }
        catch { }
    }

    public static void SetForeground(IntPtr handle) => SetForegroundWindow(handle);

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputDeviceDescriptor
    {
        public ushort UsagePage;
        public ushort Usage;
        public uint Flags;
        public IntPtr Target;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawInputHeader
    {
        public uint Type;
        public uint Size;
        public IntPtr Device;
        public IntPtr WParam;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawKeyboard
    {
        public ushort MakeCode;
        public ushort Flags;
        public ushort Reserved;
        public ushort VirtualKey;
        public uint Message;
        public uint ExtraInformation;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterRawInputDevices(RawInputDeviceDescriptor[] devices, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr rawInput, uint command, IntPtr data, ref uint size, uint headerSize);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
