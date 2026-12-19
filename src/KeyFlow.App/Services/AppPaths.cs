using System.IO;

namespace KeyFlow.App.Services;

public sealed class AppPaths
{
    public string DataDirectory { get; }
    public string ScriptsDirectory { get; }
    public string LogsDirectory { get; }
    public string SettingsPath { get; }
    public string EngineDriverDirectory { get; }

    public AppPaths(string dataDirectory)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        ScriptsDirectory = Path.Combine(DataDirectory, "scripts");
        LogsDirectory = Path.Combine(DataDirectory, "logs");
        SettingsPath = Path.Combine(DataDirectory, "settings.json");
        EngineDriverDirectory = Path.Combine(AppContext.BaseDirectory, "Driver");
    }

    public void EnsureDirectories()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ScriptsDirectory);
        Directory.CreateDirectory(LogsDirectory);
    }
}
