# 本地改造记录（基于 Elio，Apache-2.0）

这个仓库是从 [localtonet/elio](https://github.com/localtonet/elio)（Apache-2.0）拉出来的本地分支，用来做
「更像 MobaXterm、但界面更简单」的中文向终端客户端。上游代码一行未删，只在上面加功能，方便随时跟上游合并。

- 远端：`upstream` → `https://github.com/localtonet/elio.git`（完整历史已 fetch，可直接 merge）
- 工作分支：`feat/gdi-glyph-atlas`（基于 `feat/windows-portable`，承接 `local/terminal-polish`）
- 目标平台：当前**仅面向 Windows 平台（`win-x64` / `src/Elio.Desktop`）**开发与维护，不再适配 macOS / Linux / iOS / Android
- 基线提交：`089370a`（upstream/main）

## 一、目标与现状

| 需求 | 状态 | 说明 |
|---|---|---|
| 保存 SSH 密码 | ✅ 上游已有 | `Core/Vault.cs`：DPAPI 加密的密钥文件 + 每条 secret 独立条目，可选 Windows Hello 二次验证 |
| 彩色显示 | ✅ 上游已有 | Ghostty 的 VT 内核（`libghostty-vt`）+ Skia/HarfBuzz 渲染，truecolor、连字、Emoji、Sixel/Kitty 图 |
| SSH 通道 / SOCKS5 / HTTP 代理 | ✅ 上游已有 | `Connections/SshForwarding.cs`（L/R/D）、`Core/Models.cs` 的 `ProxySettings`（SOCKS5 / HTTP CONNECT / ProxyCommand）、多跳跳板机 |
| 中文输入 | ✅ 本次修复 | 见提交 1（上游只给手机端挂了输入法客户端） |
| 字号 / 行距 / 字距 | ✅ 本次新增 | 见提交 2、3，设置面板改为滑杆并实时预览；`Ctrl + =` `Ctrl + -` `Ctrl + 0`；`Ctrl + 滚轮` |
| 界面简单一些 | ✅ 本次新增 | 见提交 4，默认隐藏同步 / 云设备 / 工作区 / 分享 / AI 面板 |
| SFTP | ✅ 上游已有 | `src/Elio.UI/Files/`（跟随远端 cwd、在线编辑、传输队列），本次未动 |
| RDP / X11 / 串口 | ⬜ 未做 | 上游没有 RDP；X11 转发上游支持（`Connections/SshForwarding.cs` + XServer 在 VelaShell 里才有） |

## 二、提交清单（分阶段，每个提交都能单独编译）

| 提交 | 内容 | 改动文件 |
|---|---|---|
| `057683e` Give the window an input method client on every platform | 桌面端也注册 `TextInputMethodClient`；候选框跟随终端光标 | `TerminalView.cs` |
| `2ea44f8` Let the terminal's lines and characters have room of their own | 行距 / 字距进入字体计算与缓存键 | `TerminalFonts.cs`、`Models.cs`、`AppServices.cs`、`TerminalView.cs` |
| `98b49ee` Show the text size, line spacing and letter spacing as sliders | 设置面板三条滑杆 + 实时预览 + 取消回滚 | `Dialogs.cs`、`AppServices.cs`、`zh-Hans.json` |
| `bbee66d` Make Ctrl and the wheel change the text size | `Ctrl + 滚轮` 缩放 | `TerminalView.cs` |
| `4f061ad` Leave the account, cloud and workspace parts out of a simple window | 简洁窗口开关（默认开） | `Models.cs`、`HostListView.cs`、`MainView.axaml.cs`、`Dialogs.cs`、`zh-Hans.json` |
| `75348e2` Let the input method keep the keys while it is composing | 组字期间按键不再转发给 shell（Backspace 只删拼音） | `TerminalView.cs` |
| `13d5f8d` Color the words that matter in the output, as a terminal client does | 高亮规则：前景色 + 可选底色、整词匹配、中文按字面匹配、预设规则 | `Models.cs`、`HighlightPresets.cs`、`HighlightRules.cs`、`TerminalRenderer.cs`、`TerminalView.cs`、`AppServices.cs`、`Dialogs.cs`、`tests/HighlightRulesTests.cs` |
| `2dd458e` Put a server's files beside its terminal, and let them follow the shell | SSH 会话自动在旁边打开文件面板；远端 cwd 跟随（OSC 7） | `Models.cs`、`WorkspaceView.cs`、`TerminalText.cs`、`Dialogs.cs` |
| `502a162` Show only the server's files, and stop redrawing while a syllable is composed | 文件面板默认只显示远端目录；组字期间不再触发重绘（修掉删除时闪回旧字） | `FilesView.cs`、`WorkspaceView.cs`、`Models.cs`、`Dialogs.cs`、`TerminalView.cs` |
| `582483a` Merge upstream/main into the local branch | 合并上游（AI over HTTP 等），解决设置面板行列表冲突 | `Dialogs.cs` |
| `7a2f0a5` Let a window do without the server list and the server's files | 服务器列表、文件面板都可以显示/隐藏（快捷键 + 右键菜单 + 命令面板），列表状态记忆 | `Models.cs`、`MainView.axaml.cs`、`WorkspaceView.cs`、`ShortcutMap.cs`、`zh-Hans.json` |
| `Mouse chrome` Let the mouse put the sides away, and let the bar maximize | 标题栏加两个按钮（列表 / 文件面板）；双击标题栏最大化/还原 | `WorkspaceView.cs` |
| `fa22935` Color output by the syntax definitions MobaXterm ships | 抄 MobaXterm 的语法着色：定义=有序正则+终端属性，只给第 1 组上色；内置 标准关键字/shell/Cisco/Perl/SQL | `HighlightSyntax.cs`、`HighlightRules.cs`、`TerminalRenderer.cs`、`Models.cs`、`Dialogs.cs`、`zh-Hans.json`、`tests` |
| `b7f3a1c` Draw the text in a thinner font, and let any font be chosen | 默认改用 DejaVu Sans Mono（Vera 系，笔画更细）+ 字号 13；设置里可选任意等宽字体；标准语法定义加上 shell 词，`for/if/fi` 也着色 | `TerminalFonts.cs`、`Models.cs`、`Dialogs.cs`、`HighlightSyntax.cs`、`Fonts/*`、`NOTICE`、`tests` |
| `c4d8e02` Leave a server's files closed until they are asked for | SFTP 面板不再自动弹出（设置版本 1→2 迁移掉旧默认值）；用标题栏的文件夹按钮/右键菜单/快捷键打开 | `Models.cs`、`AppServices.cs`、`Dialogs.cs`、`zh-Hans.json` |
| `9f1c7ab` Ship the thin weights, and start in one | 打包 JetBrains Mono ExtraLight/Light，默认 **JetBrains Mono Light 13px**；字体列表按“由细到粗”排 | `TerminalFonts.cs`、`Models.cs`、`TerminalView.cs`、`Fonts/JetBrainsMono-*.ttf`、`NOTICE`、`tests` |
| `6b89499` Make Windows build portable by default using ./data directory | 默认绿色便携模式：所有配置、日志、下载统一放 `elio.exe` 同级 `data/`；README 明确仅面向 Windows 平台 | `README.md`、`JsonFileStore.cs`、`ProgramBuildSettings.cs` |
| `Windows 体验打磨（提交 15）` | 汉字点阵锐利渲染、对齐 MobaXterm `BoldAsFont=0`、字宽比例/像素锐利/负行距字距滑杆、修复 `Alt+F4` 关窗与自动聚焦、默认关闭命令建议 | `Program.cs`、`TerminalFonts.cs`、`TerminalRenderer.cs`、`TerminalView.cs`、`Models.cs`、`AppServices.cs`、`Dialogs.cs`、`ElioStyle.cs`、`MainWindow.axaml.cs`、`WorkspaceView.cs`、`zh-Hans.json` |
| `Windows 渲染与 IME 修复 + MobaXterm 化` | 修复 Windows 10 下 `WinUIComposition` 旧帧闪回与 `TerminalView` 渲染线程调 IME；修复 `agy` 等 Kitty 键盘协议下中文标点双发（`,，`/`.。`）；新增 MobaXterm 风格紧凑「会话设置」弹窗、最左侧竖排图标栏 + 左侧 SFTP 面板、独立标题栏/菜单栏、`Quick connect...` 与标签栏 `+` 按钮 | `Program.cs`、`TerminalView.cs`、`Dialogs.cs`、`MainView.axaml.cs`、`MainWindow.axaml`、`WorkspaceView.cs`、`zh-Hans.json`、`README.md` |

### 提交 1：中文输入的根因

`TerminalView` 原本只在 `AppServices.MobileLayout`（Android / iOS / `ELIO_MOBILE_UI=1`）时注册
`TextInputMethodClient`。没有它，Avalonia 的 Win32 后端会执行 `ImmAssociateContext(hwnd, NULL)`
（见 `src/Windows/Avalonia.Win32/Input/Imm32InputMethod.cs` 的 `SetClient` / `DisableImm`），
于是终端拿到焦点时整个窗口没有输入法上下文：候选框不弹，拼音字母原样进 shell。

改动：无条件注册；`CursorRectangle` 由"左下角 1px"改成真实光标格（用 `_drawnCursorX/Y` 与
`TerminalFonts.CellWidth/Height` 算），并在每次重绘发现光标移动时 `RaiseCursorRectangleChanged()`，
这样候选窗跟着光标走。`SupportsPreedit` 仍为 `false`（组字串由系统输入法小窗显示）。

### 提交 2：行距 / 字距

`TerminalFonts` 原来 `CellWidth = MeasureText("M")`、`CellHeight = Descent - Ascent`，即完全由字体度量决定。
现在两个新参数：

```csharp
CellWidth  = round((MeasureText("M") + letterSpacing) * scale) / scale;
CellHeight = ceil((Descent - Ascent + lineSpacing) * scale) / scale;
Baseline   = round((-Ascent + lineSpacing / 2) * scale) / scale;   // 文字在格子里垂直居中
```

缓存键从 `(scale, size)` 变成 `(scale, size, lineSpacing, letterSpacing)`，否则改了设置不会重算。
渲染、鼠标命中、选区、IME 候选框定位全部只读 `CellWidth/CellHeight/Baseline`（46 处引用），所以改这一处就全生效。

### 提交 3：设置面板

`AppSettings` 新增 `TerminalLineSpacing`（默认 `2`，0–12）和 `TerminalLetterSpacing`（默认 `0`，0–4）。
设置面板里原来那个 `Font size` 文本框换成 `Slider + 数值`，并新增两条滑杆；拖动时调用新增的
`AppServices.PreviewSettings()`（只发 `SettingsChanged`，不写盘）让背后所有终端立即重排；点"保存"才写
`settings.json`，取消（含右上角 ×）则把三个值还原并再预览一次。

### 提交 4：简洁窗口

`AppSettings.SimpleInterface`（默认 `true`）为真时：
- 侧栏不显示 Localtonet 面板，底部按钮只留 设置 / 密钥库 / 快捷键 / 命令面板；
- 命令面板（`Ctrl+Shift+P`）过滤掉 Sync、云设备、工作区、分享终端、AI 面板条目；
- 源标签页仍在（`Elio.Sync`、`Elio.Localtonet` 工程没删），只是界面不露出。

改动在下一次启动窗口时生效（和"浅色界面"一致）。

### 提交 5：组字期间的按键

`SupportsPreedit` 改成 `true` 之后，Avalonia 会把正在组的那串字（拼音）通过 `SetPreeditText` 告诉客户端。
`TerminalView` 记下它，并在 `OnKeyDown` / `OnKeyUp` 里**先于一切处理**把按键标成已处理并返回：
组字期间 Backspace 只删除拼音字母，不会删掉终端里已有的字；Enter、方向键也不会被送两遍。
终端自己不画组字串（系统输入法的小窗照旧显示），`SetPreeditText(null)` 一到就恢复转发。

### 提交 6：高亮规则

原来的规则只能给匹配项加一层底色，而且必须写成正则。现在一条规则的格式是

```
#ff5555 错误                      # 前景色 + 要匹配的字（纯字母数字按整词匹配）
#ff6b6b/#3a1111 (error|fatal)   # 前景色/底色 + 正则
错误                              # 不带颜色就用心里的默认色
```

- 纯字母数字的词会被 `...` 包起来，`error` 不会命中 `errors`；含正则元字符或**非 ASCII（中文等）**的按字面/正则直接匹配（中文没有词的边界）。
- 匹配的格子**前景色**被改掉（`TerminalRenderer.BuildHighlights` 写进该行的格子副本，`BuildText` 会在颜色变化处断开文本 blob），底色则用 `HighlightAlpha`（0xA0）画一层。
- 新装用户的默认规则由 `Core/HighlightPresets.cs` 提供：错误（红/暗红底）、警告（琥珀）、成功（绿）、info（蓝）、debug（灰）、IP（紫）、URL（蓝）、耗时（灰）；老配置可在设置里点「添加常用规则」追加。
- 规则编译抽到 `Elio.UI/Terminal/HighlightRules.cs`，并补了 6 个单元测试。

### 提交 7：SFTP 面板与远端跟随

- `AppSettings.OpenFilesWithSsh`（默认 `true`）：SSH 会话连上后，如果这个标签页还没有文件面板，就在右边插入一个（`WorkspaceView.OpenFilesForNewSessionAsync`，失败不影响终端）。
- 远端 cwd 跟随：`TerminalSession.WorkingDirectoryChanged`（OSC 7）以前只喂给本地终端，现在远端也接；`ReportedDirectory.ToRemotePath` 取 `file://host/path` 里的路径交给 `FilePanel.NavigateAsync`。
- 远端 shell 不会自己发 OSC 7，所以 `ShellIntegration.Bash` / `Zsh` 里补了 `printf ']7;file://%s%s\' ...`。**需要先用命令面板里的「Mark commands in this shell」把集成打进远端 shell**，这一步之后文件夹才跟随（和 OSC 133 的 prompt 跳转同一个开关）。
- 设置里可以关掉自动打开（`Open a server's files beside its terminal`）。

## 三、构建、测试、打包

需要 .NET 10 SDK（仓库是 `net10.0`；本机 SDK 9.0.304 不够）。

```powershell
# 装到本机目录（不需要管理员）
iwr https://dot.net/v1/dotnet-install.ps1 -OutFile $env:TEMP\di.ps1
& $env:TEMP\di.ps1 -Channel 10.0 -InstallDir D:\tools\dotnet10
$env:PATH = "D:\tools\dotnet10;" + $env:PATH

cd <repo>
dotnet build src/Elio.Desktop/Elio.Desktop.csproj -c Release
dotnet test  tests/Elio.Tests -c Release            # 2349 passed / 16 skipped
dotnet publish src/Elio.Desktop/Elio.Desktop.csproj -c Release -r win-x64 -p:Version=0.3.0-local
```

产物：`src/Elio.Desktop/bin/Release/net10.0/win-x64/publish/elio.exe`（单文件、自包含、约 26 MB，
`ghostty-vt.dll`、Skia、HarfBuzz 都在里面，目标机不用装 .NET）。

`-r <rid>` 时 csproj 自动开 `PublishSingleFile + PublishTrimmed + SelfContained`，无需额外参数。

数据目录：默认即绿色便携模式，所有配置、服务器库、缓存、插件均落在 `elio.exe` 同级的 **`data\`** 目录（含 `data\logs`、`data\downloads`、`data\plugins`）；若同级已存在旧版 `ElioPortable\` 仍向下兼容；`ELIO_DATA_DIR` 环境变量优先级最高（用于单测隔离）。

默认中文界面：设置 → 语言 → `简体中文`（重启生效），或直接改 `settings.json` 的 `"Language": "zh-Hans"`。

### 提交 8：两侧都可以收起来

- **服务器列表**：`Ctrl+Shift+A`（命令面板里的「显示或隐藏服务器列表」、终端右键菜单同一项）收起/展开；宽度在收起时是 0，终端吃满整行；状态写进 `settings.json`（`SidebarVisible`），下次启动保持。手机布局有自己的抽屉，不受影响。
- **文件面板**：`Ctrl+Shift+G`（或右键菜单「显示或隐藏服务器文件面板」）——有就关（关之前照旧会问"传输未完成/未保存的编辑"），没有就开。
- 手动关掉文件面板的标签页会记住（`WorkspaceTab.FilesHidden`），会话重连时**不会**再自动弹出来，除非你再按一次。
- 为什么不给 `Ctrl+B`：那是 tmux 的前缀键，被窗口级快捷键吃掉会让 tmux 用户难受。

### 提交 9：鼠标也能收放，双击标题栏最大化

- **标题栏左侧**多了一个「☰」按钮：点一下收起/展开服务器列表；**标题栏右侧**多了一个「文件夹」按钮：点一下收起/展开当前会话的文件面板（只有 SSH 会话才显示这个按钮，本地终端不显示）。
- 两个按钮在标签栏里，**列表收起后也在**，所以永远找得到回来的路；键盘那两套快捷键、右键菜单、命令面板都还在。
- **双击标题栏空白处**现在会最大化 / 还原窗口。原因是上游的标题栏把第一次按下的点击直接交给了 `BeginMoveDrag`，拖动循环把第二下吞掉了，`DoubleTapped` 永远等不到。现在改成在同一次 `PointerPressed` 里按 `e.ClickCount` 分支：1 = 拖动窗口，2 = 最大化/还原。

### 提交 10：抄 MobaXterm 的语法着色（逆向取证）

目标文件：`D:\MobaXterm_Portable_v26.4\MobaXterm_Personal_26.4.exe`
（SHA-256 `c581f9313c56c4b848d652420a04e3fb45cebbe3111ce02bb8a92343f01d87e4`，PE x86，Delphi）。
工具：REA + Ghidra 12.1.4（`open_binary` / `search_strings` / `xrefs` / `resolve_containing_procedure` / `procedure_pseudo_code`），
外加直接读二进制字符串（Delphi 的窗体与数据块是 cp1252 编码，`strings` 能整段取出）。

**它到底是怎么实现的（有地址为证）**

| 发现 | 证据 |
|---|---|
| 设置项叫 `SyntaxType`（在 `[Colors]` 里，你的 ini 是 `SyntaxType=1`） | ini `MobaXterm.ini:261`；exe 字符串 `SyntaxType` @ file `0x4b3a38`、`0x8b4638` |
| 一个「语法定义」= 有序的一串正则，每条绑定一个终端属性 | 定义数据块：名称 `Custom: Unix shell` @ `0x49e1ac`，后跟两条 URL/注释/变量等正则 |
| 属性只有 8 种：`Underline` `Red` `Green` `Yellow` `Blue` `Magenta` `Cyan` `Blinking` | TFormSyntax 字段名 @ `0x49f284..0x49f2f4` |
| 关键字定义不用写正则：每种颜色一个逗号列表，工具自己拼边界 | 模板 `[^A-Za-z_&-](RedKeyword1|RedKeyword2)[^A-Za-z_-]` @ `0x49d110`；列表 `RedKeyword1,RedKeyword2` @ `0x49d2fc`；拼接前缀 `[^A-Za-z_-](` @ `0x4b3fd8`、后缀 `)[^A-Za-z_-]` @ `0x4b400c` |
| 还有 `UseRegex` 与 `CaseSensitive` 两个开关 | 字段名 @ `0x49f270`、`0x49f308`/`0x4b3fa0` |
| 自定义定义存成 `syntax\*.syn` 文件，可导入/导出（导出文件头注释 `# terminal syntax highlighting`） | `.syntax\` @ `0x4b403c`、`.syn` @ `0x4b4050`、`.msyn` @ `0x49f6cc`、头注释 @ `0x6628d4` |
| 内置定义 5 套：`(Standard keywords (OK/warning/error/...)`、`Unix shell script`、`Cisco (network configuration)`、`Perl syntax`、`SQL syntax` | 下拉框 Items @ `0xf540cb`、`0xf5410f/0xf54135/0xf54148/0xf54167/0xf54174` |
| 正则里 `¨` 是「行边界」哨兵（不是内容），`[^¨]` 等于「任意字符」 | 例：注释 `(¨( *)?#[^¨]+)+` @ `0x49e264`、控制字 `[ ;¨\(](for(each)?|...)[ ;¨\)]` @ `0x49e344` |
| 只有匹配的**第一个捕获组**被上色（边界字符不进颜色） | 全部内置模式都是「边界在组外、词在组内」的形状，例如 `[^A-Za-z_&-](accepted|...)[^A-Za-z_-]` @ `0x49da3c`；推断项，见下方说明 |

**内置「标准关键字」的词表（原文照抄，十二种语言的同义词）**

- OK/成功（绿）：`accepted allowed enabled connected erfolgreich exitoso successo sucedido framgångsrik successfully successful succeeded success` + `true yes ok`
- 警告（黄）：`[-w...] caught signal N cannot ...(connection to X) closed/terminated/stopped/not responding, exited, not found, out of space, low memory, unknown, disabled, disconnected, deprecated, refused, advertencia, avvertimento, attention, warnings, achtung, aviso, varoitus, upozorenje, peringatan, uyari, varning, avertissement, (WW), could not, unable to` 等
- 错误（红）：`rejected, session closed, does not match/exist, bad/wrong/incorrect/improper/invalid/unsupported descriptor|alloc|address|argument|parameter|setting|length|filename, not properly, denied/disallowed/refused/failed/failure, no ... found, segfault, corruption, overflow, underrun, not ok, unimplemented, fehlers, errore, errors, erreurs, fejl, virhe, greška, erro, crash, core dump, (EE), (NI)` + `false no ko down inactive` + `administratively down`
- 提示（青）：`last login:, launching, checking, loading, creating, building, important, booting, starting, notice, informational, informations, info, note, (II), (!!)`
- 地址（品红）：`localhost` / IPv4 / `null` / `none`
- 链接（蓝 + 下划线）：`http(s)://...`

完整 941 字符的错误正则和其他四套定义（shell/Cisco/Perl/SQL）已按原词表搬进 `src/Elio.Core/HighlightSyntax.cs`。

**我们照搬的与做出取舍的**

- 照搬：定义 = 有序规则；8 种属性（`Blinking` 未实现，改为忽略，因为 Elio 的单元格没有闪烁属性 → 只做了颜色 + 下划线 + 底色）；`[^A-Za-z_&-](...)[^A-Za-z_-]` 的边界语义；大小写开关；正则里**只给第 1 组上色**；五套词表。
- 取舍 1：`¨` 哨兵改写成 `(?:^|...)` / `(?:...|$)` 的边界，Elio 是逐行匹配，行边界天然就有。
- 取舍 2：MobaXterm 只上色「新输出」，我们按行重绘，历史回滚里也是带色（更接近 Windows Terminal 的观感）。
- 取舍 3：颜色取它默认配色里的亮色变体（`#FF6060` 红、`#18ED93` 绿、`#DEDC12` 黄、`#1BBAE9` 蓝、`#FF7DFF` 品红、`#8EDDF4` 青），因为 Elio 默认深色背景。
- 未照搬：`Blinking`；`.syn` 文件的导入导出（我们的定义在 `settings.json` 里，可加，但没做）。

**「只给第 1 组上色」的置信度**：这是从全部内置模式的结构推断（边界字符一律在组外，且它不做底色，所以视觉上边界字符若被上色只会在标点上留下颜色）。我们按第 1 组实现：既符合它的写法，也避免我们支持的底色溢到空格/标点上。

### 提交 11：更瘦的字体，和 `for` 也要着色

**取证（为什么它更瘦）**

- `MobaXterm.ini` 的 `[Font]` 段：`Font2=MobaFont`、`FontHeight2=10` —— 终端默认是 **MobaFont、字号 10**（≈13px）。
- 从 exe 里把字体资源掏出来（PE 资源的 `RCDATA` 组，名字 `MOBAFONT` @ RVA `0x913420`，5880 字节；另有 `MOBAFANTA`、`MOBAFIRA`）：
  这三个都是 TTF，`family=MobaFontSmall`，`copyright = "MobaFont - Copyright 2012 Mobatek - Based on the great "Bitstream Vera Sans Mono" by Bitstream, Inc."`，
  `unitsPerEm=2048`、`advance=1233` → **0.602 em**，与 JetBrains Mono 的 0.60 em 几乎一样宽，而且资源里只有 11 个字形（是个子集）。
- 结论：它不"窄"，是**笔画细 + 字号小**。Vera/DejaVu 系的 mono 字形比 JetBrains Mono 细一圈，再配合 10pt 的尺寸，就是截图里那个观感。

**做法**

- 没有搬 MobaFont：它是 Mobatek 自己的衍生字体（版权归 Mobatek），不适合打包分发。改打包 **DejaVu Sans Mono**——同样源自 Bitstream Vera，笔画细，许可允许再分发（Bitstream Vera License，全文放进 `src/Elio.UI/Fonts/LICENSE-DejaVu.txt`，`NOTICE` 里也加了一条）。
- 默认字体改为 `DejaVu Sans Mono`，默认字号 `14 → 13`，行距默认仍是 +2px（新装用户直接就是这个观感；老 `settings.json` 保持你原来的值，去设置里换即可）。
- 设置 → **终端字体**：下拉里是「自带的两个（JetBrains Mono / DejaVu Sans Mono）+ 本机所有等宽字体」（等宽判定是拿 `M` 与 `i` 的宽度比出来的），选中即预览；字体名写在 `settings.json` 的 `TerminalFont`，找不到的字体会回落到 JetBrains Mono。
- **`for` 没着色的原因**：MobaXterm 的默认语法定义（`SyntaxType=1`）在数据块里叫 `Custom: Standard keywords + Shell syntax`（@ `0x4a07ac`）——**标准关键字和 shell 语法是同一套**。我们之前把 `standard` 只映射成关键字那部分，所以 `for/if/fi` 没颜色。现在 `standard` = 关键字 + shell 词表，`for`、`if`、`fi`、`$f` 都会着色（有单测守着）。

### 提交 12：SFTP 面板改成按需打开

- `AppSettings.OpenFilesWithSsh` 默认 **false**：连上 SSH 服务器后**不再**自动在旁边弹出文件面板。
- 需要时三种开法：标题栏右侧的**文件夹按钮**（只在 SSH 会话出现）、终端**右键菜单**「显示或隐藏服务器文件面板」、快捷键 `Ctrl+Shift+G`。
- 老配置文件里这条是 `true`（那是我们上一版的默认值写进去的），所以给 `AppSettings` 做了版本迁移：`CurrentVersion 1 → 2`，读到版本 1 的文件时只把这一项改回 `false`，其余设置原样保留（`AppServices.BroughtUpToDate`）。用户自己勾上的会被下一次保存写回 `true`。
- 设置里的开关仍然保留，文案改成「连上服务器就自动在旁边打开文件面板（不勾选则按需打开）」。

### 提交 13：更细的笔画（实测过的）

上一版换成 DejaVu Sans Mono 后你仍然觉得不够细，这次直接量了。

**实测方法**：用 SkiaSharp 以 13px、`Antialias + Slight hinting + Subpixel`（和终端渲染完全一样的参数）把字母 `l` 画到 alpha 位图上，
统计墨迹像素数与竖笔最宽处：

| 字体 | `l` 墨迹像素 | 说明 |
|---|---|---|
| Bitstream Vera Sans Mono | 35 | MobaFont 就是它的衍生（exe 资源 `MOBAFONT` 的版权串自证） |
| DejaVu Sans Mono | 35 | 上一版的默认，和 Vera 同源 |
| JetBrains Mono（Regular 400） | 31 | |
| **JetBrains Mono Light（300）** | **17** | 差不多细一半 |
| JetBrains Mono ExtraLight（200） | 16 | 和 Thin 几乎一样 |

**结论**：想细，关键是**字重**，不是字体宽度（三者 advance 都是 0.60 em）。MobaXterm 亲自用的是 Mobatek 从 Vera 裁出来的 MobaFont（版权归 Mobatek，不打包），
所以我们的做法是把 JetBrains Mono 的 Light / ExtraLight 两个字重打包进来（OFL，同名同许可），**默认 JetBrains Mono Light @13px**。

- 字体下拉的顺序改为「由细到粗」：`JetBrains Mono ExtraLight → Light → JetBrains Mono → DejaVu Sans Mono → 本机等宽字体`；
- 细字重的「粗体」映射到上一档（Light 的 bold = Regular，ExtraLight 的 bold = Light），所以终端里加粗仍然看得出来；
- 单测覆盖：四个自带字体都能加载、默认值必须是一个自带的字体名。

想更细就选 ExtraLight，想更结实就选 JetBrains Mono / DejaVu。

### 提交 14：默认绿色便携（`./data`）与 Windows 平台约定（`6b89499`）

- **目标平台**：在 `README.md` 顶部明确仅面向 Windows（`win-x64` / `src/Elio.Desktop`）进行开发、构建与演进。
- **默认绿色便携**：
  - `ProgramBuildSettings.PreserveDataBesideTheProgram` 默认改为 `true`（不再需要传 `-p:PortableMode=true`）。
  - `ElioPaths.DataDirectory` 在便携模式下默认使用 `elio.exe` 同级 **`data`** 目录（兼容已存在的 `ElioPortable`），`ElioPaths.LogDirectory` 统一归拢到 **`data\logs`**，`DownloadDirectory` 归拢到 **`data\downloads`**，`IsPortable` 同步返回 `true`。
  - 随处复制提示：同机同用户复制目录所有数据与密码无缝带走；跨电脑复制时配置/服务器列表等均直接带走，`vault.key` 因 Windows DPAPI 绑定用户，在新电脑需重新输入一次密码。

### 提交 15：Windows 字体渲染对齐 MobaXterm + `Alt+F4` 与自动聚焦修复

1. **Windows 汉字清晰度与紧凑间距（`TerminalFonts.cs`、`Dialogs.cs`、`ElioStyle.cs`）**：
   - Windows 终端字体渲染配置改为 `SKFontEdging.Antialias` + `SKFontHinting.Full` + `Subpixel = false` + `EmbeddedBitmaps = true`：既避免 ClearType 在黑底白字下撑粗英文笔画，又让 `NSimSun` / `SimSun` 触发 1px 超细锐利嵌入点阵。
   - CJK Fallback 优先级显式指定为 `Sarasa Mono SC` → `Sarasa Fixed SC` → `NSimSun` → `SimSun` → `DengXian` → `Microsoft YaHei UI` → `Microsoft YaHei`，并传 `zh-Hans` 语言标签给 `MatchCharacter`。
   - **排版微调能力**：汉字 Fallback 保持与主字体一致的字号以确保 1px 点阵最锐利；设置面板「行距（Line spacing）」放宽为 **`-4 ~ 12`**、「字距（Letter spacing）」放宽为 **`-2 ~ 4`**，并保留「**字宽比例（Font width scale，`0.80 ~ 1.30`，默认 `1.0`）**」滑杆（仅在非 `1.0` 时设置 `SKFont.ScaleX`，默认 `1.0` 时不影响点阵锐度）；新增「**像素锐利模式（关闭字体抗锯齿）**」复选框（`TerminalCrispPixels`，启用后设为 `SKFontEdging.Alias`，近似 MobaXterm `NONANTIALIASED_QUALITY` 效果，支持实时预览）。
   - UI 界面字体 `ElioStyle.Font` 增加 `Microsoft YaHei UI, Microsoft YaHei`，让侧栏等界面中文更清晰。
2. **对齐 MobaXterm `BoldAsFont=0`（`Models.cs`、`TerminalRenderer.cs`、`TerminalView.cs`、`AppServices.cs`、`Dialogs.cs`、`zh-Hans.json`）**：
   - `AppSettings` 新增 `BoldAsFont`（默认 `false`），ANSI 粗体文本（如 CLI 底部的 `Keyboard:`、`enter`、`f2`、`tab` 等）不再切换粗体字形，保持与 MobaXterm 一致的纤细观感；设置面板提供「粗体文字使用粗体字形」复选框支持实时预览。
   - `TerminalLineSpacing` 默认值由 `2` 调为 `0`，行高更紧凑。
3. **修复 Windows 下 `Alt+F4` 不关闭窗口（`Program.cs`、`MainWindow.axaml.cs`、`TerminalView.cs`）**：
   - 原因：其一 `TerminalView.OnKeyDown` 会吃掉 `Alt+F4`；其二在 Windows 中文输入法激活时，`WM_SYSKEYDOWN` 的 `wParam` 可能变成 `VK_PROCESSKEY (0xE5)`、Avalonia `e.Key` 变成 `Key.ImeProcessed`，仅判断 `e.Key == Key.F4` 仍会漏掉。
   - 修复：在 `Program.cs` 通过 `Win32Properties.AddWndProcHookCallback` 在 Win32 消息入口直接拦截 `WM_SYSKEYDOWN` + `Alt` 标志位 + (`VK_F4` 或 `VK_PROCESSKEY` 且硬件扫描码 `0x3E`) 调用 `window.Close()`；并在 `MainWindow` 与 `TerminalView` 同时兼容 `e.PhysicalKey == PhysicalKey.F4`。
   - 备注：关闭当前窗格/标签页的默认快捷键为 `Ctrl+Shift+W`（保留 `Ctrl+W` 给终端删词，可在 `Ctrl+Shift+K` 快捷键设置中自行修改）。
4. **修复打开/切页/连上终端后无输入焦点（`MainWindow.axaml.cs`、`WorkspaceView.cs`）**：
   - `MainWindow.Opened` 不再无条件 `Focus(null)`：若已有恢复的活动标签直接 `View.Workspace.FocusActive()`，无标签时才清焦点；`Activated` 切回窗口且无焦点时自动归还焦点给活动终端。
   - `TerminalPane.FocusContent()` 在同步 `View.Focus()` 后追加 `Dispatcher.UIThread.Post(..., DispatcherPriority.Input)` 二次聚焦，解决双击左侧服务器、点击标签页时鼠标释放把焦点抢走的问题。
   - `OnSessionStarted` 会话连通瞬间自动聚焦当前活动终端；自动旁开 SFTP 文件面板时 `InsertBeside(..., activate: false)` 不再抢走终端焦点。
5. **默认关闭终端历史命令建议（`Models.cs`）**：
   - `AppSettings.SuggestCommands` 默认值改为 `false`，避免在 `agy` / `claude` 等交互式 CLI 中输入 `/` 等斜杠命令时弹出 Elio 自己的建议浮窗挡住程序原菜单；需要时可在设置中重新勾选。
6. **修复输入和删除时屏幕闪动（`TerminalRenderer.cs`、`TerminalView.cs`）**：
   - **合并单帧行布局**：`BuildRow` 不再先用未着色的行调用 `LayOut` 后再被 `PaintInput` 的 `Unpaint` + 重绘覆盖，改为标记 `_dirtyRows` 并在 `PaintInput` 之后统一 `FlushDirtyRows()`，每帧对变更行最多执行一次 `LayOut`（避免输入/删除时反复销毁重建 `SKTextBlob`）。
   - **移出渲染租约中的 IMM32 调用**：将 `DrawOperation.Render` 中同步调用的 `_ime?.CaretMoved()` 改为与 `RestartBlink()` 一起通过 `Dispatcher.UIThread.Post` 在渲染完成后执行，避免在 `ISkiaSharpApiLease` 绘制期间重入 Windows 输入法 API。
   - **合并高频重绘请求**：`session.Changed` 通过 `_redrawPending` 原子标记去重，避免连续输入/退格回显时向 UI 队列堆积重复的 `InvalidateVisual()`。
7. **彻底修复输入法标点重复输入（`TerminalView.cs`）**：
   - 根因：提交 `0b5ea3c` 虽然增加了 `IsPunctuation(key)` 判断（当输入法接管标点键导致 `e.KeySymbol` 为空/`printable == false` 时仍识别为 `punctuation = true`），但下面放行到 `OnTextInput` 的条件仍写成了 `if (printable && ctrl == alt && (!everyKey || punctuation))`，导致 `printable == false` 时直接穿透并发送了原始 ASCII 标点，出现 `/？`、`,，`、`.。`。
   - 修复：将条件改为 `if ((printable || punctuation) && ctrl == alt && (!everyKey || punctuation))`，标点键统一交给 `OnTextInput` 输出；同时将 `Shift + Digit0..9`（`！`、`￥`、`……`、`（`/`）` 等）、小键盘符号键（`+ - * / .`）和 `Intl*` 标点键一并纳入 `IsPunctuation`。

### 提交 16：Windows GDI 字形图集渲染（`feat/gdi-glyph-atlas`）

- 新增 `src/Elio.UI/Terminal/GdiGlyphCache.cs`（仅 Windows 生效，Linux/macOS 继续走 Skia）：
  - 通过 `AddFontMemResourceEx` 将内置字体（`DejaVu Sans Mono`、`JetBrains Mono` 各字重）临时注册给 Win32 GDI（不写系统字体目录，进程退出自动释放）。
  - 使用 Win32 GDI `ExtTextOutW` + `CreateDIBSection` 将英文与汉字（`NSimSun`）光栅化为 1:1 物理像素位图缓存，并配合「像素锐利模式」切换 `NONANTIALIASED_QUALITY (3)` / `ANTIALIASED_QUALITY (4)`。
  - **实测修正汉字方正度与间距**：为 `NSimSun` 显式传入 `cWidth = _cellWidthPx`（实测 `h=13` 时，`w=0` 下「你」仅 11px 墨宽/5px 空隙，`w=8` 下达 14px 墨宽、正好填满 16px 双格且方正紧凑），并独立计算 `_cjkVerticalOffsetPx` 与英文行垂直居中对齐。
  - `TerminalRenderer` 以最近邻采样（`SKFilterMode.Nearest`）+ `SKColorFilter` 着色贴图，并将 `canvas.TotalMatrix` 平移量对齐到整数物理像素（消除边框或分数 DPI 引起的 0.5px 偏移）；缺失字形（箭头、制表符、Emoji 等）和复合字簇自动回落给 Skia `SKTextBlob`，不丢任何字符。
- `AppSettings.UseWin32Gdi`（默认 `true`，设置面板提供「使用 Windows GDI 渲染文字（MobaXterm 同款锐利字体）」开关，支持实时预览与取消回滚）。
- 设置面板新增「**恢复默认显示设置**」按钮，一键将字体、字号、行距、字距、字宽比例、连字、粗体字形、像素锐利模式、Windows GDI 渲染重置为 `new AppSettings()` 默认值并实时预览（点取消仍可回滚）。

## 四、手工验收清单

1. **中文输入**：打开本地 shell（`Ctrl+Shift+L`），输入法打中文 → 候选框出现在光标处而不是窗口左下角；
   上屏后终端里是对的汉字；`vim` 里也正常；SSH 会话里同样正常。
2. **字号**：设置 → 字号滑杆拖动 → 背后终端实时变大变小；`Ctrl + =` / `Ctrl + -` / `Ctrl + 0` 同样有效；
   `Ctrl + 滚轮`也能缩放。改完点保存，重启后保持。
3. **行距**：行距滑杆拖到 6 左右，行间距明显变宽且文字仍在格子中间垂直居中；拖到 0 回到上游原样。
4. **字距**：字距拖到 1 时字符之间出现空隙；`vim` 里的表格线仍对齐（不超过 1 建议不动）。
5. **取消不落盘**：改三个滑杆后按取消 → 终端立刻回到原字号/行距；再进设置确认滑杆还是原值。
6. **简洁窗口**：默认看不到 Localtonet 面板和 Sync/工作区按钮；设置里关掉"简洁窗口"后重启 → 全部回来。
7. **字体**：设置 → 终端字体，默认应是「JetBrains Mono Light」、字号 13 —— 笔画明显比 DejaVu/Regular 细；切到「JetBrains Mono ExtraLight」更细，切到「DejaVu Sans Mono」回到上一版观感 —— 和 MobaXterm 截图比，笔画更细、字更小一号；把字体换成 JetBrains Mono 能明显看出更粗更方。
8. **语法着色**：设置 → 语法高亮 选「标准关键字」→ 终端里 `echo ERROR ok WARN 10.0.0.1 INFO done` 一行里错误红、`ok/done` 绿、WARN 黄、IP 品红、INFO 青、URL 带下划线；换成 `Unix shell script` 后 `# 注释` 变灰、`$HOME`/`${X}` 变黄、`if/then/fi` 变绿；Local shell 与 SSH 都应生效。把语法高亮改成「无」应当只剩程序自己的颜色。
7. **鼠标收放**：标题栏左边的 ☰ 点一下列表收起、再点展开；连一台 SSH 服务器，标题栏右边出现文件夹按钮，点一下文件面板收起/展开；本地终端看不到那个按钮。双击标题栏空白处 → 最大化，再双击 → 还原（拖动标题栏仍能移动窗口）。
7. **两侧收放**：`Ctrl+Shift+A` 收起左侧列表（终端铺满），再按回来；`Ctrl+Shift+G` 收起右侧文件面板，再按回来；重启后列表的显隐状态保持。
7. **中文退格**：输入法里打 `nihao`，按 Backspace 只删拼音字母，终端里已有的字不动，**屏幕上不出现旧字闪回**；再按 Enter 上屏，只上屏一次。删已上屏的中文（终端里的字）时应当只有一次干净的重绘。
8. **高亮**：`echo ERROR failure at 10.0.0.1 WARN deprecated INFO https://example.com done 12ms` 一行里，错误红/暗红底、WARN 琥珀、IP 紫、URL 蓝、`12ms` 灰；设置里点「添加常用规则」可给老配置补上。
9. **SFTP**：双击一台 SSH 服务器 → 连上后**不会**自动出现文件面板；点标题栏右侧的文件夹按钮（或右键「显示或隐藏服务器文件面板」）才打开，打开后**只有服务器目录**（没有本机那一栏）；上传/下载都还在，下载落到「下载」文件夹；在终端里 `cd /var/log` 回车（先执行过一次「Mark commands in this shell」）→ 面板跟到 `/var/log`。设置里关掉「只显示服务器的目录」可切回左右两栏复制模式。
10. **老行为**：滚动历史、选区复制、`vim`、`btop`、中文粘贴、SSH 密码自动填充都没变。
11. **绿色便携**：运行 `elio.exe` 后同级自动生成 `data\` 目录（含 `settings.json`、`hosts.json`、`logs\`、`downloads\`），不再写入 `%LOCALAPPDATA%\Elio`。
12. **Windows 字体与细体**：汉字清晰无糊感、间距紧凑；`Keyboard:` / `Conversations` 等粗体标签保持细体（设置里勾选「粗体文字使用粗体字形」可实时切换）；设置里「字距」支持拉到 `-1` 进一步收紧。
13. **`Alt+F4` 与自动聚焦**：任意状态下按 `Alt+F4` 立即关闭窗口；启动恢复标签、双击服务器、点击切换标签后，光标直接聚焦，无需鼠标点击即可立刻敲键盘输入。

## 五、已知限制 / 坑

- **组字串不内联**：`SupportsPreedit = false`，拼音还没上屏时由系统输入法自己画那个小横条；要像 VS Code
  那样把拼音画在终端里，需要 `SupportsPreedit = true` + `SetPreeditText` + 在 `TerminalRenderer` 光标右侧
  画组字串（可复用 `InputHighlight` 的重绘路径），属下一步。
- **行距会切块字符**：`▀▄█` 这类块元素按 `CellHeight` 画，加了行距后行与行之间会出现 1–3px 缝隙，
  `btop`/`htop` 的边框能看出来。要彻底解决得按 ghostty 的做法把块字符自己扩高。
- **字距不要贪大**：等宽格子里额外加宽会让 `vim` 的表格、box-drawing 线错位，建议 ≤ 1px。
- **文件面板两种形态**：默认只显示远端（`FilesRemoteOnly=true`），本机一侧仍在后台列目录，用作下载落点；需要在本机与服务器之间拖拽互拷时，把设置里的开关关掉，恢复左右两栏（或两台服务器之间的复制模式不受影响）。
- **组字期间终端不重绘**：拼音只由输入法自己的小窗显示，终端画面等上屏后才变；这样也避免了“删除时旧字闪回”。
- **远端跟随要先装 shell 集成**：远端 shell 不会自发 OSC 7；不执行「Mark commands in this shell」时文件面板只跟随你手动点开的目录。
- **语法着色按行匹配**：跨行断开的词不算；规则多、行很长时每行会多一次字符串分配（Ghidra 那边同款行为，我们没做增量优化）。
- **高亮是按行匹配**：一个词跨行断开就不算一次匹配；规则过多、行很长时会有额外开销（用的是 NonBacktracking 正则，不会回溯卡死）。
- **组字串不内联**（仍未做）：拼音由系统输入法的小窗显示，终端内部不画；要做到 VS Code 那样需在 `TerminalRenderer` 里把 preedit 画在光标右侧。
- **简洁窗口是启动时读取**：和 `LightInterface` 一样，改完要重启；想在运行中切换就得重建侧栏。
- **单文件 + Trim**：如果以后加了反射重的功能（序列化私有类型、插件），可能被裁掉，
  届时在 csproj 里加 `TrimmerRootAssembly`。
- **Apache-2.0 合规**：改名换 logo 可以，但必须保留 `LICENSE`、`NOTICE`，以及 `vendor/SSH.NET`（MIT）
  和 `ghostty-vt`（MIT）的声明；不要用上游名义宣传。

## 六、跟上上游

```bash
git fetch upstream
git checkout local/terminal-polish
git merge upstream/main          # 或 git rebase upstream/main，按提交粒度冲突好解
```

冲突热点：`src/Elio.UI/Terminal/TerminalView.cs`（我们的改动集中在这里）、`Dialogs.cs` 的
`BuildSettingsDialog`、`Models.cs` 的 `AppSettings`。改上游这四处时优先保我们的语义：
- `TerminalAppearance` 多了 `LineSpacing` / `LetterSpacing` 两个位置参数；
- `TerminalFonts.For(...)` 多了两个可选参数（上游老调用点不用改）；
- `AppSettings` 新字段有默认值，旧 `settings.json` 无需迁移（`IVersionedFile` 版本号没动）。

## 七、下一阶段待办（优先级自定）

1. **把中文用起来顺手**：设置面板加"界面语言"快捷入口（现在藏在设置第二行），并让 `语言` 改动不必重启。
2. **preedit 内联**（见"已知限制"），顺便把候选窗位置在滚动历史时隐藏（`CursorInView` 已具备）；预览串也可以顺便做「候选词高亮」。
3. **每会话字号**：`AppSettings.FontSize` 目前是全局的；要按服务器存，需给 `HostEntry` 加 override，
   在 `WorkspaceView.cs:1948` 组装 `TerminalAppearance` 时合并（参考 VelaShell 的 `SessionTerminalSettings`）。
4. **SFTP 打磨**：双击编辑回传、跟随 cwd 已有，缺的是"保存即上传"的可靠性提示与冲突处理。
5. **打包与品牌**：改名、图标、安装器（Inno Setup / MSIX）、签名；`Directory.Build.props` 里有
   `Product/Company/Copyright` 可改。
6. **可选精简**：真要把 `Elio.Sync` / `Elio.Localtonet` 工程从解决方案里摘掉（现在只是界面隐藏），
   删 `Elio.Desktop.csproj` 的 `ProjectReference` 并清理 `MainView.*.cs` 的调用点即可，但会加大跟上游的合并成本。
