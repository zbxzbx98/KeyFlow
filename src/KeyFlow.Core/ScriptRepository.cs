using System.Text;
using KeyFlow.Core.Models;

namespace KeyFlow.Core;

public sealed record ScriptRecord(string FilePath, ScriptDocument Document);

public sealed record ScriptLoadResult(IReadOnlyList<ScriptRecord> Records, IReadOnlyList<string> Errors);

public sealed class ScriptRepository
{
    public string DataDirectory { get; }
    public string ScriptsDirectory { get; }
    public string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public string LogsDirectory => Path.Combine(DataDirectory, "logs");

    public ScriptRepository(string dataDirectory)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        ScriptsDirectory = Path.Combine(DataDirectory, "scripts");
    }

    public ScriptLoadResult EnsureAndLoad()
    {
        Directory.CreateDirectory(ScriptsDirectory);
        var errors = new List<string>();
        var files = Directory.EnumerateFiles(ScriptsDirectory, "*.kfscript.json").ToList();
        if (files.Count == 0)
        {
            try
            {
                SeedBuiltins();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                errors.Add($"初始化示例脚本失败：{ex.Message}");
            }
            files = Directory.EnumerateFiles(ScriptsDirectory, "*.kfscript.json").ToList();
        }

        var records = new List<ScriptRecord>();
        foreach (string file in files)
        {
            try
            {
                string text = TextFileReader.ReadAllText(file);
                records.Add(new ScriptRecord(file, ScriptJson.Deserialize(text)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ScriptFormatException)
            {
                errors.Add($"{Path.GetFileName(file)}：无法加载（{ex.Message}）");
            }
        }

        int BuiltinOrder(string path)
        {
            string file = Path.GetFileName(path);
            for (int i = 0; i < BuiltInScripts.OrderedFileNames.Count; i++)
            {
                if (string.Equals(file, BuiltInScripts.OrderedFileNames[i], StringComparison.OrdinalIgnoreCase))
                    return i;
            }
            return 1000;
        }

        var sorted = records
            .OrderBy(r => BuiltinOrder(r.FilePath))
            .ThenBy(r => Path.GetFileName(r.FilePath), StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new ScriptLoadResult(sorted, errors);
    }

    public void SeedBuiltins()
    {
        Directory.CreateDirectory(ScriptsDirectory);
        foreach (var (fileName, document) in BuiltInScripts.CreateAll())
        {
            string path = Path.Combine(ScriptsDirectory, fileName);
            if (!File.Exists(path))
                SaveDocument(path, document);
        }
    }

    public ScriptRecord ImportFromFile(string sourcePath)
    {
        var document = ScriptJson.Deserialize(TextFileReader.ReadAllText(sourcePath));
        string path = NewScriptPath("import");
        SaveDocument(path, document);
        return new ScriptRecord(path, document);
    }

    public string CreateDocument(ScriptDocument document, string prefix = "custom")
    {
        string path = NewScriptPath(prefix);
        SaveDocument(path, document);
        return path;
    }

    public string NewScriptPath(string prefix)
    {
        Directory.CreateDirectory(ScriptsDirectory);
        string safePrefix = string.IsNullOrWhiteSpace(prefix) ? "script" : prefix;
        foreach (char c in Path.GetInvalidFileNameChars())
            safePrefix = safePrefix.Replace(c, '-');
        for (int attempt = 0; attempt < 50; attempt++)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string suffix = attempt == 0 ? Random.Shared.Next(1000, 10000).ToString() : Guid.NewGuid().ToString("N")[..8];
            string path = Path.Combine(ScriptsDirectory, $"{safePrefix}-{stamp}-{suffix}.kfscript.json");
            if (!File.Exists(path))
                return path;
        }
        throw new IOException("无法在当前数据目录中生成唯一脚本文件名。");
    }

    public void SaveDocument(string path, ScriptDocument document)
    {
        string fullPath = Path.GetFullPath(path);
        if (!IsUnderScriptsDirectory(fullPath))
            throw new InvalidOperationException("只能将脚本保存到 KeyFlow 数据目录的 scripts 子目录中。");
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        string json = ScriptJson.Serialize(document);
        string tempPath = fullPath + ".tmp";
        try
        {
            File.WriteAllText(tempPath, json + Environment.NewLine, new UTF8Encoding(false));
            File.Move(tempPath, fullPath, true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { /* best effort */ }
            }
        }
    }

    public void DeleteDocument(string path)
    {
        string fullPath = Path.GetFullPath(path);
        if (!IsUnderScriptsDirectory(fullPath))
            throw new InvalidOperationException("只能删除 KeyFlow 数据目录中的脚本。");
        if (File.Exists(fullPath))
            File.Delete(fullPath);
    }

    private bool IsUnderScriptsDirectory(string fullPath)
    {
        string root = Path.GetFullPath(ScriptsDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }
}

public static class BuiltInScripts
{
    public static readonly IReadOnlyList<string> OrderedFileNames = new[]
    {
        "demo-01-keyboard.kfscript.json",
        "demo-02-mouse.kfscript.json",
        "demo-03-loop-wait.kfscript.json"
    };

    public static IReadOnlyList<(string FileName, ScriptDocument Document)> CreateAll()
    {
        var keyboard = new ScriptDocument
        {
            Name = "01 · 键盘操作演示",
            Description = "演示单键、Shift+W、Ctrl+Shift+F12 组合键，以及按下/抬起保持。F8 开始，F9 停止；请先切到允许输入这些按键的窗口，或直接把按键改成你的游戏按键。",
            LoopCount = 3,
            LoopIntervalMs = 350,
            Steps = new List<ScriptStep>
            {
                new() { Type = StepType.KeyTap, Key = "Q", HoldMs = 45, DelayAfterMs = 110 },
                new() { Type = StepType.KeyTap, Key = "W", HoldMs = 45, DelayAfterMs = 110, Modifiers = new List<string> { "LeftShift" } },
                new() { Type = StepType.KeyTap, Key = "F12", HoldMs = 45, DelayAfterMs = 130, Modifiers = new List<string> { "LeftCtrl", "LeftShift" } },
                new() { Type = StepType.KeyDown, Key = "Space", DelayAfterMs = 160 },
                new() { Type = StepType.KeyUp, Key = "Space", DelayAfterMs = 100 }
            }
        };

        var mouse = new ScriptDocument
        {
            Name = "02 · 鼠标操作演示",
            Description = "演示当前位置双击、滚轮上下、相对移动和右键按下/抬起。运行前请把光标放到安全位置并切到允许测试的窗口；F9 可随时停止。",
            LoopCount = 2,
            LoopIntervalMs = 250,
            Steps = new List<ScriptStep>
            {
                new()
                {
                    Type = StepType.MouseClick, Button = MouseButton.Left, Coordinate = CoordinateMode.Current,
                    HoldMs = 25, Clicks = 2, ClickIntervalMs = 90, DelayAfterMs = 170
                },
                new() { Type = StepType.MouseWheel, ScrollNotches = 2, DelayAfterMs = 120 },
                new() { Type = StepType.MouseWheel, ScrollNotches = -2, DelayAfterMs = 120 },
                new() { Type = StepType.MouseMove, Coordinate = CoordinateMode.Relative, X = 18, Y = 0, DelayAfterMs = 90 },
                new() { Type = StepType.MouseMove, Coordinate = CoordinateMode.Relative, X = -18, Y = 0, DelayAfterMs = 90 },
                new() { Type = StepType.MouseDown, Button = MouseButton.Right, Coordinate = CoordinateMode.Current, DelayAfterMs = 70 },
                new() { Type = StepType.MouseUp, Button = MouseButton.Right, Coordinate = CoordinateMode.Current, DelayAfterMs = 120 }
            }
        };

        var loopWait = new ScriptDocument
        {
            Name = "03 · 循环与等待演示",
            Description = "演示循环 5 次、每轮间隔 1 秒、动作内等待 400 ms。F7 只是无副作用的演示键；把循环次数改为 0 即无限循环，F9 随时停止。",
            LoopCount = 5,
            LoopIntervalMs = 1000,
            Steps = new List<ScriptStep>
            {
                new() { Type = StepType.KeyTap, Key = "F7", HoldMs = 35, DelayAfterMs = 100 },
                new() { Type = StepType.Delay, DelayAfterMs = 400 },
                new() { Type = StepType.KeyTap, Key = "F7", HoldMs = 35, DelayAfterMs = 100 }
            }
        };

        return new List<(string, ScriptDocument)>
        {
            (OrderedFileNames[0], keyboard),
            (OrderedFileNames[1], mouse),
            (OrderedFileNames[2], loopWait)
        };
    }
}
