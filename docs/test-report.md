# KeyFlow v0.2.0 测试与验收记录

测试日期：2026-12-19（Asia/Shanghai）  
环境：Windows 11 家庭中文版（Windows 10.0.26100）；.NET SDK 10.0.302 / 运行时 10.0.10；2560×1600、150% 缩放；当前进程为标准用户权限。  
版本：`Directory.Build.props` 统一为 **0.2.0 / 0.2.0.0**，作者/公司 `zbxzbx98`，Copyright `Copyright © 2026 zbxzbx98`。

> 所有修改、测试数据和导出文件都在项目工作区内；`artifacts/`、运行数据、个人脚本和日志均不纳入版本控制。**没有运行任何鼠标点击/连点脚本，也没有运行个人脚本。** 所有 UI 运行测试只用隔离数据目录中的「仅 F7」有限安全脚本。界面自动化会输入真实键鼠事件驱动自己的窗口；按键读取测试使用的是 PowerShell `SendKeys` 发送的受控 Ctrl+Shift+F12 / Q，读取钩子捕获并吞掉它们，没有让它们触发编辑器之外的任何内容。下方测试日志里的本机工作区绝对路径已脱敏为 `<workspace>`。

## 结果总览

| 测试 | 覆盖内容 | 结果 |
| --- | --- | --- |
| 核心单元测试（12 组，Mock 后端） | 按键/扫描码/VK、组合键规范化与顺序、JSON、校验器、示例初始化/升级保留/原生导入、动作顺序、取消释放、无限循环、后端故障、启动延迟、组合键执行与取消、文本编码 | **12 / 12 通过**，见 [core-test-output.txt](core-test-output.txt) |
| 真实 UI 编辑/捕获/导入导出冒烟（框架构建 + 单文件发布版各一次） | 新默认演示、默认选中、标题/摘要、NumberBox 回写、插入到选中动作之后、滚轮检查器、真实 `Ctrl+Shift+F12` 捕获、单键 `Q` 捕获并清空修饰键、真实另存为/打开对话框导出导入、引擎切换、日志；**不点开始、不运行脚本** | **通过**（两次均 `UI_SMOKE_OK`），发布版日志见 [ui-edit-smoke.log](ui-edit-smoke.log) |
| 真实 UI 运行/停止/热键冒烟（框架构建 + 单文件发布版各一次） | 隔离的仅 F7 安全脚本；标准 SendInput；点击开始、有限完成、无限循环取消、取消后重跑、F8 全局开始、F9 全局停止、无错误日志 | **通过**（两次均 `UI_RUN_SMOKE_OK`），发布版日志见 [ui-run-smoke.log](ui-run-smoke.log) |
| 输入兼容性探针（v0.2.0 重新运行） | 标准 `SendInputBackend` 发送 F6，Raw Input 和 DirectInput 8 各自检测按下/抬起 | **退出码 0，两者都完整捕获**，见 [input-probe-sendinput.log](input-probe-sendinput.log) |
| 旧版运行数据升级/保留 | 用 v0.2.0 加载隔离的用户运行数据副本；检查旧脚本加载、默认演示不注入、自定义设置保留 | **通过**：已有脚本全部原样加载，既有热键、输入引擎、最后打开脚本等设置保留；新演示名称未出现（具体个人数据不记录、不入库） |
| 重新打包时原数据保留 | 发布前对 `dist\KeyFlow\data` 的 4 个文件计算 SHA-256；干净发布/zip 完成后逐文件比对（之后全部 UI 测试结束再比对一次） | **4/4 全部一致且存在** |
| 作者/版本/许可元数据 | 发布 exe 的 FileVersion/ProductVersion/Company/Copyright；标题栏署名；README、发布纯文本说明、LICENSE/第三方声明 | **通过**，发布 exe 版本 `0.2.0.0` / `0.2.0` |
| 正式发布包精简 | 检查 zip 条目、图片/日志/数据/文档目录、随包文本版本 | **通过**：7 个文件、0 个禁止条目、53.8 MB（56,450,645 字节），纯文本说明为 v0.2.0 |
| Interception 真实驱动注入 | 安装驱动、重启、真实键盘设备栈注入 | **未验证**：本机为普通用户、未安装/改动驱动；只验证 DLL 可加载与驱动缺失时的 UI 状态 |
| 实际游戏/反作弊兼容性 | 用户的实际游戏与反作弊环境 | **未验证** |

## 1. 核心安全测试（12 组）

命令：

