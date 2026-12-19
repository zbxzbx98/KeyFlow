using System.Runtime.InteropServices;
using KeyFlow.Core;

namespace KeyFlow.InputProbe;

internal sealed record DiKeyEdge(int ScanCode, string Name, bool Down);

internal sealed class DirectInputKeyboard : IDisposable
{
    private readonly IDirectInput8A _directInput;
    private readonly IDirectInputDevice8A _device;
    private readonly byte[] _state = new byte[256];
    private readonly byte[] _previous = new byte[256];
    private readonly Dictionary<int, string> _names;
    private IntPtr _formatPointer;
    private IntPtr _objectsPointer;
    private IntPtr _guidPointer;
    private IntPtr _statePointer;
    private long _lastReacquireTick;
    private bool _disposed;

    private DirectInputKeyboard(IDirectInput8A directInput, IDirectInputDevice8A device,
        IntPtr formatPointer, IntPtr objectsPointer, IntPtr guidPointer)
    {
        _directInput = directInput;
        _device = device;
        _formatPointer = formatPointer;
        _objectsPointer = objectsPointer;
        _guidPointer = guidPointer;
        _names = KeyCatalog.All
            .Where(k => !k.Extended)
            .GroupBy(k => k.ScanCode)
            .ToDictionary(g => g.Key, g => g.First().Name);
        _statePointer = Marshal.AllocHGlobal(256);
    }

    public static DirectInputKeyboard Create(IntPtr windowHandle)
    {
        Guid iid = new("BF798031-483A-4DA2-AA99-5D64ED369700");
        int hr = DirectInput8Create(GetModuleHandleW(null), 0x0800, ref iid, out IntPtr directInputPointer, IntPtr.Zero);
        Check(hr, "DirectInput8Create");

        IDirectInput8A? directInput = null;
        IDirectInputDevice8A? device = null;
        IntPtr objectsPointer = IntPtr.Zero;
        IntPtr formatPointer = IntPtr.Zero;
        IntPtr guidPointer = IntPtr.Zero;
        try
        {
            directInput = (IDirectInput8A)Marshal.GetObjectForIUnknown(directInputPointer);
            Guid sysKeyboard = new("6F1D2B61-D5A0-11CF-BFC7-444553540000");
            hr = directInput.CreateDevice(ref sysKeyboard, out device, IntPtr.Zero);
            Check(hr, "IDirectInput8.CreateDevice");

            // dinput8.dll does not export c_dfDIKeyboard; construct the standard
            // 256-byte keyboard data format (one DIDFT_BUTTON object per scan code).
            int objectSize = Marshal.SizeOf<NativeObjectFormat>();
            int formatSize = Marshal.SizeOf<NativeDataFormat>();
            objectsPointer = Marshal.AllocHGlobal(objectSize * 256);
            var keyGuid = new Guid("55728220-D33C-11CF-BFC7-444553540000");
            guidPointer = Marshal.AllocHGlobal(16);
            Marshal.StructureToPtr(keyGuid, guidPointer, false);
            for (int i = 0; i < 256; i++)
            {
                var obj = new NativeObjectFormat
                {
                    GuidPointer = guidPointer,
                    Offset = (uint)i,
                    Type = 0x8000000CU | ((uint)i << 8), // DIDFT_OPTIONAL | DIDFT_BUTTON | instance
                    Flags = 0
                };
                Marshal.StructureToPtr(obj, IntPtr.Add(objectsPointer, i * objectSize), false);
            }
            var format = new NativeDataFormat
            {
                Size = (uint)formatSize,
                ObjectSize = (uint)objectSize,
                Flags = 2, // DIDF_RELAXIS (matches the standard c_dfDIKeyboard)
                DataSize = 256,
                ObjectCount = 256,
                Objects = objectsPointer
            };
            formatPointer = Marshal.AllocHGlobal(formatSize);
            Marshal.StructureToPtr(format, formatPointer, false);

            hr = device.SetDataFormat(formatPointer);
            Check(hr, "IDirectInputDevice8.SetDataFormat");

            hr = device.SetCooperativeLevel(windowHandle, 0x00000008 | 0x00000002); // BACKGROUND | NONEXCLUSIVE
            Check(hr, "IDirectInputDevice8.SetCooperativeLevel");

            return new DirectInputKeyboard(directInput, device, formatPointer, objectsPointer, guidPointer);
        }
        catch
        {
            if (formatPointer != IntPtr.Zero) Marshal.FreeHGlobal(formatPointer);
            if (objectsPointer != IntPtr.Zero) Marshal.FreeHGlobal(objectsPointer);
            if (guidPointer != IntPtr.Zero) Marshal.FreeHGlobal(guidPointer);
            if (device is not null) Marshal.FinalReleaseComObject(device);
            if (directInput is not null) Marshal.FinalReleaseComObject(directInput);
            throw;
        }
        finally
        {
            Marshal.Release(directInputPointer);
        }
    }

    public int Acquire()
    {
        int hr = _device.Acquire();
        if (hr >= 0)
            Array.Clear(_previous);
        return hr;
    }

    private static void Check(int hr, string step)
    {
        if (hr < 0)
            throw new COMException($"{step} 失败 (HRESULT=0x{hr:X8})", hr);
    }

