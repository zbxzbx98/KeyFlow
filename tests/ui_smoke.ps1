param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$DataDir
)

# UI smoke test for the real KeyFlow WPF app. It never clicks "开始" and never
# executes the mouse/keyboard scripts. It edits only a disposable data directory.
# Requirements covered: new generic demos, insert-after-selection, number boxes,
# inspector bindings, modifier/combination capture, engine switching, autosave.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type @'
using System;
using System.Text;
using System.Runtime.InteropServices;

public static class KeyFlowUiSmokeNative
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
function Find-AllByType($root, $type) { return @($root.FindAll($ts::Descendants, (New-PropCond $ae::ControlTypeProperty $type))) }
function Find-Button($root, $name) {
    $cond = New-Object System.Windows.Automation.AndCondition((New-PropCond $ae::ControlTypeProperty $ct::Button), (New-PropCond $ae::NameProperty $name))
    return $root.FindFirst($ts::Descendants, $cond)
}
function Find-Text($root, $name) {
    $cond = New-Object System.Windows.Automation.AndCondition((New-PropCond $ae::ControlTypeProperty $ct::Text), (New-PropCond $ae::NameProperty $name))
    return $root.FindFirst($ts::Descendants, $cond)
}
function Find-ByAutomationId($root, $id) { return $root.FindFirst($ts::Descendants, (New-PropCond $ae::AutomationIdProperty $id)) }
function Invoke-Button($root, $name) {
    $b = Find-Button $root $name
    if (-not $b) { throw "Button not found: $name" }
    $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
}
function Assert-True($condition, [string]$message) { if (-not $condition) { throw "ASSERT FAILED: $message" } }
function Wait-Until([scriptblock]$condition, [int]$timeoutMs = 6000) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        if (& $condition) { return $true }
        Start-Sleep -Milliseconds 100
    }
    return $false
}
function Wait-ForText($main, [string]$text, [int]$timeoutMs = 5000) {
    return Wait-Until { $null -ne (Find-Text $main $text) } $timeoutMs
}
function Wait-Dialog([uint32]$processId, [string]$title, [int]$timeoutMs = 6000) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $timeoutMs) {
        $h = [KeyFlowUiSmokeNative]::Find($processId, $title)
        if ($h -ne 0) { return [IntPtr]$h }
        Start-Sleep -Milliseconds 100
    }
    return [IntPtr]::Zero
}
function Dismiss-MessageDialog([uint32]$processId, [string]$title) {
    $h = Wait-Dialog $processId $title 6000
    if ($h -eq [IntPtr]::Zero) { throw "Message dialog did not appear: $title" }
    $dialogRoot = $ae::FromHandle($h)
    $ok = Find-Button $dialogRoot '知道了'
    if (-not $ok) { throw "OK button not found in message dialog: $title" }
    $ok.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Assert-True (Wait-Until { [KeyFlowUiSmokeNative]::Find($processId, $title) -eq 0 } 3000) "message dialog closes: $title"
}
function Get-TextNames($main) {
    return @($main.FindAll($ts::Descendants, (New-PropCond $ae::ControlTypeProperty $ct::Text)) | ForEach-Object { $_.Current.Name })
}
function Get-VisibleNumberEdits($main) {
    $edits = @($main.FindAll($ts::Descendants, (New-PropCond $ae::AutomationIdProperty 'Editor')))
    return @($edits | Where-Object { -not $_.Current.IsOffscreen })
}
function Get-TitleEdit($main) {
    return @(Find-AllByType $main $ct::Edit | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.AutomationId -ne 'Editor' })[0]
}
function Select-ComboItem($root, $procCond, [string]$name) {
    $cond = New-Object System.Windows.Automation.AndCondition($procCond, (New-PropCond $ae::NameProperty $name), (New-PropCond $ae::ControlTypeProperty $ct::ListItem))
    $items = @($root.FindAll($ts::Descendants, $cond))
    foreach ($it in $items) {
        $patterns = @($it.GetSupportedPatterns() | ForEach-Object { $_.ProgrammaticName })
        if ($patterns -contains 'SelectionItemPatternIdentifiers.Pattern') {
            $it.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
            return $true
        }
    }
    return $false
}
function Select-ListText($main, [string]$text) {
    $t = Find-Text $main $text
    if (-not $t) { throw "List text not found: $text" }
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $cur = $t
    while ($cur -and $cur.Current.ControlType -ne $ct::ListItem) { $cur = $walker.GetParent($cur) }
    if (-not $cur) { throw "List item not found for: $text" }
    $cur.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

if (Test-Path $DataDir) { Remove-Item -LiteralPath $DataDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
$scriptPath = Join-Path $DataDir 'scripts\demo-01-keyboard.kfscript.json'
$proc = Start-Process -FilePath $Exe -ArgumentList @('--data-dir', ('"' + $DataDir + '"')) -PassThru
try {
    $handle = 0
    for ($i = 0; $i -lt 80 -and $handle -eq 0; $i++) {
        Start-Sleep -Milliseconds 150
        $handle = [KeyFlowUiSmokeNative]::Find([uint32]$proc.Id, 'KeyFlow 键流自动按键')
    }
    Assert-True ($handle -ne 0) 'main window appears'
    [KeyFlowUiSmokeNative]::SetForegroundWindow([IntPtr]$handle) | Out-Null
    $main = $ae::FromHandle([IntPtr]$handle)
    $root = $ae::RootElement
    $procCond = New-PropCond $ae::ProcessIdProperty $proc.Id
    Start-Sleep -Milliseconds 700

    $scriptNames = Get-TextNames $main
    Assert-True ($scriptNames -contains '01 · 键盘操作演示') 'new keyboard demo is listed'
    Assert-True ($scriptNames -contains '02 · 鼠标操作演示') 'new mouse demo is listed'
    Assert-True ($scriptNames -contains '03 · 循环与等待演示') 'new loop/wait demo is listed'
    Assert-True ($scriptNames -notcontains '操作_1（旧版导入）') 'old imported operation demo is gone'
    Assert-True ($scriptNames -contains '导入脚本') 'import button exists'
    Assert-True ($scriptNames -contains '导出脚本') 'export button exists'
    Write-Host '[PASS] generic demos are seeded; old demo set is gone; import and export buttons exist'

    # Default selected script is the keyboard demo. Its summaries show single keys,
    # Shift+W, Ctrl+Shift+F12 and explicit KeyDown/KeyUp steps.
    Assert-True ((Get-TextNames $main) -contains '01 · 键盘操作演示') 'keyboard demo selected by default'
    $titleEdit = Get-TitleEdit $main
    $titleValue = $titleEdit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    Assert-True ($titleValue -eq '01 · 键盘操作演示') "selected script title is shown in header (actual: $titleValue)"
    $texts = Get-TextNames $main
    Assert-True ($texts -contains '5 个动作 · 循环 3 次 · 轮间 350 ms · 单轮约 745 ms') 'header meta for keyboard demo'
    Assert-True ($texts -contains '按下 Q，保持 45 ms 后松开') 'single-key step summary'
    Assert-True ($texts -contains '按下 Shift + W，保持 45 ms 后松开') 'Shift+W summary'
    Assert-True ($texts -contains '按下 Ctrl + Shift + F12，保持 45 ms 后松开') 'Ctrl+Shift+F12 summary'
    Assert-True ($texts -contains '按住 Space 不松开') 'KeyDown summary'
    Assert-True ($texts -contains '松开 Space') 'KeyUp summary'
    Write-Host '[PASS] keyboard demo showcases single keys, modifier chords and key down/up'

    # Change loop count 3 -> 2 through the real NumberBox.
    $numEdits = Get-VisibleNumberEdits $main
    Assert-True ($numEdits.Count -ge 2) 'loop number boxes visible'
    $old = $numEdits[0].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    Assert-True ($old -eq '3') "loop count starts at 3 (actual: $old)"
    $numEdits[0].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('2')
    Start-Sleep -Milliseconds 150
    $numEdits[1].SetFocus()
    Start-Sleep -Milliseconds 700
    $saved = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($saved.loopCount -eq 2) "loopCount saved through NumberBox binding (actual: $($saved.loopCount))"
    Write-Host '[PASS] NumberBox edit commits to the script model and autosave JSON'

    # Add wheel while the first step is selected: it must go to index 1.
    $addBtn = Find-ByAutomationId $main 'AddStepButton'
    Assert-True ($null -ne $addBtn) 'AddStepButton exists'
    $addBtn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 550
    $wheelText = $root.FindFirst($ts::Descendants, (New-Object System.Windows.Automation.AndCondition($procCond, (New-PropCond $ae::ControlTypeProperty $ct::Text), (New-PropCond $ae::NameProperty '鼠标 · 滚轮'))))
    Assert-True ($null -ne $wheelText) 'add-action popup shows mouse wheel item'
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
    $p = $wheelText
    while ($p -and $p.Current.ControlType -ne $ct::Button) { $p = $walker.GetParent($p) }
    Assert-True ($null -ne $p) 'popup item maps to a button'
    $p.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 850
    $saved = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($saved.steps.Count -eq 6) "new action added (steps: $($saved.steps.Count))"
    Assert-True ($saved.steps[1].type -eq 'mouseWheel') "new action inserted after selected first step (actual index1: $($saved.steps[1].type))"
    Assert-True ($saved.steps[2].type -eq 'keyTap' -and $saved.steps[2].key -eq 'W') 'former Shift+W step shifted to index 2'
    Assert-True ($saved.steps[2].modifiers[0] -eq 'LeftShift') 'former Shift+W modifier preserved after insertion'
    Write-Host '[PASS] add-action inserts mouse-wheel step right after the selected action without damaging later steps'

    $texts = Get-TextNames $main
    Assert-True ($texts -contains '鼠标滚轮') 'timeline shows the new mouse-wheel step'
    Assert-True ($texts -contains '向上滚动 1 格') 'timeline shows wheel summary'

    # Inspector edits for the inserted wheel step (index 1).
    $numEdits = Get-VisibleNumberEdits $main
    Assert-True ($numEdits.Count -ge 4) 'inspector number boxes for wheel are visible'
    $numEdits[2].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('3')
    Start-Sleep -Milliseconds 150
    $numEdits[3].GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue('250')
    Start-Sleep -Milliseconds 150
    $titleEdit.SetFocus()
    Start-Sleep -Milliseconds 800
    $saved = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($saved.steps[1].scrollNotches -eq 3) "scrollNotches edit saved (actual: $($saved.steps[1].scrollNotches))"
    Assert-True ($saved.steps[1].delayAfterMs -eq 250) "delayAfterMs edit saved (actual: $($saved.steps[1].delayAfterMs))"
    $texts = Get-TextNames $main
    Assert-True ($texts -contains '向上滚动 3 格') 'summary updates after editing inspector'
    Assert-True ($texts -contains '后摇 250 ms') 'timing chip updates after editing inspector'
    Write-Host '[PASS] inspector edits update model, summary and autosave JSON'

    # Select the first keyboard step again, then capture a Ctrl+Shift+F12 chord.
    Select-ListText $main '按下 Q，保持 45 ms 后松开'
    Start-Sleep -Milliseconds 550
    $captureButton = Find-ByAutomationId $main 'CaptureKeyButton'
    Assert-True ($null -ne $captureButton) 'CaptureKeyButton is visible for keyboard step'
    [KeyFlowUiSmokeNative]::SetForegroundWindow([IntPtr]$handle) | Out-Null
    $captureButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Assert-True (Wait-ForText $main '等待按键…' 2500) 'capture overlay appears'
    Start-Sleep -Milliseconds 250
    [System.Windows.Forms.SendKeys]::SendWait('^+{F12}')
    $chordCaptured = Wait-Until {
        try {
            $doc = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
            return ($doc.steps[0].key -eq 'F12' -and (@($doc.steps[0].modifiers) -contains 'LeftCtrl') -and (@($doc.steps[0].modifiers) -contains 'LeftShift'))
        } catch { return $false }
    } 4000
    $saved = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True $chordCaptured ("captured chord written to first step (key=$($saved.steps[0].key), modifiers=$($saved.steps[0].modifiers -join ','))")
    Assert-True (Wait-Until { $null -eq (Find-Text $main '等待按键…') } 2000) 'capture overlay hides after chord release'
    $texts = Get-TextNames $main
    Assert-True ($texts -contains '按下 Ctrl + Shift + F12，保持 45 ms 后松开') 'timeline summary reflects captured chord'
    Write-Host '[PASS] reading a pressed chord captures Ctrl+Shift+F12 into key + modifiers'

    # Capture a single key (q) back into the same step. Modifiers must be cleared.
    $captureButton = Find-ByAutomationId $main 'CaptureKeyButton'
    Assert-True ($null -ne $captureButton) 'CaptureKeyButton still visible after chord capture'
    $captureButton.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Assert-True (Wait-ForText $main '等待按键…' 2500) 'second capture overlay appears'
    Start-Sleep -Milliseconds 250
    [System.Windows.Forms.SendKeys]::SendWait('q')
    $singleCaptured = Wait-Until {
        try {
            $doc = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
            return ($doc.steps[0].key -eq 'Q' -and ($null -eq $doc.steps[0].modifiers -or @($doc.steps[0].modifiers).Count -eq 0))
        } catch { return $false }
    } 4000
    $saved = Get-Content -LiteralPath $scriptPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True $singleCaptured ("single key capture clears modifiers (key=$($saved.steps[0].key), modifiers=$($saved.steps[0].modifiers -join ','))")
    Assert-True (Wait-Until { $null -eq (Find-Text $main '等待按键…') } 2000) 'capture overlay hides after single key'
    Write-Host '[PASS] reading a single key sets the main key and clears previous modifiers'

    # Export the current edited script through the real SaveFileDialog, then import that
    # file through the real OpenFileDialog. Both dialogs are driven with keyboard input.
    $exportPath = Join-Path (Split-Path $DataDir -Parent) ('ui-export-' + [Guid]::NewGuid().ToString('N') + '.kfscript.json')
    [KeyFlowUiSmokeNative]::SetForegroundWindow([IntPtr]$handle) | Out-Null
    Invoke-Button $main '导出脚本'
    $saveDialog = Wait-Dialog ([uint32]$proc.Id) '导出当前脚本' 6000
    Assert-True ($saveDialog -ne [IntPtr]::Zero) 'export SaveFileDialog opens'
    [KeyFlowUiSmokeNative]::SetForegroundWindow($saveDialog) | Out-Null
    Start-Sleep -Milliseconds 350
    [System.Windows.Forms.Clipboard]::SetText($exportPath)
    [System.Windows.Forms.SendKeys]::SendWait('%n')
    Start-Sleep -Milliseconds 180
    [System.Windows.Forms.SendKeys]::SendWait('^a')
    Start-Sleep -Milliseconds 100
    [System.Windows.Forms.SendKeys]::SendWait('^v')
    Start-Sleep -Milliseconds 220
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Assert-True (Wait-Until { Test-Path -LiteralPath $exportPath } 5000) 'exported script file is written by the UI'
    Dismiss-MessageDialog ([uint32]$proc.Id) '导出完成'
    $exported = Get-Content -LiteralPath $exportPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($exported.formatVersion -eq 1) 'exported file is a native KeyFlow script'
    Assert-True ($exported.name -eq '01 · 键盘操作演示') 'exported script keeps its name'
    Assert-True ($exported.loopCount -eq 2) 'exported script includes the edited loop count'
    Assert-True ($exported.steps.Count -eq 6) 'exported script includes the inserted action'
    Assert-True ($exported.steps[1].type -eq 'mouseWheel' -and $exported.steps[1].scrollNotches -eq 3) 'exported file includes inspector edits'
    Assert-True ($exported.steps[2].modifiers[0] -eq 'LeftShift') 'exported file keeps modifier chords'
    Write-Host '[PASS] export button writes a native, edited script through the real save dialog'

    [KeyFlowUiSmokeNative]::SetForegroundWindow([IntPtr]$handle) | Out-Null
    Invoke-Button $main '导入脚本'
    $openDialog = Wait-Dialog ([uint32]$proc.Id) '导入 KeyFlow 脚本' 6000
    Assert-True ($openDialog -ne [IntPtr]::Zero) 'import OpenFileDialog opens with the native script filter'
    [KeyFlowUiSmokeNative]::SetForegroundWindow($openDialog) | Out-Null
    Start-Sleep -Milliseconds 350
    [System.Windows.Forms.Clipboard]::SetText($exportPath)
    [System.Windows.Forms.SendKeys]::SendWait('%n')
    Start-Sleep -Milliseconds 180
    [System.Windows.Forms.SendKeys]::SendWait('^a')
    Start-Sleep -Milliseconds 100
    [System.Windows.Forms.SendKeys]::SendWait('^v')
    Start-Sleep -Milliseconds 220
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Dismiss-MessageDialog ([uint32]$proc.Id) '导入完成'
    $importedFile = Get-ChildItem -LiteralPath (Join-Path $DataDir 'scripts') -Filter 'import-*.kfscript.json' | Select-Object -First 1
    Assert-True ($null -ne $importedFile) 'import creates a new script in the library'
    $imported = Get-Content -LiteralPath $importedFile.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($imported.name -eq '01 · 键盘操作演示 (2)') "imported duplicate receives a unique name (actual: $($imported.name))"
    Assert-True ($imported.steps.Count -eq 6) 'imported script keeps all six steps'
    Assert-True ($imported.steps[1].type -eq 'mouseWheel' -and $imported.steps[1].scrollNotches -eq 3 -and $imported.steps[1].delayAfterMs -eq 250) 'imported script keeps wheel settings'
    Assert-True ($imported.steps[2].modifiers[0] -eq 'LeftShift') 'imported script keeps modifier chords'
    $texts = Get-TextNames $main
    Assert-True ($texts -contains '01 · 键盘操作演示 (2)') 'imported script is selected and listed in the sidebar'
    Write-Host '[PASS] import button loads the exported native script as a new, selected library entry'
    try { Remove-Item -LiteralPath $exportPath -Force } catch { }

    # Engine selector: switch to Interception, confirm missing-driver status, then switch back.
    $engineCombo = Find-ByAutomationId $main 'EngineCombo'
    Assert-True ($null -ne $engineCombo) 'engine ComboBox exists'
    $engineCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 500
    Assert-True (Select-ComboItem $root $procCond '增强 · Interception 驱动') 'Interception option is selectable in the engine dropdown'
    Start-Sleep -Milliseconds 650
    $texts = Get-TextNames $main
    Assert-True ($texts -contains '未安装驱动') 'engine card reports missing Interception driver'
    $settings = Get-Content -LiteralPath (Join-Path $DataDir 'settings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True ($settings.engine -eq 'interception') 'engine selection is persisted'
    Write-Host '[PASS] engine selector reports missing Interception driver without crashing'

    $engineCombo.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
    Start-Sleep -Milliseconds 500
    Assert-True (Select-ComboItem $root $procCond '标准 · SendInput 扫描码') 'standard option is selectable again'
    Start-Sleep -Milliseconds 550
    $texts = Get-TextNames $main
    Assert-True ($texts -contains '已就绪 · 标准权限') 'standard engine becomes ready again'

    # Logs: engine switching and key capture recorded; no script playback.
    $logFile = Get-ChildItem -LiteralPath (Join-Path $DataDir 'logs') -Filter 'keyflow-*.log' | Select-Object -First 1
    $logText = Get-Content -LiteralPath $logFile.FullName -Raw -Encoding UTF8
    Assert-True ($logText -match '输入引擎切换为：增强') 'engine switch is logged'
    Assert-True ($logText -match '已读取按键：Ctrl \+ Shift \+ F12') 'chord capture is logged'
    Assert-True ($logText -notmatch '开始运行') 'smoke test never started script playback'
    Write-Host '[PASS] logs record library/capture/engine activity and no playback occurred'

    Write-Host 'UI_SMOKE_OK'
}
finally {
    if ($proc -and -not $proc.HasExited) {
        $proc.CloseMainWindow() | Out-Null
        if (-not $proc.WaitForExit(5000)) { $proc.Kill() }
    }
}
