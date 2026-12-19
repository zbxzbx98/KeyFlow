using System.Diagnostics;
using System.Text;
using KeyFlow.Core;
using KeyFlow.Core.Execution;
using KeyFlow.Core.Input;
using KeyFlow.Core.Models;

namespace KeyFlow.Tests;

internal static class Program
{
    private static int _passed;
    private static readonly List<string> Failures = new();

    private static async Task<int> Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine("KeyFlow.Core 安全测试（不发送真实键鼠输入）");
        Console.WriteLine("------------------------------------------");

        await Test("按键目录：扫描码、别名、未知键", CatalogTests);
        await Test("组合键：规范化、顺序、显示与校验辅助", KeyChordTests);
        await Test("JSON：中文、枚举、组合键、空字段省略与往返", JsonTests);
        await Test("校验器：拒绝缺按键、无效移动、越界参数与无效修饰键", ValidatorTests);
        await Test("存储：新版示例、升级保留、原生导入与原子保存", RepositoryTests);
        await Test("执行器：动作顺序、连点/循环与间隔", RunnerOrderTests);
        await Test("执行器：取消时释放按下的键盘与鼠标", RunnerCancellationTests);
        await Test("执行器：无限循环可安全停止", RunnerInfiniteTests);
        await Test("执行器：后端出错时仍释放已按下的键", RunnerFaultTests);
        await Test("执行器：启动延迟期间可取消", RunnerStartDelayTests);
        await Test("执行器：组合键按下/保持/释放顺序", RunnerChordTests);
        await Test("文本读取：GBK、UTF-8 与 BOM", TextReaderTests);