```powershell
dotnet run --project .\tests\KeyFlow.Tests\KeyFlow.Tests.csproj -c Release
```

全部通过，0 失败；[输出原文](core-test-output.txt) 由最终 Release 构建重新生成。要点：

- **按键/组合键基础**：扫描码、别名、未知键；`Ctrl`、`Control`、`RightCtrl` 等归一为 `LeftCtrl`，Shift/Alt/Win 同理；规范化去重并按 Ctrl → Shift → Alt → Win 稳定排序；`FindByVirtualKey` 能区分扩展回车 `NumpadEnter`；主键兼作修饰键或未知修饰键会抛错/被校验器拒绝。
- **JSON**：中文不转义、枚举 camelCase、未使用字段省略、组合键 `modifiers` 往返；旧脚本没有 `modifiers` 时保持 null，按单键执行。`formatVersion=99` 被拒绝。
- **校验器**：合法 Ctrl+Shift 通过；未知修饰键、主键同时为本动作修饰键报错；其余无效按键、鼠标移动到当前位置、点击次数越界、负延迟、空脚本照旧拒绝。
- **存储/示例/升级**：
  - 全新数据目录恰好生成 3 个演示，文件顺序为 `demo-01-keyboard`、`demo-02-mouse`、`demo-03-loop-wait`；三个都无校验错误；动作类型并集等于全部 9 种 `StepType`；键盘演示包含 2 个修饰键的组合步骤。
  - 已有自定义脚本的数据目录再 `EnsureAndLoad` 仍只有 1 个文件，原名称、循环次数、组合键原样保留，不会塞入新演示或覆盖。
  - 原生导出 JSON 再 `ImportFromFile` 保留 `F12` + `LeftCtrl,LeftShift` 组合键；再次加载不重复生成演示；旧格式文本导入现在抛出 `ScriptFormatException`（已不再兼容）。
  - 保存到脚本目录之外被拒绝；临时文件清理；修改后重新读取一致。
- **执行器**：
  - 既有顺序/连点/循环/间隔、取消释放按键鼠标、无限循环停止、后端故障仍释放、启动延迟取消全部通过。
  - 新增组合键测试：`KeyTap` 修饰键按进入顺序（先按 `Shift`、再按 `Ctrl`，执行仍规范为 Ctrl→Shift）产生 `KD LeftCtrl, KD LeftShift, KD Q, KU Q, KU LeftShift, KU LeftCtrl`；随后 `KeyDown Alt+S` / `KeyUp Alt+S` 产生按下 `Alt,S`、逆序释放 `S,Alt`；`IsBalanced` 为真。
  - 新增取消测试：`Ctrl+Q` 单击保持 500 ms 期间取消，事件精确为 `KD LeftCtrl, KD Q, KU Q, KU LeftCtrl`，`IsBalanced` 为真。
- 旧版 KK 文本解析器及其 3 组测试已随功能移除，所以组数由 13 变为 12（去掉 3 组、新增组合键 1 组、其余扩展）。

## 2. 真实 UI 冒烟：编辑、组合键读取、原生导入导出

脚本：[`tests\ui_smoke.ps1`](../tests/ui_smoke.ps1)。使用隔离的全新数据目录；通过 Windows UI Automation 操作真实 WPF 窗口，用真实键盘事件驱动读取钩子，用真实 Win32 另存为/打开对话框完成导出导入。**全程没有点击开始，也没有执行脚本。** 框架构建与最终发布版均运行，结果一致（`UI_SMOKE_OK`）；最终发布版应用日志：[ui-edit-smoke.log](ui-edit-smoke.log)。

