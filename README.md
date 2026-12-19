# 键流 KeyFlow

> Windows 键鼠自动操作编辑器。用可视化的动作时间线编辑按键、鼠标、等待和循环，再按热键运行。  
> 作者：**zbxzbx98** · 当前版本：**v0.2.0** · 许可：PolyForm Noncommercial License 1.0.0（仅限非商业使用）

![KeyFlow v0.2.0 主界面](docs/screenshots/main.png)

KeyFlow 打开后停在编辑器，**不会自动运行任何脚本，也不会自动点击或按键**。只有点击「开始 F8」或按开始热键才会运行；停止热键（默认 F9）随时停止并释放脚本按下的键和鼠标键。

## 立即使用

正式发布包：[`dist\KeyFlow-v0.2.0-win-x64.zip`](dist/KeyFlow-v0.2.0-win-x64.zip)（自包含 Windows x64，无需安装 .NET）。

1. 解压后双击 `KeyFlow.exe`。需要写入的位置同级会自动生成 `data` 文件夹。
2. 左侧「脚本库」在**全新数据目录**中提供三个通用演示脚本：

   | 默认脚本 | 文件 | 展示的功能 |
   | --- | --- | --- |
   | `01 · 键盘操作演示` | `demo-01-keyboard.kfscript.json` | 单键 `Q`、`Shift+W`、`Ctrl+Shift+F12` 组合键、`Space` 按下/抬起保持 |
   | `02 · 鼠标操作演示` | `demo-02-mouse.kfscript.json` | 当前位置双击、滚轮上下、相对移动、右键按下/抬起 |
   | `03 · 循环与等待演示` | `demo-03-loop-wait.kfscript.json` | 循环 5 次、每轮间隔 1 秒、动作内置 `Delay` 等待、F7 安全演示键 |

   三个示例都默认选中第一项，只展示、不自动运行。它们覆盖全部 9 种动作类型：`keyTap`、`keyDown`、`keyUp`、`mouseClick`、`mouseDown`、`mouseUp`、`mouseMove`、`mouseWheel`、`delay`。

3. 在中间时间线选中动作，右侧修改参数；改动约 450 ms 内自动保存，`Ctrl+S` 立即保存。
4. 左侧「导入脚本」「导出脚本」用于 KeyFlow 自己的脚本文件；详见下文。
5. 要试跑鼠标演示，请先把光标移到安全位置、切到可测试的窗口；游戏/需要管理员权限的程序请按「游戏里键盘没反应时」设置权限或输入引擎。

