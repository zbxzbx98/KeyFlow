using System.IO;
using System.Text;
using System.Text.Json;

namespace KeyFlow.App.Services;

public sealed class AppSettings
{
    public string Engine { get; set; } = "sendInput";
    public string StartHotkey { get; set; } = "F8";
    public string StopHotkey { get; set; } = "F9";
    public int UiStartDelayMs { get; set; } = 1500;
    public string LastScriptFile { get; set; } = "";
    public bool ShowFirstRunTip { get; set; } = true;

    public AppSettings Clone() => (AppSettings)MemberwiseClone();

    public void Normalize()
    {
        if (Engine is not ("sendInput" or "interception"))
            Engine = "sendInput";
        if (!HotkeyCatalog.IsAllowed(StartHotkey))
            StartHotkey = "F8";
        if (!HotkeyCatalog.IsAllowed(StopHotkey))
            StopHotkey = "F9";
        if (StartHotkey == StopHotkey)
        {
            StartHotkey = "F8";
            StopHotkey = "F9";
        }
        UiStartDelayMs = Math.Clamp(UiStartDelayMs, 0, 10_000);
    }
}

public static class HotkeyCatalog
{
    public static readonly IReadOnlyList<string> Allowed = new[]
    {
        "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12"
    };

    public static bool IsAllowed(string? key) =>
        key is not null && Allowed.Contains(key, StringComparer.OrdinalIgnoreCase);

    public static int ToVirtualKey(string key)
    {
        return KeyFlow.Core.KeyCatalog.Find(key)?.VirtualKey ?? throw new ArgumentException($"不支持的热键 {key}");
    }
}

public static class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static AppSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options);
                if (settings is not null)
                {
                    settings.Normalize();
                    return settings;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A broken settings file should never prevent the editor from opening.
        }
        return new AppSettings();
    }

    public static void Save(string path, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options) + Environment.NewLine, new UTF8Encoding(false));
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); } catch { }
            }
        }
    }
}
