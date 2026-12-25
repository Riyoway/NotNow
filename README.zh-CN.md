<p align="center">
  <img src="assets/notnow.gif" width="144" height="144" alt="NotNow — 白色手掌上的暂停符号像眼睛一样眨动">
</p>

<h1 align="center">NotNow</h1>

<p align="center"><a href="README.md">English</a> · <a href="README.ja.md">日本語</a> · <a href="README.ko.md">한국어</a> · <strong>简体中文</strong></p>

<p align="center"><strong>AI 智能体也该知道什么时候不打扰你。</strong></p>

NotNow 是一款 Windows 托盘应用，提供工具调用前的钩子和英文版 [Agent Skill](skills/notnow/SKILL.md)。智能体可以暂缓打开浏览器窗口、模拟键盘输入、截取桌面或执行高负载构建，同时继续编辑代码和运行小型测试。

例如，当你全屏玩游戏时，受支持的钩子可以拦截会弹出浏览器窗口的 Playwright 测试，将其记入待处理列表，并建议改用无头模式。退出游戏后，测试不会自动启动。是否继续由你决定。

**面向 Windows** · [MIT 许可证](LICENSE) · 运行时无 npm 依赖 · 无遥测或常驻服务

## 在 Windows 上快速开始

在 PowerShell 中运行下面一条命令即可安装。需要 64 位 Windows 10 或 11、.NET Framework 4.8、Node.js 20.10 或更高版本，以及 Git for Windows。

```powershell
npx -y github:Riyoway/NotNow
```

应用准备就绪后会打开 **智能体** 页面。勾选需要集成的客户端，点击 **安装所选集成**。使用 **选择已检测项** 可一次选中电脑上已发现的客户端。以后也可以回到同一页面添加客户端。

重启所选客户端。在 Codex 的 `/hooks` 中查看并信任 NotNow 命令。新安装的应用保存在 `%USERPROFILE%\.notnow\app`。

### Windows 通知区域与设置

通过桌面快捷方式或 Windows 时钟旁的图标打开 NotNow。图标也可能位于隐藏图标菜单中。关闭窗口后，托盘图标仍可使用。默认情况下，从图标的右键菜单退出时会暂停保护，重新启动后恢复。

安装时会创建桌面快捷方式，并设置登录 Windows 时启动托盘。通过齿轮 **设置** 可调整这两项以及退出托盘后的保护行为。

在左侧的 **更新** 页面可与 GitHub 比较，有可应用的更新时才显示按钮。更新成功后会重新构建并打开应用。**更新 Skill** 适用于由 NotNow 管理的副本，并保留手动编辑的文件。通过其他管理工具安装的 Skill 请使用原工具更新。

在 **进程 → 运行中的进程** 中选择 **添加游戏** 或 **排除** 即可保存。添加的进程会在 **游戏** 中以 exe 文件名显示。

点击 **检测测试** 可开启或关闭实时检测显示，无需切换焦点，也不会写入检测历史。

* 在左侧切换保护开关、检测模式和语言（英语、日语、韩语、简体中文）。设置保存在本机。
* **游戏**列出本地安装的 Steam 和 Epic 游戏，可逐个切换。搜索时，全选和取消全选仅作用于当前搜索结果。无法获取图标时显示名称首字符。
* **进程**支持输入名称、选择 .exe 文件或搜索当前 Windows 会话中的运行中进程，将所有同名程序添加为游戏或排除。运行中的进程列表支持按应用名称和 exe 文件名搜索，并在可用时显示应用图标。排除的进程和关闭的游戏会跳过前台应用检测。手动保护以及已启用的媒体、麦克风、近期输入和负载规则仍然适用。
* **最近的操作**列出最近 50 条记录，可以继续搁置或批准在保护解除后重试一次。点击刷新可载入外部更改。

首次启动时在本机编译 Windows 程序。托盘等待点击，活动检测仍然按需运行。

### 支持的客户端

