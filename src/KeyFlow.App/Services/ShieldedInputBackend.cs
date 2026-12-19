using KeyFlow.Core;
using KeyFlow.Core.Input;
using KeyFlow.Core.Models;

namespace KeyFlow.App.Services;

/// <summary>Decorates a backend so generated hotkey keys do not re-trigger the global hotkeys.</summary>
public sealed class ShieldedInputBackend : IInputBackend
{
    private readonly IInputBackend _inner;
    private readonly Action<int> _onKey;
    private readonly HashSet<int> _hotkeyVirtualKeys;

    public ShieldedInputBackend(IInputBackend inner, Action<int> onKey, params int[] hotkeyVirtualKeys)
    {
        _inner = inner;
        _onKey = onKey;
        _hotkeyVirtualKeys = hotkeyVirtualKeys.ToHashSet();
    }

    public string Id => _inner.Id;

    private void Inspect(KeyDefinition key)
    {
        if (_hotkeyVirtualKeys.Contains(key.VirtualKey))
            _onKey(key.VirtualKey);
    }

    public void KeyDown(KeyDefinition key)
    {
        Inspect(key);
        _inner.KeyDown(key);
    }

    public void KeyUp(KeyDefinition key)
    {
        Inspect(key);
        _inner.KeyUp(key);
    }

    public void MouseMove(CoordinateMode mode, int x, int y) => _inner.MouseMove(mode, x, y);
    public void MouseButtonDown(MouseButton button) => _inner.MouseButtonDown(button);
    public void MouseButtonUp(MouseButton button) => _inner.MouseButtonUp(button);
    public void MouseWheel(int notches) => _inner.MouseWheel(notches);
    public void Dispose() => _inner.Dispose();
}