1. **新默认演示**：侧栏列出 `01 · 键盘操作演示`、`02 · 鼠标操作演示`、`03 · 循环与等待演示`，旧的 `操作_1（旧版导入）` 不再出现；默认选中 01。标题框值正确，头部摘要为 `5 个动作 · 循环 3 次 · 轮间 350 ms · 单轮约 745 ms`；时间线摘要包含「按下 Q，保持 45 ms 后松开」「按下 Shift + W，保持 45 ms 后松开」「按下 Ctrl + Shift + F12，保持 45 ms 后松开」「按住 Space 不松开」「松开 Space」。侧栏存在「导入脚本」「导出脚本」两个按钮，旧导入文案消失。
2. **NumberBox**：循环 3→2，等待自动保存后磁盘 JSON `loopCount=2`，绑定与自动保存生效。
3. **插入位置回归**：保持第一步（Q）选中，在弹层点「鼠标 · 滚轮」。新动作写到 `steps[1]`（`mouseWheel`），原第二步 `W + LeftShift` 移动到 `steps[2]` 且修饰键未丢；总步数 6。随后在检查器把滚轮格数改 3、后摇改 250，磁盘 `steps[1].scrollNotches=3`、`delayAfterMs=250`，列表摘要「向上滚动 3 格」与时间线「后摇 250 ms」同步。
4. **读取组合键**：重新选中第一步，点 `CaptureKeyButton`，等待遮罩出现「等待按键…」；用 `SendKeys('^+{F12}')` 真实发送 Ctrl+Shift+F12。钩子读取后，磁盘 `steps[0].key="F12"`、`modifiers=["LeftCtrl","LeftShift"]`，遮罩关闭，时间线摘要变为「按下 Ctrl + Shift + F12，保持 45 ms 后松开」，日志记录 `已读取按键：Ctrl + Shift + F12`。
5. **读取单键**：再点读取按钮，发送 `q`；磁盘 `steps[0].key="Q"`，`modifiers` 为 null/省略，之前的修饰键被清空，遮罩关闭，日志记录 `已读取按键：Q`。
6. **真实导出**：点「导出脚本」→ Win32 SaveFileDialog（标题「导出当前脚本」）打开；用 `Alt+N` 聚焦文件名、粘贴隔离输出路径并回车；原生「导出完成」对话框显示成功后关闭。读取导出文件：`formatVersion=1`、名称为 `01 · 键盘操作演示`、`loopCount=2`、6 个步骤、`steps[1]` 保留滚轮 3 格/后摇 250、`steps[2].modifiers=["LeftShift"]`。日志记录导出路径。
7. **真实导入**：点「导入脚本」→ OpenFileDialog（标题「导入 KeyFlow 脚本」）打开，输入刚才导出的文件路径回车；「导入完成」对话框显示后关闭。`data\scripts` 新增 `import-*.kfscript.json`，名称自动变为 `01 · 键盘操作演示 (2)`、6 个步骤、滚轮参数与修饰键全部保留；侧栏出现该名称且自动选中。日志记录 `已导入「01 · 键盘操作演示 (2)」 · 6 个动作`。
8. **引擎与日志**：切到增强引擎显示「未安装驱动」、`settings.engine=interception`；切回标准后显示「已就绪 · 标准权限」。日志含两次引擎切换、不含「开始运行」。

## 3. 真实 UI 运行控制冒烟

脚本：[`tests\ui_run_smoke.ps1`](../tests/ui_run_smoke.ps1)。它在隔离数据目录只写入一个 `keyTap F7`（hold 25 ms、后摇 30 ms）的临时脚本，设置 `uiStartDelayMs=0`、F8/F9，使用真实标准 SendInput 后端；**不移动鼠标、不点击、不包含测试默认演示脚本**。最终发布版运行日志：[ui-run-smoke.log](ui-run-smoke.log)；框架构建同样通过。

1. 点击开始：`运行完成 ... 1 轮 · 1 个动作 · 用时 64 ms`，状态已完成。
2. 循环次数改 0，开始后约 300 ms 点停止：`已停止 ... 完成 6 轮、6 个动作 · 用时 570 ms`；取消路径通过并释放按住的键。
3. 再改循环次数 2 并重跑：`运行完成 ... 2 轮 · 2 个动作 · 用时 140 ms`，取消后状态机可复用。
4. 再设无限循环，焦点在标题框时用真实 F8 启动、F9 停止：`已停止 ... 完成 4 轮、4 个动作 · 用时 340 ms`；全局热键路径通过。
5. 日志无 `[错误]`，启动行是 `KeyFlow 0.2.0 · 作者 zbxzbx98`。核心 Mock 测试另外验证了组合键执行/取消时的逆序释放。

## 4. 输入兼容性探针

`src\KeyFlow.InputProbe\bin\Release\net10.0-windows\KeyFlow.InputProbe.exe --log docs\input-probe-sendinput.log --exit-after 1500` 退出码 `0`；完整日志见 [input-probe-sendinput.log](input-probe-sendinput.log)。结尾：

```
===== 探针结果 =====
Raw Input 捕获 F6 Down/Up：是 / 是（共 2 个原始键盘事件）
DirectInput 8 捕获 F6 Down/Up：是 / 是（共 2 个状态边沿）
```