| 客户端 | 执行前控制 | 在对话中提醒 |
| --- | --- | --- |
| Codex CLI、Claude Code CLI | 通过 PreToolUse 拒绝调用，已用真实 CLI 和模拟模型响应验证 | 通过 UserPromptSubmit 添加上下文 |
| Gemini CLI | 通过 BeforeTool 拒绝调用，已完成协议测试 | 通过 BeforeAgent 添加上下文 |
| Cursor 第 1 版钩子 | 通过 preToolUse 拒绝调用，已完成协议测试 | 手动 |
| GitHub Copilot CLI | 通过 preToolUse 拒绝调用，已完成协议测试 | 手动 |
| OpenCode、Cline、Windsurf、旧版 Roo Code 及其他支持 Skill 的客户端 | 仅提供 Skill 指引，无法强制拦截 | 手动 |

对于跳过钩子的客户端、各类编辑器扩展或同一厂商的桌面应用，无法保证相同的保护效果。配置位置、替代方案和 WSL 设置详见[集成指南（英文）](docs/integrations.md)。

### 安装 Windows 专用 Skill

在 **智能体** 页面选择 **共享 Skill**，即可单独安装兼容客户端可用的 Skill。

npm 会阻止在 Windows 以外的目标平台安装。为了引导用户使用带平台检查的 NotNow 安装程序，该 Skill 不会出现在第三方安装工具的默认搜索结果中。WSL 可连接 [Windows 检测程序](docs/integrations.md#windows-and-wsl)。

## 仅在游戏或全屏时启用保护

在侧栏选择检测模式。使用 **检测测试** 查看当前检测到的信号。

| 检测模式 | 自动保护的触发条件 |
| --- | --- |
| 游戏位于前台 | 已识别的游戏位于前台，包括窗口模式 |
| 仅全屏 | 前台应用占满整个显示器，包括无边框全屏 |
| 游戏或全屏 | 满足以上任一条件 |
| 游戏内指针 | 已识别的游戏位于前台，且鼠标指针位于该游戏窗口上 |
| 游戏运行中 | 已注册的 exe 或识别到的 Steam、Epic 游戏在当前 Windows 会话中运行，包括最小化时 |
| 所有信号 | 检测运行中的游戏、媒体播放、通话和近期输入等所有默认信号 |

所选模式会保存。手动保护、检测失败时的保护以及默认 30 秒的解除缓冲期仍然生效。启动器中也可能包含非游戏软件。可在 `games` 中补充未识别游戏的可执行文件名。若只想匹配手动添加的项目，请将 `autoGames` 设为 false。

### 在游戏期间继续开发

钩子会静态分析包脚本和复合命令。遇到生产构建或高并行任务时，会建议范围更小的检查。编辑、Git 操作、日志查看、轻量测试和隔离的无头操作通常可以继续。暂缓的操作不会自动重试。

可在 `gameExecutables` 中填写专用运行时的绝对路径。自动检测支持常见的 Minecraft 自带 Java 路径，并排除 Wallpaper Engine 等后台工具。优先级控制默认关闭。在 `config.json` 的 `managedTools` 中填写可信程序的绝对路径，再用 `notnow manage "C:\Tools\ffmpeg.exe" ...` 启动任务。只有这样启动的新进程才会受到管理。检测到游戏时将普通优先级调低一级，游戏退出或删除路径后恢复。详见[支持的工具和限制](docs/architecture.md#managed-workers)。

## 高级命令

如果要使用下列命令，可通过默认安装路径在当前 PowerShell 会话中定义 `notnow`。如果安装在其他文件夹，请指定其中的 `bin\notnow.js`。

```powershell
function notnow { node "$env:USERPROFILE\.notnow\app\bin\notnow.js" @args }
```

终端默认显示摘要。使用 `notnow doctor --json` 查看完整信息。管道和重定向默认输出 JSON，添加 `--text` 可保留摘要。钩子始终返回 JSON。 如需关闭终端颜色，请添加 `--no-color` 或设置环境变量 `NO_COLOR=1`。

| 命令 | 作用 |
| --- | --- |
| `notnow status` | 检查当前活动，显示保护原因、缺失的信号、CPU/GPU 负载、空闲状态和冷却期 |
| `notnow check browser --json` | 以 JSON 返回允许或暂缓的决定及替代建议，不新增待处理项 |
| `notnow dnd on --reason streaming --for 2h` | 以直播为由手动开启两小时保护。省略时长则持续到手动关闭 |
| `notnow dnd off` | 解除手动保护，自动检测仍然生效 |
| `notnow disable` / `notnow enable` | 停用或恢复工具调用控制。停用时也会绕过待处理项的钩子限制 |
| `notnow pending` / `notnow pending --all` | 查看未完成项，加上 `--all` 可包含已关闭项 |
| `notnow config` | 显示配置文件路径和当前生效的选项 |
| `notnow doctor` | 检查客户端检测结果、钩子注册、检测程序状态和错误 |
| `notnow uninstall` | 移除当前用户配置中由 NotNow 管理的集成，保留用户修改、共享状态和偏好设置 |

手动保护的原因可以是 `manual`、`game`、`meeting`、`video`、`sharing` 或 `streaming`。时间单位为 `s`、`m`、`h` 和 `d`。即使判定为 `defer`，只要检查成功，退出码仍为 0。请读取 JSON 中的 `decision` 字段。CLI 出错时返回非零退出码。

## 继续暂缓的操作

将 `ID` 替换为 `pending` 显示的标识符，然后选择以下一种处理方式。

| 选项 | 命令 | 行为 |
| --- | --- | --- |
| 立即继续 | `notnow resume ID --now` | 明确授权绕过当前保护，在 60 秒内允许一次匹配的重试 |
| 保护解除后 | `notnow resume ID --after` 或 `notnow resume ID` | 默认最多等待 24 小时，检测到保护解除后，在 30 分钟内允许匹配的重试 |
| 稍后继续 | `notnow resume ID --in 30m` | 半小时后授权生效，有效期为 30 分钟。届时仍需检查活动状态 |
| 无限期保留 | `notnow hold ID` | 保留该项并停止提醒。用 `notnow remind ID` 恢复待审核状态 |
| 跳过或取消 | `notnow skip ID` 或 `notnow cancel ID` | 关闭该项，阻止同一任务中匹配的重试 |

对于钩子记录的操作，请回到原来的智能体、会话和目录。核对操作目的、现有权限和任务状态，然后重新发起相同的调用。更改参数或切换会话后，原授权不会沿用。`issued` 表示 NotNow 已放行请求，客户端策略仍可能拒绝执行。成功后运行 `notnow done ID`。失败后用 `hold` 暂缓，再次批准前请重新审核。

如果客户端仅依靠 Skill 指引，请在项目目录中记录**简短且不含敏感信息的操作目的**。执行前确认时，请使用相同的智能体名称和任务标签。以下示例分为暂缓操作、用户稍后批准和执行前重新检查三个阶段。

```sh
notnow defer browser --agent opencode --task checkout --intent "Review interactive checkout"
notnow pending
notnow resume ID --after
notnow claim ID --agent opencode --task checkout
```

只有收到 `allow` 后，智能体才应执行已审核的操作，并在成功后标记为完成。若有前置任务，可在暂缓时加上 `--depends ID,ID`。手动确认不能绕过原生钩子。若钩子已创建记录，请直接使用该项。

**批准后不会自动执行。** NotNow 不保存可执行任务，不唤醒智能体，不弹出窗口，也不重放历史命令。在支持的客户端中，它可以在后续对话里提醒智能体再次确认。其他客户端可在下次对话时请智能体检查待处理列表。确认和批准依赖智能体的配合及本地用户权限，不提供独立的身份验证。

## 检测和控制的局限

检测按需进行，可能错过两次检查之间的窗口切换。音乐也属于媒体播放，录音也会使用麦克风，全屏应用未必是游戏。静音通话、屏幕共享和直播可能无法被识别。重要场合请手动开启保护。此功能与 Windows 的“请勿打扰”模式相互独立。

分类器识别常见工具名和命令行模式。脚本内部操作、嵌套自动化、间接启动、已在运行的任务和客户端自身的界面变化可能绕过检测。项目配置可以改变无头模式的默认行为，请核对实际测试设置。钩子无法控制任意桌面软件，也无法限制已运行进程的资源占用。

## 更多资料（英文）

* [架构、隐私与配置](docs/architecture.md)
* [智能体安装、互操作与移除](docs/integrations.md)
* [验证结果与性能开销实测](docs/testing.md)
* [MIT 许可证](LICENSE)

**工作继续，打扰暂停。**
