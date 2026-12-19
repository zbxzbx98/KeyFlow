using KeyFlow.Core.Models;

namespace KeyFlow.Core.Input;

public interface IInputBackend : IDisposable
{
    string Id { get; }
    void KeyDown(KeyDefinition key);
    void KeyUp(KeyDefinition key);
    void MouseMove(CoordinateMode mode, int x, int y);
    void MouseButtonDown(MouseButton button);
    void MouseButtonUp(MouseButton button);
    void MouseWheel(int notches);
}

public sealed class InputBackendException : Exception
{
    public InputBackendException(string message) : base(message) { }
}

public sealed class InputBackendUnavailableException : Exception
{
    public InputBackendUnavailableException(string message) : base(message) { }
}

public enum InputBackendKind
{
    SendInput,
    Interception
}

public sealed record InputBackendInfo(InputBackendKind Kind, string DisplayName, string Description)
{
    public override string ToString() => DisplayName;
}

public sealed record InputEngineProbe(
    InputBackendKind Kind,
    bool Available,
    string StatusText,
    string Detail,
    IReadOnlyList<string>? Devices = null);
