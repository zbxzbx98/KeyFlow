namespace KeyFlow.Core.Input;

public static class InputBackendFactory
{
    public static IReadOnlyList<InputBackendInfo> Infos { get; } = new[]
    {
        new InputBackendInfo(
            InputBackendKind.SendInput,
            "标准 · SendInput 扫描码",
            "Windows 用户层输入。无需驱动；若目标游戏以管理员身份运行，本程序也需要管理员权限。"),
        new InputBackendInfo(
            InputBackendKind.Interception,
            "增强 · Interception 驱动",
            "经内核过滤驱动注入真实键盘设备栈，面向忽略 SendInput 的 DirectInput / Raw Input 游戏。需安装随附驱动并重启。")
    };

    public static IInputBackend Create(InputBackendKind kind)
    {
        return kind switch
        {
            InputBackendKind.SendInput => new SendInputBackend(),
            InputBackendKind.Interception => CreateInterception(),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "未知输入引擎。")
        };
    }

    private static IInputBackend CreateInterception()
    {
        if (InterceptionBackend.TryCreate(out var backend, out string error) && backend is not null)
            return backend;
        throw new InputBackendUnavailableException(error);
    }

    public static InputEngineProbe Probe(InputBackendKind kind)
    {
        return kind switch
        {
            InputBackendKind.SendInput => new InputEngineProbe(
                kind, true, "已就绪", "标准 SendInput 扫描码通道可用。若游戏以管理员身份运行，请同样以管理员身份启动本程序。"),
            InputBackendKind.Interception => InterceptionBackend.Probe(),
            _ => new InputEngineProbe(kind, false, "未知引擎", "未知输入引擎。")
        };
    }
}