> 升级用户请注意：**已有的 `data` 会保留**。只要 `data\scripts` 里已有 `.kfscript.json`，v0.2.0 就只加载现有脚本，不会覆盖、删除或重命名它们，也不会再往现有脚本库里塞入默认演示；新版默认演示仅在新数据目录中生成。详见[数据、升级与保留](#数据升级与保留)。

## 界面与常用操作

- 开始：按 **F8** 或点右上角「开始 F8」。点按钮会先等 1.5 秒（「设置」可改），方便切到目标窗口；按 F8 立即开始。
- 停止：按 **F9** 或点「停止 F9」；取消时会释放脚本已按下的键和鼠标键。
- 添加动作：先选中一个动作再点「＋ 添加动作」，新动作插入到**当前选中动作之后**并自动选中；空脚本/无选中动作时追加到末尾。按钮提示也说明了这一点。
- 修改数值：直接输入，或点输入框右侧小箭头；回车或移开焦点即生效。删除动作用右侧「删除」或 `Delete`；复制可用 `Ctrl+D`；上移/下移也可用 `Alt+↑` / `Alt+↓`。
- 动作统一有「动作后等待 / 后摇」（`delayAfterMs`）。`delay` 动作没有实际输入，它的 `delayAfterMs` 就是等待时长。
- 鼠标坐标可使用「读取当前光标位置」，读取的是屏幕物理像素；相对坐标以当前光标位置为基准。

### 组合键：支持哪些操作

`keyTap`（键盘单击）、`keyDown`（按下不松开）、`keyUp`（抬起）都可以附带修饰键，支持 **Ctrl、Shift、Alt、Win**，可以多选：

- `Ctrl+Q`、`Shift+W`、`Ctrl+Shift+F12`、`Alt+Tab` 等都可以在界面里配置。
- 右侧「修饰键（可多选，组合键用）」四个按钮 Ctrl / Shift / Alt / Win 可直接点选或取消，再在下拉列表里选「主键」。
- 一个键盘动作按下时的顺序固定为 **Ctrl → Shift → Alt → Win → 主键**；松开时严格逆序。例如 `Ctrl+Shift+F12` 的完整时序是：按下 Ctrl，按下 Shift，按下 F12 → 保持 → 抬起 F12，抬起 Shift，抬起 Ctrl。
- `keyDown` / `keyUp` 也按这个规则按下/释放整组组合键，可用来表达长按组合键。若希望一直按住 Ctrl、期间连续按多个不同主键，可以先放一个不带主键修饰的 `keyDown LeftCtrl`，中间放若干主键单击，最后放 `keyUp LeftCtrl`。
- 捕获和存储的修饰键会规范到 `LeftCtrl`、`LeftShift`、`LeftAlt`、`LeftWin`；按右 Ctrl / 右 Shift / 右 Alt / 右 Win 捕获也归一成这一组通用修饰键。主键本身可以手动选 `LeftCtrl` 等（此时不能再把它同时选成修饰键）。
- 校验：未知修饰键、重复修饰键、主键同时是本动作修饰键、非键盘动作带修饰键都会在校验时报错并阻止运行/导出。

### 读取当前按键

右侧按键区域有「**读取当前按键 →**」：

1. 点击它，窗口上出现读取遮罩，并提示「等待按键…」。
2. **单键**：直接按目标键（例如 `Q`），就会填入主键并清空之前的修饰键。
3. **组合键**：先按住 Ctrl / Shift / Alt / Win（可同时按多个），再按主键；界面会实时显示「已按住：Ctrl + Shift」，读到主键后显示「已读取：Ctrl + Shift + F12 · 松开按键后应用」。松开全部按住的键后自动写入当前选中动作，并刷新时间线摘要。
4. 读取期间会暂时挂起 F8/F9 运行热键，并吞掉读取用到的按键，不会触发编辑器自身的快捷键；窗口失去焦点、超过 12 秒、点「取消读取」或单独按 `Esc` 会取消。
5. 想设置**单独的 Esc 键**时，请在主键下拉列表中手动选择 `Esc`（因为单独按 Esc 被保留为取消读取）；`Ctrl+Esc` 等组合可以直接读取。

读取按键只读取真实键盘输入（也接受远程桌面/虚拟键盘发出的按键），不会自动执行脚本。读取过程只修改当前选中键盘动作的 `key` 和 `modifiers`。

### 导入与导出（仅 KeyFlow 原生脚本）

左侧原来的单一「旧版导入」已替换为两个按钮：

- **导入脚本**：在文件对话框选择 KeyFlow 脚本（推荐扩展名 `*.kfscript.json`，也接受 `*.json`）。读取的必须是 KeyFlow 当前 JSON 格式（`formatVersion: 1`）。通过格式/字段校验后，会在 `data\scripts` 新建一个文件并选中；若重名会自动加 ` (2)` 等后缀。文件有问题时会显示具体原因，不会崩溃。
- **导出脚本**：把当前选中的脚本先立即保存、再校验，然后通过「另存为」对话框写入你选择的位置（默认文件名来自脚本名，扩展名 `.kfscript.json`）。有校验错误时会阻止导出并提示；导出的就是带 `formatVersion`、`name`、`description`、循环设置和全部动作的原生 JSON，可备份、发给别人或用「导入脚本」重新导入为新脚本。运行脚本期间两个按钮禁用。

> **v0.2.0 起不再提供旧版 KK按键文本导入。** 应用只考虑 KeyFlow 自己的导入/导出；旧 `.txt`、旧版本/其他软件格式以及不完整的旧格式都不再解析，导入时会明确报「不是有效的 KeyFlow 脚本」或格式错误，不会出现「旧版导入」入口或虚假的兼容承诺。仓库不包含个人旧脚本或运行数据。`formatVersion` 仍为 1；v0.1.x 保存的 KeyFlow JSON 脚本可在 v0.2.0 直接加载（没有 `modifiers` 字段的按键仍按单键执行）。

## 数据、升级与保留

便携数据都在可执行文件同级的 `data` 文件夹（测试时可用 `--data-dir <路径>` 使用隔离数据目录）：

```
data/scripts/*.kfscript.json   脚本库（用户脚本和自动保存都写在这里）
data/settings.json             开始/停止热键、输入引擎、启动延迟、最后打开的脚本等
data/logs/keyflow-日期.log      启动、导入导出、引擎切换、运行结果等日志
```

**从旧版本更新到 v0.2.0：**

1. 先正常关闭正在运行的 KeyFlow（会触发最终自动保存并释放按住的键），确认 `data` 所在目录。
2. 把新版发布包解压覆盖到原安装目录，保留其中的 `data` 文件夹；或者解压到新目录后，把旧目录的整个 `data` 复制到新 `KeyFlow.exe` 旁边。也可以先把 `data\scripts` 和 `data\settings.json` 备份到别处。
3. 启动新版。脚本名称、内容、顺序，设置中的热键/引擎，日志均原样保留。旧脚本没有 `modifiers` 字段，按单键行为加载，无须转换；已有 `key`、`delayAfterMs`、坐标等字段含义不变。若旧脚本里还保留着 v0.1.x 的旧默认示例，它们是你的文件，程序不会自动删除或替换；不需要时可在界面里删除。
4. **新版演示只在全新数据目录生成**：若 `data\scripts` 里至少有一个 `.kfscript.json`，启动时不会再生成或补写演示脚本，以免向已有脚本库混入不想要的内容。想查看新版演示，可用全新的 `data`（或 `--data-dir` 指定新空目录）启动，也可以先在旧版数据中备份好个人脚本后自行决定是否清理旧脚本。
5. 从 v0.1.0/v0.1.1 更新不会改写 `settings.json`，不会重置你的自定义热键、输入引擎或界面延迟。

**开发/打包时**：[`build.ps1`](build.ps1) 会在清空发布目录前把已有 `dist\KeyFlow\data` 备份到 `artifacts\dist-data-preserve`，干净发布、生成 zip 并完成纯净校验后再恢复；构建脚本失败时也会在 `finally` 中恢复。恢复之后会逐文件比对 SHA-256。请不要手动删除 `dist\KeyFlow\data`。

## 游戏里键盘或鼠标没反应时

### 先试标准通道

默认引擎是「标准 · SendInput 扫描码」，它按下/抬起扫描码，适合大多数普通窗口、单机游戏。先确认 KeyFlow 与目标游戏权限一致：如果游戏以管理员身份运行，可在「设置」点「以管理员身份重启」，或右键 `KeyFlow.exe` →「以管理员身份运行」；左下角应显示「管理员」。若仍完全收不到按键，多半是该游戏使用 Raw Input / DirectInput 或对标准 SendInput 有过滤。

### 可选：Interception 增强通道

发布包随附官方 Interception v1.0.1 的非商业运行文件（`interception.dll`、`Driver\install-interception.exe`、LGPL 文本等）：

1. 先试标准通道；仍无反应时再考虑增强通道。Interception 驱动需要管理员权限安装并**重启 Windows**。
2. 点击左下「引擎配置 / 安装说明」，按窗口说明以管理员身份运行官方安装程序；重启后在「输入引擎」选择「增强 · Interception 驱动」，再点「重新检测」。
3. 当前测试机是标准用户且未安装驱动，所以真实驱动注入路径尚未在本机验证（界面会提示「未安装驱动」，不会崩溃）；请先在你自己的实机按标准 → 增强顺序验证。驱动级输入不是绕过反作弊的手段，带内核反作弊的游戏可能限制第三方驱动。第三方组件的许可见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。

> 没实现找色/找图、后台窗口绑定、录制鼠标、脚本加密、Lua 脚本等高级功能。请只在允许使用自动化的软件/游戏里使用，并遵守相应规则。

## 脚本格式

原生脚本是 UTF-8 JSON（字段 camelCase，枚举是小写 camelCase 字符串，未使用字段省略）。v0.2.0 的组合键示例：

```json
{
  "formatVersion": 1,
  "name": "示例：组合键",
  "description": "按 Q，再按 Ctrl+Shift+F12，最后 Shift+W",
  "loopCount": 3,
  "loopIntervalMs": 350,
  "steps": [
    { "type": "keyTap", "key": "Q", "holdMs": 45, "delayAfterMs": 110 },
    { "type": "keyTap", "key": "F12", "modifiers": ["LeftCtrl", "LeftShift"], "holdMs": 45, "delayAfterMs": 130 },
    { "type": "keyTap", "key": "W", "modifiers": ["LeftShift"], "holdMs": 45, "delayAfterMs": 110 }
  ]
}
```

### 字段速查

- `formatVersion`：目前为 `1`；不是 `1` 的文件会报错。
- `loopCount`：循环次数；`0` 表示无限循环；`1` 只执行一轮。
- `loopIntervalMs`：一轮结束到下一轮开始之间的等待；最后一轮结束后不再等待。
- `steps[].delayAfterMs`：动作完成后的等待（后摇）；对 `delay` 类型就是等待时长本身。
- `modifiers`（可选，仅键盘动作）：修饰键数组。规范名 `LeftCtrl`、`LeftShift`、`LeftAlt`、`LeftWin`；输入 `Ctrl`、`Shift`、`Alt`、`Win`、`RightCtrl` 等别名会被归一、去重并按 Ctrl → Shift → Alt → Win 的顺序执行。无修饰键时省略该字段。主键仍是 `key`。
- `key`：主键规范名，来自 [`KeyCatalog`](src/KeyFlow.Core/KeyCatalog.cs)：`A`–`Z`、`0`–`9`、`F1`–`F12`、`Esc`、`Tab`、`Backspace`、`Enter`、`Space`、`LeftShift`、`RightShift`、`LeftCtrl`、`RightCtrl`、`LeftAlt`、`RightAlt`、`LeftWin`、`RightWin`、方向键 `Up/Down/Left/Right`、`Insert/Delete/Home/End/PageUp/PageDown`、标点、`Numpad0`–`Numpad9` 等；常见别名如 `Escape`、`Return`、`Ctrl` 也可解析，界面下拉使用规范名。
- `type` 取值：

  | `type` | 含义 | 主要字段 |
  | --- | --- | --- |
  | `keyTap` | 按下 → 按住 → 松开（组合键时先按修饰键、后按主键，逆序释放） | `key`、`holdMs`、可选 `modifiers` |
  | `keyDown` / `keyUp` | 按住 / 松开一个键或一组组合键（可跨多个动作） | `key`、可选 `modifiers` |
  | `mouseClick` | 移动（可选）→ 左/右/中/侧键点击若干次 | `button`、`coordinate`、`x`、`y`、`clicks`、`holdMs`、`clickIntervalMs` |
  | `mouseDown` / `mouseUp` | 鼠标键按下 / 松开 | `button`、`coordinate`、`x`、`y` |
  | `mouseMove` | 移动到绝对屏幕坐标或相对移动 | `coordinate`（`absolute`/`relative`）、`x`、`y` |
  | `mouseWheel` | 滚轮，正数向上、负数向下 | `scrollNotches` |
  | `delay` | 单纯等待 | `delayAfterMs` |

- `button`：`left`、`right`、`middle`、`x1`、`x2`。
- `coordinate`：`current`（保持当前位置）、`absolute`（屏幕物理像素绝对坐标）、`relative`（相对当前光标偏移，单位像素）。
- 鼠标点击的 `clickIntervalMs` 是相邻两次点击「松开之后」的额外等待；每一次点击还会先按住 `holdMs`。总时长约为 `clicks * holdMs + (clicks - 1) * clickIntervalMs + delayAfterMs`。
- 物理屏幕坐标：主屏左上为 `(0,0)`，多显示器副屏在左侧/上方时可能是负数；坐标范围允许 `-100000..100000`。
- 范围/安全校验：循环次数/鼠标点击次数/按住时长/后摇/滚轮格数/坐标都有上下限；空脚本、无效键、无效修饰键、鼠标移动到当前位置模式、非键盘动作带修饰键都会被校验器拒绝。运行取消时执行器会释放已按下的键和鼠标键（包括组合键的修饰键）。

## 运行与安全

- 启动延迟可设为 0 或取消等待；无限循环（`loopCount=0`）可用停止热键/停止按钮安全取消。
- 执行器用独立的取消令牌和输入跟踪集合；标准后端发送失败或中途取消时，`finally` / `ReleaseAll` 仍会释放已按下的键鼠。组合键的释放顺序与按下严格相反。
- 如果你在脚本里让同一按键同时被“手动长按”和“带修饰键的动作”控制，请用 `keyDown`/`keyUp` 明确配对；避免在已按住某键时用 `keyTap` 再抬起它。
- 对真实游戏/软件的自动化行为、账号规则和反作弊限制由使用者自行判断与承担；本软件不绕过反作弊。

## 从源码构建与测试

环境：Windows 10/11 x64、.NET SDK 10（本机 10.0.302）。项目目标 `net10.0-windows`；正式 exe 是自包含单文件 x64。

```powershell
# 仅构建应用
dotnet build .\src\KeyFlow.App\KeyFlow.App.csproj -c Release

# 核心安全测试（12 组，Mock 后端，不发送真实键鼠）
dotnet run --project .\tests\KeyFlow.Tests\KeyFlow.Tests.csproj -c Release

# 构建应用/探针/测试 + 发布 + 生成纯净 zip
.\build.ps1
```

版本和作者元数据统一在 [`Directory.Build.props`](Directory.Build.props)（v0.2.0 / `0.2.0.0` / zbxzbx98）。

### 测试

- **核心安全测试 12 / 12 通过**：按键目录、组合键规范化与顺序、JSON、校验器、示例/升级保留/原生导入、执行器动作顺序、取消释放、无限循环、故障释放、启动延迟、组合键按下/取消释放顺序、文本编码。记录见 [docs/test-report.md](docs/test-report.md) 与 [docs/core-test-output.txt](docs/core-test-output.txt)。
- **真实 UI 编辑/捕获/导入导出冒烟**（[`tests/ui_smoke.ps1`](tests/ui_smoke.ps1)，框架构建与单文件发布版各运行一次）：新默认演示、默认选中项、标题/摘要绑定、NumberBox 回写、插入到选中动作之后、滚轮参数、修饰键按钮/读取到 Ctrl+Shift+F12、单键读取清空修饰键、真实「另存为」导出、「打开」导入为新脚本、引擎切换、日志检查。脚本全程不点开始、不运行任何脚本；隔离数据目录运行。
- **真实 UI 运行/停止/热键冒烟**（[`tests/ui_run_smoke.ps1`](tests/ui_run_smoke.ps1)，两种构建各一次）：只发送 F7 的临时安全脚本，覆盖点击开始完成一轮、无限循环取消后可重跑、真实 F8/F9 热键，全程无鼠标点击。
- **输入探针**：`KeyFlow.InputProbe` 用标准 SendInput 后端发送 F6，Raw Input 与 DirectInput 8 均捕获按下/抬起；只证明本机用户层接口，不代表游戏反作弊结果。
- **未验证**：Interception 真实驱动注入（未安装驱动/未改动系统）、真实游戏客户端兼容性、真实自动鼠标点击（遵守不运行连点和鼠标脚本的要求，测试只用隔离安全脚本；组合键执行顺序由 Mock 后端验证，实际按键捕获由 UI 冒烟用 SendKeys 验证）。

构建说明：[`build.ps1`](build.ps1) 还构建 [`KeyFlow.InputProbe`](src/KeyFlow.InputProbe/KeyFlow.InputProbe.csproj)，发布到 `dist\KeyFlow`，生成 `dist\KeyFlow-v0.2.0-win-x64.zip`。zip 只包含 `KeyFlow.exe`、`interception.dll`、`Driver\install-interception.exe`、`Driver\LGPL-3.0.txt` 以及纯文本 `使用说明.txt`、`LICENSE.txt`、`THIRD-PARTY-NOTICES.txt` 共 7 个文件；会校验不得出现 `data`、`docs`、`tests`、`artifacts` 或图片/日志，并在发布前备份/发布后恢复已有 `dist\KeyFlow\data`。Windows PowerShell 5.1 需要 UTF-8 BOM 读取含中文的 `.ps1`；`build.ps1`、`tests\ui_smoke.ps1`、`tests\ui_run_smoke.ps1` 已保存为 BOM。

测试日志/截图只是开发记录，在源码仓库的 `docs` 中，**不会进入正式 zip**。

### 输入兼容性探针

[`src\KeyFlow.InputProbe`](src/KeyFlow.InputProbe/Program.cs) 先注册 Raw Input 完成一组 F6 的按下/抬起，再创建 DirectInput 8 键盘设备（标准 256 字节按键状态、`DISCL_BACKGROUND | DISCL_NONEXCLUSIVE`、`c_dfDIKeyboard` 数据格式）接收第二组。用法：

```powershell
.\src\KeyFlow.InputProbe\bin\Release\net10.0-windows\KeyFlow.InputProbe.exe --log .\artifacts\probe.log --exit-after 1500
```

## 项目结构

```
KeyFlow.sln
Directory.Build.props         统一版本/作者/版权
build.ps1                     构建、测试、干净发布、zip 校验、数据保留
LICENSE                       PolyForm Noncommercial License 1.0.0 + Required Notice
THIRD-PARTY-NOTICES.md        第三方组件声明
README.md                     本文件
docs/                         使用说明（发布用纯文本）、测试记录、截图（不进 zip）
tests/
  KeyFlow.Tests/Program.cs    核心安全测试（Mock 后端）
  ui_smoke.ps1                编辑/组合键捕获/导入导出 UI 冒烟（不运行脚本）
  ui_run_smoke.ps1            运行/停止/F8/F9 冒烟（只运行隔离 F7 脚本）
tools/make_icon.py            应用图标生成工具
src/
  KeyFlow.Core/
    Models/ScriptModels.cs    脚本模型（含 Modifiers）
    KeyCatalog.cs             规范键名/扫描码/虚拟键映射
    KeyChord.cs               修饰键别名规范化、显示、按下顺序
    ScriptJson.cs             JSON 序列化
    ScriptValidator.cs        校验（含修饰键）
    ScriptRepository.cs       脚本存储/升级保留/示例生成
    Execution/ScriptRunner.cs 执行器（组合键按下/逆序释放、取消清理）
    Input/                    输入接口、SendInput 后端、可选 Interception 后端
    TextFileReader.cs         UTF-8/UTF-16/GBK 读取
  KeyFlow.App/
    MainWindow.xaml(.cs)      主窗口、导入/导出按钮、按键读取遮罩
    ViewModels/               MainViewModel、StepItemViewModel（修饰键绑定）等
    Services/                 KeyCaptureService（WH_KEYBOARD_LL）、热键、设置、日志
    Themes/Theme.xaml         深色主题和修饰键按钮样式
    Windows/                  引擎说明、设置、日志对话框
    Assets/                   图标
  KeyFlow.InputProbe/         输入接口探针
vendor/interception/          官方 Interception v1.0.1 归档与解压内容（第三方许可保留）
dist/                         本地发布输出（被 .gitignore 忽略；内含正式 zip 与本地 data）
```

## 作者与许可

- 作者：**zbxzbx98**（标题栏 `KEYFLOW · by zbxzbx98`、启动日志、程序集元数据、README、发布说明均已署名）。
- KeyFlow 自身代码与软件采用 **PolyForm Noncommercial License 1.0.0**，`Required Notice: Copyright (c) 2026 zbxzbx98`。它只允许非商业用途；商业使用需另行取得作者授权。完整条款见 [`LICENSE`](LICENSE)（发布包内为 `LICENSE.txt`）。
- 严格地说，限制商业使用的许可证不是 OSI 认可的开源许可证，而是 **source-available（源代码可获取）** 的非商业许可证。
- 随附的 Interception v1.0.1 保留其自身许可（非商业用途 LGPL 3.0 等），详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) 及官方归档；KeyFlow 的非商业许可不替代它。
- 项目使用 Git 管理，默认分支 `main`。仓库只包含源代码、构建与测试脚本、许可、说明、测试文档和第三方依赖；`dist/`、`artifacts/`、编译产物、个人运行数据及原始个人脚本不纳入版本控制。