这只证明本机用户层 Raw Input / DirectInput 8 能收到标准 SendInput 扫描码；不能保证具体游戏的过滤、反作弊或驱动级增强通道。v0.2.0 未改 `InputProbe` 及后端按键注入基础代码，只改了执行器对组合键的编排。

## 5. 升级/数据保留专项

- 打包前 `dist\KeyFlow\data` 存有本次开发环境中的用户脚本、设置与日志；在正常关闭旧 v0.1.1 实例后逐个文件记录 SHA-256。`build.ps1` 干净发布并恢复后，全部文件的哈希、大小与存在性一致；随后隔离运行全部 UI 测试结束再次比对仍一致。具体脚本内容、数量、名称与热键值不对应项目功能，因此不写入本报告、不纳入 Git。
- 升级加载验证：将上述数据目录复制到独立的 `artifacts\...\copy`（原目录不用于启动测试），用 v0.2.0 框架构建（Release、`--data-dir` 指向副本）启动。窗口正常出现；数据检查与日志确认已有用户脚本全部加载、旧脚本无 `modifiers` 也不报错、未生成/混入 `demo-01/02/03`；既有自定义热键、标准引擎、最后打开脚本保持不变；启动日志中的版本/作者为 `KeyFlow 0.2.0 · 作者 zbxzbx98`。测试副本仅用于验证，结束后已关闭；用户原目录未被该测试修改。该验证说明：默认演示替换与升级保留逻辑有效，且新版本兼容没有 `modifiers` 字段的旧 KeyFlow 脚本。
- 为更新打包时已正常关闭当时仍在运行的旧版实例（仅关闭该进程主窗口，未强杀、未改用户数据）；所有数据哈希验证通过。
- 默认演示替换只影响全新数据；已有脚本的数据不会被覆盖、删除或改名。`build.ps1` 对 `dist\KeyFlow\data` 自动备份/恢复，正式 zip 不含任何运行数据。

## 6. 最终发布包与许可检查

- `dist\KeyFlow-v0.2.0-win-x64.zip`：**7 个条目、56,450,645 字节**：

  ```
  KeyFlow\KeyFlow.exe
  KeyFlow\interception.dll
  KeyFlow\LICENSE.txt
  KeyFlow\THIRD-PARTY-NOTICES.txt
  KeyFlow\使用说明.txt
  KeyFlow\Driver\install-interception.exe
  KeyFlow\Driver\LGPL-3.0.txt
  ```

  0 个条目命中 `data/docs/tests/artifacts` 目录或 `png/jpg/jpeg/gif/ico/log` 扩展名。发布版 `使用说明.txt` 首行为 `键流 KeyFlow v0.2.0`，包含「读取当前按键」、导入导出和升级保留说明；README、测试日志/报告、截图都不进 zip。
- 发布 exe 元数据（最终 dist）：FileVersion `0.2.0.0`、ProductVersion `0.2.0`、CompanyName `zbxzbx98`、LegalCopyright `Copyright © 2026 zbxzbx98`。启动日志和主界面标题栏署名 `KEYFLOW · by zbxzbx98`。
- [LICENSE](../LICENSE) 为 PolyForm Noncommercial License 1.0.0 全文加 `Required Notice: Copyright (c) 2026 zbxzbx98`；发布包内为 `LICENSE.txt`。README 明确它限制商业使用，属于 source-available 而非 OSI 开源；Interception 保留自身第三方许可（[THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md)）。
- 主界面截图（v0.2.0，实际运行于隔离目录）：[screenshots/main.png](screenshots/main.png)。截图/测试日志仅在开发源码仓库，不进发布包。

## 未验证与注意事项

- **Interception 真实驱动**：本机未安装驱动、未要求重启或修改系统驱动；增强引擎的 UI 状态/缺失提示通过，真实注入需要你在实机按说明验证。
- **真实游戏/反作弊**：没有启动用户游戏或反作弊环境，无法保证每个游戏都接受标准或增强输入。
- **真实鼠标点击**：遵守不运行连点和鼠标脚本的要求，鼠标演示脚本只展示/编辑，未实际运行；右键按下/抬起、鼠标点击执行器的既有 Mock 测试仍通过。
- **组合键真实设备栈**：Mock 后端验证完整按下/保持/取消逆序释放；UI 冒烟用 `SendKeys` 通过 WH_KEYBOARD_LL 读取到 Ctrl+Shift+F12/Q 并写入脚本。没有用带修饰键的脚本对真实游戏发送输入；标准 SendInput 对修饰键使用与单键相同的扫描码按下/抬起路径。
