using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using KeyFlow.Core;
using KeyFlow.Core.Input;

namespace KeyFlow.InputProbe;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var options = ProbeOptions.Parse(args);
        using var form = new ProbeForm(options);
        Application.Run(form);
        return form.ExitCode;
    }
}

internal sealed class ProbeOptions
{
    public string? LogPath { get; private set; }
    public int ExitAfterMs { get; private set; } = 2000;
    public bool NoInject { get; private set; }
    public string Mode { get; private set; } = "seq";

    public static ProbeOptions Parse(string[] args)
    {
        var o = new ProbeOptions();
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--log" && i + 1 < args.Length) o.LogPath = Path.GetFullPath(args[++i]);
            else if (args[i] == "--exit-after" && i + 1 < args.Length && int.TryParse(args[++i], out int ms))
                o.ExitAfterMs = Math.Clamp(ms, 1000, 30000);
            else if (args[i] == "--no-inject") o.NoInject = true;
            else if (args[i] == "--mode" && i + 1 < args.Length)
            {
                string mode = args[++i].ToLowerInvariant();
                if (mode is "raw" or "di" or "seq" or "both") o.Mode = mode == "both" ? "seq" : mode;
            }
        }
        return o;
    }
}

internal sealed class ProbeForm : Form
{
    private readonly ProbeOptions _options;
    private readonly ListBox _eventList;
    private readonly Label _summary;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private readonly StringBuilder _log = new();
    private readonly List<string> _events = new();
    private RawInputDevice? _rawInput;
    private DirectInputKeyboard? _directInput;
    private string _rawStatus = "Raw Input：等待初始化";
    private string _diStatus = "DirectInput：等待初始化";
    private bool _rawF6Down, _rawF6Up, _diF6Down, _diF6Up;
    private int _rawEventCount, _diEventCount;
    private bool _injecting;
    private bool _started;
    private string _phase = "init";
    private bool _testRaw, _testDi;
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public int ExitCode { get; private set; } = 2;