## 已移除与仍不支持

- 已移除：旧版 KK按键文本导入入口、解析器、UI 文案和相关默认脚本；不再承诺任何旧格式/其他软件格式兼容。只保留 KeyFlow 原生 JSON 的「导入脚本 / 导出脚本」。
- 仍不支持：找色/找图、OCR、后台窗口绑定/后台发送、鼠标轨迹/录制、脚本加密/打包、Lua/Python 脚本、循环内条件判断等。
- Interception 真实驱动注入尚未在本机安装验证；增强通道需按实机说明自行验证。

## 版本

- **v0.2.0**（2026-12-19）：添加键盘组合键（Ctrl/Shift/Alt/Win，多修饰键，按下正序/释放逆序），支持在界面点选修饰键或「读取当前按键」捕获单键/组合键；侧栏「旧版导入」替换为「导入脚本」「导出脚本」并实现原生 JSON 导入/导出；默认三个脚本替换为通用的键盘/鼠标/循环与等待演示并覆盖全部动作类型；全新数据生成新演示、已有数据升级时保留脚本/设置/日志（不覆盖、不注入新演示）；核心安全测试 12 组和 UI 冒烟（含真实导入导出对话框与组合键捕获）通过。
- **v0.1.1**（2026-12-19）：添加动作插入到当前选中动作之后；正式包只留程序、驱动和纯文本说明/许可，重新打包保留 `data`；署名 zbxzbx98、PolyForm Noncommercial 1.0.0 许可和程序集元数据。
- **v0.1.0**（2026-12-19）：首个可运行初版：WPF 界面、JSON 编辑与自动保存、键盘/鼠标/等待/循环/连点、标准 SendInput 扫描码通道、可选 Interception 通道、热键/日志、安全取消与释放、核心/UI/探针测试。