    public void TryReacquire()
    {
        if (_disposed) return;
        long now = Environment.TickCount64;
        if (now - _lastReacquireTick < 500) return;
        _lastReacquireTick = now;
        try
        {
            _device.Unacquire();
            Acquire();
        }
        catch { }
    }

    public List<DiKeyEdge> PollChanges()
    {
        var edges = new List<DiKeyEdge>();
        if (_disposed) return edges;
        _device.Poll();
        int hr = _device.GetDeviceState(256, _statePointer);
        if (hr < 0)
        {
            TryReacquire();
            hr = _device.GetDeviceState(256, _statePointer);
            if (hr < 0) return edges;
        }
        Marshal.Copy(_statePointer, _state, 0, 256);

        for (int code = 0; code < 256; code++)
        {
            bool down = (_state[code] & 0x80) != 0;
            bool wasDown = (_previous[code] & 0x80) != 0;
            if (down != wasDown)
            {
                string name = _names.TryGetValue(code, out string? n) ? n : $"DIK 0x{code:X2}";
                edges.Add(new DiKeyEdge(code, name, down));
            }
            _previous[code] = (byte)(_state[code] & 0x80);
        }
        return edges;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _device.Unacquire(); } catch { }
        try { Marshal.FinalReleaseComObject(_device); } catch { }
        try { Marshal.FinalReleaseComObject(_directInput); } catch { }
        if (_statePointer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_statePointer);
            _statePointer = IntPtr.Zero;
        }
        if (_formatPointer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_formatPointer);
            _formatPointer = IntPtr.Zero;
        }
        if (_objectsPointer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_objectsPointer);
            _objectsPointer = IntPtr.Zero;
        }
        if (_guidPointer != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_guidPointer);
            _guidPointer = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeObjectFormat
    {
        public IntPtr GuidPointer;
        public uint Offset;
        public uint Type;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeDataFormat
    {
        public uint Size;
        public uint ObjectSize;
        public uint Flags;
        public uint DataSize;
        public uint ObjectCount;
        public IntPtr Objects;
    }

    [DllImport("dinput8.dll", ExactSpelling = true)]
    private static extern int DirectInput8Create(IntPtr hinst, uint version, ref Guid iid, out IntPtr directInput, IntPtr outer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandleW(string? moduleName);

}

[ComImport, Guid("BF798031-483A-4DA2-AA99-5D64ED369700"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDirectInput8A
{
    [PreserveSig]
    int CreateDevice(ref Guid rguid, [MarshalAs(UnmanagedType.Interface)] out IDirectInputDevice8A device, IntPtr outer);
}

[ComImport, Guid("54D41081-DC15-4833-A41B-748F73A38179"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDirectInputDevice8A
{
    [PreserveSig] int GetCapabilities(IntPtr capabilities);
    [PreserveSig] int EnumObjects(IntPtr callback, IntPtr context, uint flags);
    [PreserveSig] int GetProperty(ref Guid property, IntPtr data);
    [PreserveSig] int SetProperty(ref Guid property, IntPtr data);
    [PreserveSig] int Acquire();
    [PreserveSig] int Unacquire();
    [PreserveSig] int GetDeviceState(int dataSize, IntPtr data);
    [PreserveSig] int GetDeviceData(int objectDataSize, IntPtr deviceObjectData, ref int objectDataCount, uint flags);
    [PreserveSig] int SetDataFormat(IntPtr dataFormat);
    [PreserveSig] int SetEventNotification(IntPtr eventHandle);
    [PreserveSig] int SetCooperativeLevel(IntPtr windowHandle, uint flags);
    [PreserveSig] int GetObjectInfo(IntPtr deviceObjectInstance, uint objectId, uint how);
    [PreserveSig] int GetDeviceInfo(IntPtr deviceInstance);
    [PreserveSig] int RunControlPanel(IntPtr owner, uint flags);
    [PreserveSig] int Initialize(IntPtr instance, uint version, Guid productGuid);
    [PreserveSig] int CreateEffect(ref Guid effectGuid, IntPtr effect, out IntPtr unkOuter, IntPtr outer);
    [PreserveSig] int EnumEffects(IntPtr callback, IntPtr context, uint flags);
    [PreserveSig] int GetEffectInfo(IntPtr effectInfo, ref Guid effectGuid);
    [PreserveSig] int GetForceFeedbackState(IntPtr state);
    [PreserveSig] int SendForceFeedbackCommand(uint flags);
    [PreserveSig] int EnumCreatedEffectObjects(IntPtr callback, IntPtr context, uint flags);
    [PreserveSig] int Escape(IntPtr effectInfo);
    [PreserveSig] int Poll();
    [PreserveSig] int SendDeviceData(int dataSize, IntPtr data, ref uint objectDataCount, uint flags);
    [PreserveSig] int EnumEffectsInFile(IntPtr fileName, IntPtr enumCallback, IntPtr context, uint flags);
    [PreserveSig] int WriteEffectToFile(IntPtr fileName, uint entries, IntPtr effects, uint flags);
    [PreserveSig] int BuildActionMap(IntPtr actionFormat, IntPtr userName, uint flags);
    [PreserveSig] int SetActionMap(IntPtr actionMap, IntPtr userName, uint flags);
    [PreserveSig] int GetImageInfo(IntPtr imageInfo);
}