    public ProbeForm(ProbeOptions options)
    {
        _options = options;
        Text = "KeyFlow 输入兼容性探针（仅 F6 安全按键）";
        Width = 1080;
        Height = 680;
        MinimumSize = new Size(900, 540);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(15, 21, 32);
        ForeColor = Color.FromArgb(237, 243, 252);
        Font = new Font("Microsoft YaHei UI", 9.5f);
        KeyPreview = false;

        var title = new Label
        {
            Text = "输入兼容性探针",
            Font = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold),
            ForeColor = Color.FromArgb(237, 243, 252),
            AutoSize = true,
            Location = new Point(24, 20)
        };
        var desc = new Label
        {
            Text = "本探针分阶段发送无副作用的 F6，分别由 Raw Input 与 DirectInput 8 检测捕获情况。\r\n用来观察用户层 SendInput 在两类游戏输入接口下的表现，不会触发 KeyFlow 的连点脚本。",
            ForeColor = Color.FromArgb(168, 181, 203),
            AutoSize = false,
            Size = new Size(1010, 48),
            Location = new Point(26, 62)
        };
        _summary = new Label
        {
            Text = "准备中…",
            ForeColor = Color.FromArgb(255, 192, 105),
            AutoSize = false,
            Size = new Size(1010, 54),
            Location = new Point(26, 116)
        };
        _eventList = new ListBox
        {
            Location = new Point(26, 180),
            Size = new Size(1010, 420),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
            BackColor = Color.FromArgb(10, 16, 26),
            ForeColor = Color.FromArgb(205, 218, 238),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Cascadia Mono", 9f),
            IntegralHeight = false
        };
        Controls.AddRange(new Control[] { title, desc, _summary, _eventList });
        _pollTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _pollTimer.Tick += PollDirectInput;
        Shown += OnShown;
        FormClosing += (_, _) => Shutdown();
        Activated += (_, _) => _directInput?.TryReacquire();
    }

    private async void OnShown(object? sender, EventArgs e)
    {
        if (_started) return;
        _started = true;
        BringToFront();
        Activate();
        RawInputDevice.SetForeground(Handle);
        Append("探针已启动，窗口已前置；将分阶段发送 F6 测试按键（按下 70 ms 后松开）。");
        if (_options.NoInject)
        {
            _summary.Text = "只读探测模式：不注入按键。";
            _summary.ForeColor = Color.FromArgb(168, 181, 203);
            return;
        }
        bool runRaw = _options.Mode is "seq" or "raw";
        bool runDi = _options.Mode is "seq" or "di";
        _testRaw = runRaw;
        _testDi = runDi;

        if (runRaw)
        {
            InitializeRawInput();
            _phase = "raw";
            await Task.Delay(700);
            RawInputDevice.SetForeground(Handle);
            await InjectSafeKeyAsync("第一发 F6：Raw Input 检测阶段");
            await Task.Delay(650);
            Append($"RAW 阶段：F6 Down={Yes(_rawF6Down)}，Up={Yes(_rawF6Up)}，原始键盘事件 {_rawEventCount} 个。");
            _rawInput?.Dispose();
            _rawInput = null;
        }

        if (runDi)
        {
            // DirectInput 8 takes over the process's raw keyboard registration internally,
            // so test it in a separate phase after the Raw Input phase has been measured.
            InitializeDirectInput();
            _phase = "di";
            _pollTimer.Start();
            await Task.Delay(450);
            RawInputDevice.SetForeground(Handle);
            await Task.Delay(250);
            await InjectSafeKeyAsync("第二发 F6：DirectInput 8 检测阶段");
            await Task.Delay(650);
            Append($"DINPUT 阶段：F6 Down={Yes(_diF6Down)}，Up={Yes(_diF6Up)}，状态边沿 {_diEventCount} 个。");
        }
        Complete();
    }

    private void InitializeRawInput()
    {
        try
        {
            _rawInput = new RawInputDevice(this, Handle, OnRawKey);
            _rawStatus = "Raw Input：已注册键盘与鼠标";
            Append("Raw Input 已注册（RIDEV_INPUTSINK，键盘 + 鼠标）。");
        }
        catch (Exception ex)
        {
            _rawStatus = "Raw Input：初始化失败 " + ex.Message;
            Append("Raw Input 初始化失败：" + ex.Message);
        }

    }

    private void InitializeDirectInput()
    {
        try
        {
            _directInput = DirectInputKeyboard.Create(Handle);
            _diStatus = "DirectInput 8：已创建设备";
            Append("DirectInput 8 键盘设备已创建，尝试 Acquire…");
            int hr = _directInput.Acquire();
            Append(hr == 0 ? "DirectInput 8 Acquire 成功（后台 + 非独占）。" : $"DirectInput 8 Acquire 返回 HRESULT=0x{hr:X8}（仍会轮询状态）。");
        }
        catch (Exception ex)
        {
            _diStatus = "DirectInput 8：不可用 " + ex.Message;
            Append("DirectInput 8 初始化失败：" + ex.Message);
        }
    }

    private async Task InjectSafeKeyAsync(string phaseLabel)
    {
        _injecting = true;
        _summary.Text = phaseLabel + "\r\n正在通过 SendInput 扫描码通道发送 F6（按下 → 70 ms → 松开）…";
        _summary.ForeColor = Color.FromArgb(115, 155, 255);
        RawInputDevice.SetForeground(Handle);
        try
        {
            using var backend = new SendInputBackend();
            var key = KeyCatalog.Resolve("F6");
            Append("INJECT  F6 down via SendInputBackend");
            backend.KeyDown(key);
            await Task.Delay(70);
            backend.KeyUp(key);
            Append("INJECT  F6 up via SendInputBackend");
        }
        catch (Exception ex)
        {
            Append("INJECT 失败：" + ex.Message);
            _summary.Text = "SendInput 发送失败：" + ex.Message;
            _summary.ForeColor = Color.FromArgb(255, 115, 139);
        }
        finally
        {
            _injecting = false;
        }
    }

    private void OnRawKey(RawKeyEvent ev)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action<RawKeyEvent>(OnRawKey), ev);
            return;
        }
        _rawEventCount++;
        string keyName = ev.KeyName ?? $"scan 0x{ev.MakeCode:X2}";
        Append($"RAW   {(ev.IsDown ? "DOWN" : "UP  ")} {keyName}  vk=0x{ev.VirtualKey:X2} flags=0x{ev.Flags:X2}" + (_injecting ? "  ← while injecting" : ""));
        if (_phase == "raw" && ev.MakeCode == 0x40 && !ev.IsExtended)
        {
            if (ev.IsDown) _rawF6Down = true;
            else _rawF6Up = true;
        }
    }

    private void PollDirectInput(object? sender, EventArgs e)
    {
        if (_directInput is null) return;
        try
        {
            var edges = _directInput.PollChanges();
            foreach (var edge in edges)
            {
                _diEventCount++;
                Append($"DINPUT {(edge.Down ? "DOWN" : "UP  ")} {edge.Name}" + (_injecting ? "  ← while injecting" : ""));
                if (edge.ScanCode == 0x40)
                {
                    if (edge.Down) _diF6Down = true;
                    else _diF6Up = true;
                }
            }
        }
        catch (Exception ex)
        {
            Append("DirectInput 轮询异常：" + ex.Message);
            _diStatus = "DirectInput 8：轮询异常";
            _pollTimer.Stop();
        }
    }

    private void Complete()
    {
        _pollTimer.Stop();
        bool rawOk = _testRaw && _rawF6Down && _rawF6Up;
        bool diOk = _testDi && _diF6Down && _diF6Up;
        bool allOk = (!_testRaw || rawOk) && (!_testDi || diOk);
        ExitCode = allOk ? 0 : 2;
        Append("");
        Append("===== 探针结果 =====");
        string rawLine = !_testRaw ? "未测试" : (rawOk ? "已完整捕获 Down/Up" : "未完整捕获");
        string diLine = !_testDi ? "未测试" : (diOk ? "已完整捕获 Down/Up" : "未完整捕获");
        if (_testRaw)
            Append($"Raw Input 捕获 F6 Down/Up：{(_rawF6Down ? "是" : "否")} / {(_rawF6Up ? "是" : "否")}（共 {_rawEventCount} 个原始键盘事件）");
        if (_testDi)
            Append($"DirectInput 8 捕获 F6 Down/Up：{(_diF6Down ? "是" : "否")} / {(_diF6Up ? "是" : "否")}（共 {_diEventCount} 个状态边沿）");
        _summary.Text = $"Raw Input：{rawLine}　|　DirectInput 8：{diLine}\r\n" +
                        $"阶段结果：{(_testRaw ? (_rawF6Down ? "SendInput 扫描码已进入 Raw Input" : "Raw Input 未收到 F6") : "Raw Input 仅观察")}；{(_testDi ? (diOk ? "DirectInput 8 也读取到按下/抬起" : "DirectInput 8 未完整读取 F6") : "DirectInput 仅观察")}";
        _summary.ForeColor = allOk ? Color.FromArgb(68, 215, 160) : Color.FromArgb(255, 192, 105);
        SaveLog();
        // Keep the window visible briefly so its result can be inspected or captured.
        var closer = new System.Windows.Forms.Timer { Interval = Math.Max(1200, _options.ExitAfterMs) };
        closer.Tick += (_, _) => { closer.Stop(); Close(); };
        closer.Start();
    }

    private static string Yes(bool value) => value ? "是" : "否";

    private void Append(string text)
    {
        string line = $"{_clock.Elapsed.TotalSeconds,6:0.000}s  {text}";
        _events.Add(line);
        _eventList.Items.Add(line);
        _eventList.TopIndex = Math.Max(0, _eventList.Items.Count - 1);
        _log.AppendLine(line);
        if (!string.IsNullOrEmpty(_options.LogPath))
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_options.LogPath)!);
                File.AppendAllText(_options.LogPath, line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { }
        }
    }

    private void SaveLog()
    {
        if (string.IsNullOrEmpty(_options.LogPath)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_options.LogPath)!);
            File.WriteAllText(_options.LogPath, _log.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    private void Shutdown()
    {
        _pollTimer.Stop();
        _rawInput?.Dispose();
        _directInput?.Dispose();
        SaveLog();
    }
}
