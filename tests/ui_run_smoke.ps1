param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$DataDir
)

# End-to-end run-control smoke test. The sandbox script only emits F7 (a harmless
# navigation key) and never moves the mouse or clicks anything. It verifies the
# real SendInput backend, UI Start/Stop, finite completion, cancellation and
# emergency release via the real application state machine.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class KeyFlowRunSmokeNative
{
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    public static long Find(uint targetPid, string title)
    {
        long found = 0;
        EnumWindows((h, l) => {
            uint pid; GetWindowThreadProcessId(h, out pid);
            if (pid == targetPid && IsWindowVisible(h)) {
                var sb = new StringBuilder(256); GetWindowText(h, sb, 256);
                if (sb.ToString() == title) found = h.ToInt64();
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@

$ae = [System.Windows.Automation.AutomationElement]
$ts = [System.Windows.Automation.TreeScope]
$ct = [System.Windows.Automation.ControlType]
function New-PropCond($prop, $value) { New-Object System.Windows.Automation.PropertyCondition($prop, $value) }
function Find-Button($root, $name) {
    $cond = New-Object System.Windows.Automation.AndCondition((New-PropCond $ae::ControlTypeProperty $ct::Button), (New-PropCond $ae::NameProperty $name))
    return $root.FindFirst($ts::Descendants, $cond)
}
function Invoke-Button($root, $name) {
    $b = Find-Button $root $name
    if (-not $b) { throw "Button not found: $name" }
    $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Get-Names($main) {
    return @($main.FindAll($ts::Descendants, (New-PropCond $ae::ControlTypeProperty $ct::Text)) | ForEach-Object { $_.Current.Name })
}
function Assert-True($condition, [string]$message) {
    if (-not $condition) { throw "ASSERT FAILED: $message" }
}
function Wait-ForText($main, [string]$text, [int]$timeoutMs = 6000) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        if ((Get-Names $main) -contains $text) { return $true }
        Start-Sleep -Milliseconds 80
    }
    return $false
}
function Wait-Until([scriptblock]$condition, [int]$timeoutMs = 6000) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Get-VisibleNumberEdits($main) {
    $edits = @($main.FindAll($ts::Descendants, (New-PropCond $ae::AutomationIdProperty 'Editor')))
    return @($edits | Where-Object { -not $_.Current.IsOffscreen })
}
function Get-TitleEdit($main) {
    return @($main.FindAll($ts::Descendants, (New-PropCond $ae::ControlTypeProperty $ct::Edit)) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.AutomationId -ne 'Editor' })[0]
}

if (Test-Path $DataDir) { Remove-Item -LiteralPath $DataDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path (Join-Path $DataDir 'scripts') | Out-Null
$scriptPath = Join-Path $DataDir 'scripts\runtime-safety.kfscript.json'
$doc = [ordered]@{
    formatVersion = 1
    name = '运行自检 · 仅 F7 安全按键'
    description = '测试运行控制用：只发送 F7，不移动鼠标，不点击。'
    loopCount = 1
    loopIntervalMs = 30
    steps = @([ordered]@{ type = 'keyTap'; key = 'F7'; holdMs = 25; delayAfterMs = 30 })
}
[IO.File]::WriteAllText($scriptPath, ($doc | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))
$settings = [ordered]@{ engine = 'sendInput'; startHotkey = 'F8'; stopHotkey = 'F9'; uiStartDelayMs = 0; lastScriptFile = 'runtime-safety.kfscript.json' }
[IO.File]::WriteAllText((Join-Path $DataDir 'settings.json'), ($settings | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))

$proc = Start-Process -FilePath $Exe -ArgumentList @('--data-dir', ('"' + $DataDir + '"')) -PassThru
try {
    $handle = 0
    for ($i = 0; $i -lt 80 -and $handle -eq 0; $i++) {
        Start-Sleep -Milliseconds 150
        $handle = [KeyFlowRunSmokeNative]::Find([uint32]$proc.Id, 'KeyFlow 键流自动按键')
    }
    Assert-True ($handle -ne 0) 'main window appears'
    [KeyFlowRunSmokeNative]::SetForegroundWindow([IntPtr]$handle) | Out-Null
    Start-Sleep -Milliseconds 650
    $main = $ae::FromHandle([IntPtr]$handle)
    $names = Get-Names $main
    Assert-True ($names -contains '运行自检 · 仅 F7 安全按键') 'safety test script is selected'
    Assert-True ($names -contains '待机') 'starts in idle state'
    Assert-True ($names -contains '已就绪 · 标准权限') 'standard SendInput engine is ready'
    Write-Host '[PASS] app loads isolated F7-only safety script and is idle'

    # 1) Finite run via the real Start button.
    Invoke-Button $main '开始  F8'
    $done = Wait-ForText $main '已完成' 6000
    $names = Get-Names $main
    Assert-True $done ("finite run completes via UI Start (names sample: " + (($names | Where-Object { $_ -match '完成|失败|停止|待机|运行' }) -join ', ') + ")")
    Assert-True (($names -join '|') -match '已完成 1 轮 · 1 个动作') 'completion footer reports 1 loop and 1 action'
    Write-Host '[PASS] real SendInput F7 run completes one loop and reports success'

    # 2) Infinite run via Start, then cancellation via Stop.
    $numbers = Get-VisibleNumberEdits $main
    $numbers[0].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('0')
    Start-Sleep -Milliseconds 120
    (Get-TitleEdit $main).SetFocus()
    Start-Sleep -Milliseconds 650
    $saved = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($saved.loopCount -eq 0) 'loop count changed to 0 (infinite)'

    [KeyFlowRunSmokeNative]::SetForegroundWindow([IntPtr]$handle) | Out-Null
    Invoke-Button $main '开始  F8'
    $running = Wait-ForText $main '运行中' 4000
    Assert-True $running 'infinite run reaches Running state'
    Start-Sleep -Milliseconds 300
    $names = Get-Names $main
    Assert-True ($names -contains '停止  F9') 'stop button is visible during run'
    Invoke-Button $main '停止  F9'
    $stopped = Wait-ForText $main '已停止' 5000
    $names = Get-Names $main
    Assert-True $stopped ("infinite run stops via UI Stop (status names: " + (($names | Where-Object { $_ -match '完成|失败|停止|待机|运行|准备' }) -join ', ') + ")")
    Assert-True (($names -join '|') -match '按住的键已释放') 'stop footer confirms pressed keys were released'
    Write-Host '[PASS] infinite loop is cancelled through the real Stop button and releases held keys'

    # 3) Finite run again after cancellation (state machine is reusable).
    $numbers = Get-VisibleNumberEdits $main
    $numbers[0].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('2')
    Start-Sleep -Milliseconds 120
    (Get-TitleEdit $main).SetFocus()
    Start-Sleep -Milliseconds 600
    Invoke-Button $main '开始  F8'
    $done2 = Wait-ForText $main '已完成' 6000
    $names = Get-Names $main
    Assert-True $done2 'second finite run completes after a stopped run'
    Assert-True (($names -join '|') -match '已完成 2 轮 · 2 个动作') 'second completion reports 2 loops and 2 actions'
    Write-Host '[PASS] app can run again after cancellation and reports 2 loops / 2 actions'

    # 4) Global hotkeys F8/F9: start an infinite loop and stop it using real key events.
    $numbers = Get-VisibleNumberEdits $main
    $numbers[0].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('0')
    Start-Sleep -Milliseconds 120
    (Get-TitleEdit $main).SetFocus()
    Start-Sleep -Milliseconds 650
    [KeyFlowRunSmokeNative]::SetForegroundWindow([IntPtr]$handle) | Out-Null
    Start-Sleep -Milliseconds 250
    [System.Windows.Forms.SendKeys]::SendWait('{F8}')
    $hotkeyStarted = Wait-ForText $main '运行中' 5000
    Assert-True $hotkeyStarted 'global start hotkey F8 starts the infinite safety loop'
    Start-Sleep -Milliseconds 220
    [System.Windows.Forms.SendKeys]::SendWait('{F9}')
    $hotkeyStopped = Wait-ForText $main '已停止' 5000
    Assert-True $hotkeyStopped 'global stop hotkey F9 cancels the running safety loop'
    Write-Host '[PASS] global F8 start and F9 stop hotkeys work while the editor is focused'

    $logFile = Get-ChildItem -LiteralPath (Join-Path $DataDir 'logs') -Filter 'keyflow-*.log' | Select-Object -First 1
    $logText = Get-Content -LiteralPath $logFile.FullName -Raw -Encoding UTF8
    Assert-True ($logText -match '运行完成「运行自检 · 仅 F7 安全按键」 · 1 轮 · 1 个动作') 'log records first completion'
    Assert-True ($logText -match '已停止「运行自检 · 仅 F7 安全按键」') 'log records cancellation'
    Assert-True ($logText -match '运行完成「运行自检 · 仅 F7 安全按键」 · 2 轮 · 2 个动作') 'log records second completion'
    Assert-True (([regex]::Matches($logText, '开始运行「运行自检 · 仅 F7 安全按键」').Count) -eq 4) 'global hotkey started the fourth run'
    Assert-True ($logText -notmatch '\[错误\]') 'no error entries were logged during run tests'
    Write-Host '[PASS] logs record completion, cancellation and successful rerun without errors'

    Write-Host 'UI_RUN_SMOKE_OK'
}
finally {
    if ($proc -and -not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        if (-not $proc.WaitForExit(5000)) { $proc.Kill() }
    }
}