        Console.WriteLine("------------------------------------------");
        Console.WriteLine($"通过 {_passed}，失败 {Failures.Count}");
        foreach (string failure in Failures)
            Console.WriteLine("FAIL: " + failure);
        return Failures.Count == 0 ? 0 : 1;
    }

    private static async Task Test(string name, Func<Task> body)
    {
        try
        {
            await body();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            Failures.Add($"{name}: {ex.Message}");
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static Task CatalogTests()
    {
        AssertEqual(0x11, KeyCatalog.Resolve("w").ScanCode, "W 扫描码");
        AssertEqual(0x10, KeyCatalog.Resolve("Q").ScanCode, "Q 扫描码");
        AssertEqual(0x04, KeyCatalog.Resolve("3").ScanCode, "3 扫描码");
        AssertEqual(0x01, KeyCatalog.Resolve("Escape").ScanCode, "Esc 别名");
        AssertEqual("LeftCtrl", KeyCatalog.Resolve("Ctrl").Name, "Ctrl 别名");
        Assert(!KeyCatalog.IsValid("NotAKey"), "未知键不应有效");
        Assert(KeyCatalog.Resolve("RightCtrl").Extended, "右 Ctrl 应带 E0");
        AssertEqual((int)'W', KeyCatalog.Resolve("W").VirtualKey, "W 虚拟键");
        AssertEqual("F6", KeyCatalog.FindByVirtualKey(0x75, 0x40, false)?.Name, "VK 映射到 F6");
        AssertEqual("NumpadEnter", KeyCatalog.FindByVirtualKey(0x0D, 0x1C, true)?.Name, "扩展回车映射到 NumpadEnter");
        return Task.CompletedTask;
    }

    private static Task KeyChordTests()
    {
        AssertEqual("LeftCtrl", KeyChord.NormalizeModifier("Ctrl"), "Ctrl 规范化");
        AssertEqual("LeftCtrl", KeyChord.NormalizeModifier("RightCtrl"), "右 Ctrl 规范化");
        AssertEqual("LeftShift", KeyChord.NormalizeModifier("shift"), "Shift 规范化");
        AssertEqual("LeftAlt", KeyChord.NormalizeModifier("Alt"), "Alt 规范化");
        AssertEqual("LeftWin", KeyChord.NormalizeModifier("Win"), "Win 规范化");
        Assert(KeyChord.NormalizeModifier("F1") is null, "主键不是修饰键");
        AssertEqual("Ctrl + Shift + Q", KeyChord.Format("Q", new[] { "Shift", "Ctrl", "RightCtrl" }), "显示文本");
        AssertEqual("Q", KeyChord.Format("Q", null), "单键显示不带多余加号");

        var normalized = KeyChord.NormalizeModifiers(new[] { "Win", "Alt", "Ctrl", "Shift", "Ctrl" });
        AssertEqual("LeftCtrl,LeftShift,LeftAlt,LeftWin", string.Join(",", normalized), "规范化去重并稳定排序");

        var sequence = KeyChord.ResolveSequence("F12", new[] { "Shift", "Ctrl" });
        AssertEqual("LeftCtrl,LeftShift,F12", string.Join(",", sequence.Select(k => k.Name)), "按下顺序：修饰键在前");
        AssertEqual(0x1D, sequence[0].ScanCode, "Ctrl 扫描码");
        AssertEqual(0x2A, sequence[1].ScanCode, "Shift 扫描码");
        AssertThrows(() => KeyChord.ResolveSequence("W", new[] { "Hyper" }), "未知修饰键");
        AssertThrows(() => KeyChord.ResolveSequence("LeftCtrl", new[] { "Ctrl" }), "主键与修饰键冲突");
        return Task.CompletedTask;
    }

    private static Task JsonTests()
    {
        var doc = new ScriptDocument
        {
            Name = "测试脚本 · 中文",
            Description = "说明",
            LoopCount = 0,
            LoopIntervalMs = 25,
            Steps = new List<ScriptStep>
            {
                StepDefaults.Create(StepType.MouseClick),
                StepDefaults.Create(StepType.Delay),
                new ScriptStep
                {
                    Type = StepType.KeyTap, Key = "F12", HoldMs = 40, DelayAfterMs = 100,
                    Modifiers = new List<string> { "LeftCtrl", "LeftShift" }
                }
            }
        };
        doc.Steps[0].Coordinate = CoordinateMode.Absolute;
        doc.Steps[0].X = -500;
        doc.Steps[0].Y = 1234;

        string json = ScriptJson.Serialize(doc);
        Assert(json.Contains("\"type\": \"mouseClick\""), "枚举应写为 camelCase 字符串");
        Assert(json.Contains("测试脚本 · 中文"), "中文不应被转义");
        Assert(json.Contains("\"modifiers\""), "组合键应序列化修饰键");
        string mouseJson = ScriptJson.Serialize(new ScriptDocument { Name = "x", Steps = { StepDefaults.Create(StepType.MouseClick) } });
        Assert(!mouseJson.Contains("\"key\"") && !mouseJson.Contains("\"modifiers\""), "不相关字段应省略");
        var back = ScriptJson.Deserialize(json);
        AssertEqual(doc.Name, back.Name, "名称往返");
        AssertEqual(3, back.Steps.Count, "步骤数往返");
        AssertEqual(CoordinateMode.Absolute, back.Steps[0].Coordinate, "坐标模式往返");
        AssertEqual(-500, back.Steps[0].X, "X 往返");
        AssertEqual(StepType.Delay, back.Steps[1].Type, "延迟类型往返");
        AssertEqual("F12", back.Steps[2].Key, "组合键主键往返");
        AssertEqual("LeftCtrl,LeftShift", string.Join(",", back.Steps[2].Modifiers ?? new List<string>()), "修饰键往返");

        bool threw = false;
        try { ScriptJson.Deserialize("{\"formatVersion\":99,\"name\":\"x\"}"); }
        catch (ScriptFormatException) { threw = true; }
        Assert(threw, "不支持的 version 应报错");
        return Task.CompletedTask;
    }

    private static Task ValidatorTests()
    {
        var doc = new ScriptDocument { Name = "校验", Steps = { StepDefaults.Create(StepType.KeyTap) } };
        Assert(!ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "默认按键有效");
        doc.Steps[0].Modifiers = new List<string> { "Ctrl", "Shift" };
        Assert(!ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "合法组合键应通过校验");
        doc.Steps[0].Modifiers = new List<string> { "Hyper" };
        Assert(ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "未知修饰键应报错");
        doc.Steps[0].Key = "LeftCtrl";
        doc.Steps[0].Modifiers = new List<string> { "Ctrl" };
        Assert(ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "主键兼作修饰键应报错");

        doc.Steps[0].Key = "NotAKey";
        Assert(ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "未知键应报错");

        doc.Steps[0] = StepDefaults.Create(StepType.MouseMove);
        doc.Steps[0].Coordinate = CoordinateMode.Current;
        Assert(ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "鼠标移动到当前位置应报错");

        doc.Steps[0] = StepDefaults.Create(StepType.MouseClick);
        doc.Steps[0].Clicks = 1001;
        Assert(ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "点击次数越界应报错");

        doc.Steps[0] = StepDefaults.Create(StepType.Delay);
        doc.Steps[0].DelayAfterMs = -1;
        Assert(ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "负延迟应报错");

        doc.Steps.Clear();
        Assert(ScriptValidator.HasErrors(ScriptValidator.Validate(doc)), "空脚本应报错");
        return Task.CompletedTask;
    }

    private static Task RepositoryTests()
    {
        string root = FindWorkspaceRoot();
        string temp = Path.Combine(root, "tests", ".tmp", "repo-" + Guid.NewGuid().ToString("N"));
        try
        {
            var repo = new ScriptRepository(temp);
            var loaded = repo.EnsureAndLoad();
            AssertEqual(0, loaded.Errors.Count, "首次加载错误");
            AssertEqual(3, loaded.Records.Count, "首次应生成 3 个示例");
            AssertEqual("demo-01-keyboard.kfscript.json", Path.GetFileName(loaded.Records[0].FilePath), "键盘演示排第一");
            AssertEqual("demo-02-mouse.kfscript.json", Path.GetFileName(loaded.Records[1].FilePath), "鼠标演示排第二");
            AssertEqual("demo-03-loop-wait.kfscript.json", Path.GetFileName(loaded.Records[2].FilePath), "循环等待演示排第三");
            AssertEqual("01 · 键盘操作演示", loaded.Records[0].Document.Name, "新版通用示例名称");
            Assert(loaded.Records.All(r => ScriptValidator.Validate(r.Document).All(i => i.Severity != ValidationSeverity.Error)), "三个默认示例都应通过校验");
            var demoTypes = loaded.Records.SelectMany(r => r.Document.Steps).Select(s => s.Type).Distinct().OrderBy(t => t).ToList();
            AssertEqual(Enum.GetValues<StepType>().Length, demoTypes.Count, "默认示例应覆盖所有动作类型");
            Assert(loaded.Records[0].Document.Steps.Any(s => s.Modifiers is { Count: 2 }), "键盘演示应包含 Ctrl+Shift 组合键");
            Assert(loaded.Records.Any(r => r.Document.Name.Contains("鼠标操作演示")), "应有通用的鼠标演示");

            // A custom/existing script in a data directory must survive loading and must not trigger extra
            // demo seeding (the upgrade case: old scripts, settings and user edits are kept untouched).
            var custom = StepDefaults.Create(StepType.KeyTap);
            custom.Key = "F7";
            custom.Modifiers = new List<string> { "LeftCtrl", "LeftAlt" };
            var customDoc = new ScriptDocument { Name = "我的脚本", Steps = { custom }, LoopCount = 7 };
            string customDir = Path.Combine(temp, "upgrade-case");
            var upgradeRepo = new ScriptRepository(customDir);
            Directory.CreateDirectory(upgradeRepo.ScriptsDirectory);
            string customPath = Path.Combine(upgradeRepo.ScriptsDirectory, "my-custom.kfscript.json");
            File.WriteAllText(customPath, ScriptJson.Serialize(customDoc));
            var upgradeLoaded = upgradeRepo.EnsureAndLoad();
            AssertEqual(1, upgradeLoaded.Records.Count, "已有脚本的数据目录不应被塞入新示例");
            AssertEqual("我的脚本", upgradeLoaded.Records[0].Document.Name, "升级时已有脚本内容保留");
            AssertEqual(7, upgradeLoaded.Records[0].Document.LoopCount, "升级时自定义循环设置保留");
            AssertEqual("LeftCtrl,LeftAlt", string.Join(",", upgradeLoaded.Records[0].Document.Steps[0].Modifiers ?? new List<string>()), "升级时组合键保留");

            // Native KeyFlow export/import round trip (not the removed legacy format).
            string exportPath = Path.Combine(temp, "exported-script.kfscript.json");
            var exportDoc = new ScriptDocument
            {
                Name = "导出后重新导入",
                LoopCount = 4,
                Steps = new List<ScriptStep>
                {
                    new() { Type = StepType.KeyTap, Key = "F12", HoldMs = 33, DelayAfterMs = 120, Modifiers = new List<string> { "LeftCtrl", "LeftShift" } },
                    StepDefaults.Create(StepType.MouseWheel)
                }
            };
            File.WriteAllText(exportPath, ScriptJson.Serialize(exportDoc));
            var parsedExport = ScriptJson.Deserialize(File.ReadAllText(exportPath));
            AssertEqual("F12", parsedExport.Steps[0].Key, "导出文件主键正确");
            AssertEqual("LeftCtrl,LeftShift", string.Join(",", parsedExport.Steps[0].Modifiers ?? new List<string>()), "导出文件修饰键正确");

            var importedRecord = repo.ImportFromFile(exportPath);
            string importedPath = importedRecord.FilePath;
            Assert(importedPath.StartsWith(Path.GetFullPath(temp), StringComparison.OrdinalIgnoreCase), "导入文件应留在数据目录");
            var imported = ScriptJson.Deserialize(TextFileReader.ReadAllText(importedPath));
            AssertEqual(2, imported.Steps.Count, "导入后的动作数");
            AssertEqual("导出后重新导入", imported.Name, "导入后的名称");
            AssertEqual("LeftCtrl,LeftShift", string.Join(",", imported.Steps[0].Modifiers ?? new List<string>()), "导入后组合键保留");

            imported.Name = "修改后的名称";
            repo.SaveDocument(importedPath, imported);
            AssertEqual("修改后的名称", ScriptJson.Deserialize(File.ReadAllText(importedPath)).Name, "保存后重新读取");
            Assert(!File.Exists(importedPath + ".tmp"), "临时文件应清理");

            var again = repo.EnsureAndLoad();
            AssertEqual(4, again.Records.Count, "再次加载不应重复生成示例");
            Assert(again.Records.Any(r => r.Document.Name == "修改后的名称"), "再次加载保留用户修改");

            bool badImportThrew = false;
            try
            {
                string badPath = Path.Combine(temp, "old-legacy.txt");
                File.WriteAllText(badPath, "动作_1={\n{\"按键\",\"Q,0.2\"},\n}\n重复动作(\"动作_1\",1,\"0\",\"0\",\"0\",10)");
                repo.ImportFromFile(badPath);
            }
            catch (ScriptFormatException) { badImportThrew = true; }
            Assert(badImportThrew, "导入现在只接受 KeyFlow JSON，旧格式文本会被明确拒绝");

            bool rejected = false;
            try { repo.SaveDocument(Path.Combine(root, "outside-test.json"), imported); }
            catch (InvalidOperationException) { rejected = true; }
            Assert(rejected, "不得向脚本目录之外保存");
        }
        finally
        {
            DeleteTempUnderWorkspace(temp);
        }
        return Task.CompletedTask;
    }

    private static async Task RunnerOrderTests()
    {
        var backend = new MockBackend();
        var doc = new ScriptDocument
        {
            LoopCount = 2,
            LoopIntervalMs = 12,
            Steps = new List<ScriptStep>
            {
                new() { Type = StepType.KeyTap, Key = "W", HoldMs = 12, DelayAfterMs = 8 },
                new() { Type = StepType.MouseClick, Button = MouseButton.Left, Coordinate = CoordinateMode.Current, HoldMs = 5, Clicks = 2, ClickIntervalMs = 8, DelayAfterMs = 4 },
                new() { Type = StepType.Delay, DelayAfterMs = 10 },
                new() { Type = StepType.MouseWheel, ScrollNotches = 2, DelayAfterMs = 0 }
            }
        };
        var runner = new ScriptRunner(backend);
        var sw = Stopwatch.StartNew();
        var result = await runner.RunAsync(doc);
        sw.Stop();

        Assert(!result.WasCancelled, "正常完成不应被标记为取消");
        AssertEqual(2L, result.CompletedLoops, "完成循环数");
        AssertEqual(8L, result.ExecutedSteps, "执行动作总数");
        AssertEqual(RunnerPhase.Completed, runner.Phase, "结束阶段");
        string expected = string.Join(",", new[]
        {
            "KD:W", "KU:W", "MD:L", "MU:L", "MD:L", "MU:L", "MW:2",
            "KD:W", "KU:W", "MD:L", "MU:L", "MD:L", "MU:L", "MW:2"
        });
        AssertEqual(expected, string.Join(",", backend.Events.Select(e => e.Tag)), "后端事件顺序");
        Assert(backend.Events.All(e => !e.Tag.StartsWith("MR:")), "当前位置点击不应移动鼠标");
        Assert(backend.IsBalanced, "所有按键/鼠标状态必须平衡");

        // Per loop: 12+8 + (5 + 8 + 5 + 4) + 10 + 0 = 52 ms; two loops + 12 ms loop gap = 116 ms.
        Assert(sw.ElapsedMilliseconds >= 105, $"总耗时过短：{sw.ElapsedMilliseconds} ms");
        var events = backend.Events;
        int firstWheel = events.FindIndex(e => e.Tag == "MW:2");
        int secondKeyDown = events.FindIndex(e => e.Tag == "KD:W" && events.IndexOf(e) > firstWheel);
        Assert(firstWheel >= 0 && secondKeyDown > firstWheel, "应存在两轮事件");
        double loopGapMs = (events[secondKeyDown].AtMs - events[firstWheel].AtMs);
        Assert(loopGapMs >= 10, $"循环间隔过短：{loopGapMs:0.0} ms");
    }

    private static async Task RunnerCancellationTests()
    {
        var backend = new MockBackend();
        var doc = new ScriptDocument
        {
            LoopCount = 1,
            Steps = new List<ScriptStep>
            {
                new() { Type = StepType.KeyDown, Key = "W", DelayAfterMs = 0 },
                new() { Type = StepType.MouseDown, Button = MouseButton.Right, Coordinate = CoordinateMode.Current, DelayAfterMs = 0 },
                new() { Type = StepType.Delay, DelayAfterMs = 5000 }
            }
        };
        var runner = new ScriptRunner(backend);
        using var cts = new CancellationTokenSource();
        var runTask = runner.RunAsync(doc, cancellationToken: cts.Token);
        await WaitUntil(() => backend.Events.Count >= 2, 1500);
        await Task.Delay(30);
        cts.Cancel();
        var result = await runTask.WaitAsync(TimeSpan.FromSeconds(2));

        Assert(result.WasCancelled, "应报告取消");
        AssertEqual(0L, result.CompletedLoops, "中断的循环不计为完成");
        AssertEqual(RunnerPhase.Cancelled, runner.Phase, "阶段应为 Cancelled");
        Assert(backend.IsBalanced, "取消后状态必须平衡：" + string.Join(",", backend.Events.Select(e => e.Tag)));
        Assert(backend.Events.Any(e => e.Tag == "KU:W"), "必须释放 W");
        Assert(backend.Events.Any(e => e.Tag == "MU:R"), "必须释放鼠标右键");
        Assert(runner.CleanupError is null, "清理不应出错");
        Assert(backend.Events.Count < 20, "取消后不应继续大量输入");
    }

    private static async Task RunnerInfiniteTests()
    {
        var backend = new MockBackend();
        var doc = new ScriptDocument
        {
            LoopCount = 0,
            Steps = new List<ScriptStep>
            {
                new() { Type = StepType.MouseClick, Button = MouseButton.Left, Coordinate = CoordinateMode.Current, HoldMs = 3, Clicks = 1, DelayAfterMs = 3 }
            }
        };
        var runner = new ScriptRunner(backend);
        using var cts = new CancellationTokenSource();
        var task = runner.RunAsync(doc, cancellationToken: cts.Token);
        await Task.Delay(100);
        cts.Cancel();
        var result = await task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert(result.WasCancelled, "无限循环应通过取消退出");
        Assert(result.CompletedLoops >= 2, $"取消前应已完成若干轮：{result.CompletedLoops}");
        Assert(backend.IsBalanced, "无限循环停止后状态必须平衡");
        AssertEqual(RunnerPhase.Cancelled, runner.Phase, "阶段应为 Cancelled");
    }

    private static async Task RunnerFaultTests()
    {
        var backend = new MockBackend { ThrowOnTag = "KD:Q" };
        var doc = new ScriptDocument
        {
            LoopCount = 1,
            Steps = new List<ScriptStep>
            {
                new() { Type = StepType.KeyDown, Key = "W", DelayAfterMs = 0 },
                new() { Type = StepType.KeyTap, Key = "Q", HoldMs = 5, DelayAfterMs = 0 }
            }
        };
        var runner = new ScriptRunner(backend);
        bool threw = false;
        try { await runner.RunAsync(doc); }
        catch (InvalidOperationException) { threw = true; }
        Assert(threw, "模拟后端异常应向上抛出");
        AssertEqual(RunnerPhase.Faulted, runner.Phase, "阶段应为 Faulted");
        Assert(backend.IsBalanced, "异常后应释放已按下的 W");
        Assert(backend.Events.Any(e => e.Tag == "KU:W"), "应尝试释放 W");
        Assert(runner.CleanupError is null, "清理不应出错");
    }

    private static async Task RunnerStartDelayTests()
    {
        var backend = new MockBackend();
        var doc = new ScriptDocument
        {
            LoopCount = 1,
            Steps = { new ScriptStep { Type = StepType.KeyTap, Key = "A", HoldMs = 3, DelayAfterMs = 0 } }
        };
        var runner = new ScriptRunner(backend);
        var sw = Stopwatch.StartNew();
        var result = await runner.RunAsync(doc, new RunOptions { StartDelayMs = 70 });
        sw.Stop();
        Assert(!result.WasCancelled && result.CompletedLoops == 1, "带启动延迟仍应完成");
        Assert(sw.ElapsedMilliseconds >= 65, $"启动延迟未生效：{sw.ElapsedMilliseconds} ms");
        AssertEqual("KD:A,KU:A", string.Join(",", backend.Events.Select(e => e.Tag)), "启动延迟后正常发送");

        var backend2 = new MockBackend();
        var runner2 = new ScriptRunner(backend2);
        using var cts = new CancellationTokenSource();
        var task = runner2.RunAsync(doc, new RunOptions { StartDelayMs = 5000 }, cts.Token);
        await Task.Delay(30);
        cts.Cancel();
        var cancelled = await task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert(cancelled.WasCancelled, "启动延迟期间可取消");
        AssertEqual(0, backend2.Events.Count, "启动延迟期间取消不应发送输入");
        AssertEqual(RunnerPhase.Cancelled, runner2.Phase, "取消后的阶段");
    }

    private static async Task RunnerChordTests()
    {
        var backend = new MockBackend();
        var doc = new ScriptDocument
        {
            LoopCount = 1,
            Steps = new List<ScriptStep>
            {
                new() { Type = StepType.KeyTap, Key = "Q", HoldMs = 8, DelayAfterMs = 4, Modifiers = new List<string> { "Shift", "Ctrl" } },
                new() { Type = StepType.KeyDown, Key = "S", DelayAfterMs = 0, Modifiers = new List<string> { "LeftAlt" } },
                new() { Type = StepType.KeyUp, Key = "S", DelayAfterMs = 0, Modifiers = new List<string> { "LeftAlt" } }
            }
        };
        var runner = new ScriptRunner(backend);
        var result = await runner.RunAsync(doc);
        Assert(!result.WasCancelled && result.CompletedLoops == 1, "组合键脚本正常完成");
        AssertEqual(
            "KD:LeftCtrl,KD:LeftShift,KD:Q,KU:Q,KU:LeftShift,KU:LeftCtrl,KD:LeftAlt,KD:S,KU:S,KU:LeftAlt",
            string.Join(",", backend.Events.Select(e => e.Tag)), "组合键按下顺序与逆序释放");
        Assert(backend.IsBalanced, "组合键执行后状态必须平衡");

        var backend2 = new MockBackend();
        var doc2 = new ScriptDocument
        {
            LoopCount = 1,
            Steps = { new ScriptStep { Type = StepType.KeyTap, Key = "Q", HoldMs = 500, DelayAfterMs = 0, Modifiers = new List<string> { "Ctrl" } } }
        };
        using var cts = new CancellationTokenSource();
        var runTask = new ScriptRunner(backend2).RunAsync(doc2, cancellationToken: cts.Token);
        await WaitUntil(() => backend2.Events.Count >= 2, 1500); // Ctrl down and Q down have been received
        await Task.Delay(30);
        cts.Cancel();
        var cancelled = await runTask.WaitAsync(TimeSpan.FromSeconds(2));
        Assert(cancelled.WasCancelled, "组合键按住期间可以取消");
        Assert(backend2.IsBalanced, "取消组合键后 Ctrl 和主键都应释放：" + string.Join(",", backend2.Events.Select(e => e.Tag)));
        AssertEqual("KD:LeftCtrl,KD:Q,KU:Q,KU:LeftCtrl", string.Join(",", backend2.Events.Select(e => e.Tag)), "取消时逆序释放");
    }

    private static Task TextReaderTests()
    {
        string root = FindWorkspaceRoot();
        string temp = Path.Combine(root, "tests", ".tmp", "text-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string p1 = Path.Combine(temp, "utf8.txt");
            File.WriteAllText(p1, "中文脚本", new UTF8Encoding(true));
            AssertEqual("中文脚本", TextFileReader.ReadAllText(p1), "UTF-8 BOM");
            string p2 = Path.Combine(temp, "gbk.txt");
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            File.WriteAllBytes(p2, Encoding.GetEncoding(936).GetBytes("编码回退"));
            AssertEqual("编码回退", TextFileReader.ReadAllText(p2), "GBK 回退");
            string p3 = Path.Combine(temp, "utf16.txt");
            File.WriteAllText(p3, "十六位", Encoding.Unicode);
            AssertEqual("十六位", TextFileReader.ReadAllText(p3), "UTF-16");
        }
        finally { DeleteTempUnderWorkspace(temp); }
        return Task.CompletedTask;
    }

    private static string FindWorkspaceRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "KeyFlow.sln")) && Directory.Exists(Path.Combine(dir.FullName, "src")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("无法定位工作区根目录");
    }

    private static void DeleteTempUnderWorkspace(string path)
    {
        string root = FindWorkspaceRoot();
        string allowed = Path.Combine(root, "tests", ".tmp") + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(path);
        if (!full.StartsWith(allowed, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("拒绝清理工作区临时目录之外的路径：" + full);
        if (Directory.Exists(full))
            Directory.Delete(full, recursive: true);
    }

    private static async Task WaitUntil(Func<bool> condition, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > timeoutMs)
                throw new TimeoutException("等待条件超时");
            await Task.Delay(5);
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void AssertEqual<T>(T expected, T actual, string what)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{what}：期望 [{expected}]，实际 [{actual}]");
    }

    private static void AssertThrows(Action action, string what)
    {
        try { action(); }
        catch { return; }
        throw new Exception($"{what}：应抛出异常");
    }
}

internal sealed record MockEvent(string Tag, long AtMs);

internal sealed class MockBackend : IInputBackend
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<string> _downKeys = new();
    private readonly HashSet<MouseButton> _downButtons = new();

    public List<MockEvent> Events { get; } = new();
    public string? ThrowOnTag { get; set; }
    public string Id => "mock";

    public bool IsBalanced => _downKeys.Count == 0 && _downButtons.Count == 0;

    private void Record(string tag, Action? apply = null)
    {
        if (ThrowOnTag == tag)
            throw new InvalidOperationException("模拟后端故障：" + tag);
        apply?.Invoke();
        Events.Add(new MockEvent(tag, _clock.ElapsedMilliseconds));
    }

    public void KeyDown(KeyDefinition key) => Record("KD:" + key.Name, () => { if (!_downKeys.Contains(key.Name)) _downKeys.Add(key.Name); });
    public void KeyUp(KeyDefinition key) => Record("KU:" + key.Name, () => _downKeys.Remove(key.Name));
    public void MouseMove(CoordinateMode mode, int x, int y) => Record($"MR:{mode}:{x}:{y}");
    public void MouseButtonDown(MouseButton button) => Record("MD:" + Short(button), () => _downButtons.Add(button));
    public void MouseButtonUp(MouseButton button) => Record("MU:" + Short(button), () => _downButtons.Remove(button));
    public void MouseWheel(int notches) => Record("MW:" + notches);

    private static string Short(MouseButton b) => b switch
    {
        MouseButton.Left => "L", MouseButton.Right => "R", MouseButton.Middle => "M",
        MouseButton.X1 => "X1", MouseButton.X2 => "X2", _ => b.ToString()
    };

    public void Dispose() { }
}
