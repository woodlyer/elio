# 本地改造记录（基于 Elio，Apache-2.0）

这个仓库是从 [localtonet/elio](https://github.com/localtonet/elio)（Apache-2.0）拉出来的本地分支，用来做
「更像 MobaXterm、但界面更简单」的中文向终端客户端。上游代码一行未删，只在上面加功能，方便随时跟上游合并。

- 远端：`upstream` → `https://github.com/localtonet/elio.git`（完整历史已 fetch，可直接 merge）
- 工作分支：`local/terminal-polish`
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

数据目录：`%LOCALAPPDATA%\Elio`（`settings.json`、`hosts.json`、`vault*` 等）；
程序旁边有 `data` 目录时自动进入便携模式；`ELIO_DATA_DIR` 可强制指定。

默认中文界面：设置 → 语言 → `简体中文`（重启生效），或直接改 `settings.json` 的 `"Language": "zh-Hans"`。

## 四、手工验收清单

1. **中文输入**：打开本地 shell（`Ctrl+Shift+L`），输入法打中文 → 候选框出现在光标处而不是窗口左下角；
   上屏后终端里是对的汉字；`vim` 里也正常；SSH 会话里同样正常。
2. **字号**：设置 → 字号滑杆拖动 → 背后终端实时变大变小；`Ctrl + =` / `Ctrl + -` / `Ctrl + 0` 同样有效；
   `Ctrl + 滚轮`也能缩放。改完点保存，重启后保持。
3. **行距**：行距滑杆拖到 6 左右，行间距明显变宽且文字仍在格子中间垂直居中；拖到 0 回到上游原样。
4. **字距**：字距拖到 1 时字符之间出现空隙；`vim` 里的表格线仍对齐（不超过 1 建议不动）。
5. **取消不落盘**：改三个滑杆后按取消 → 终端立刻回到原字号/行距；再进设置确认滑杆还是原值。
6. **简洁窗口**：默认看不到 Localtonet 面板和 Sync/工作区按钮；设置里关掉"简洁窗口"后重启 → 全部回来。
7. **老行为**：滚动历史、选区复制、`vim`、`btop`、中文粘贴、SSH 密码自动填充都没变。

## 五、已知限制 / 坑

- **组字串不内联**：`SupportsPreedit = false`，拼音还没上屏时由系统输入法自己画那个小横条；要像 VS Code
  那样把拼音画在终端里，需要 `SupportsPreedit = true` + `SetPreeditText` + 在 `TerminalRenderer` 光标右侧
  画组字串（可复用 `InputHighlight` 的重绘路径），属下一步。
- **行距会切块字符**：`▀▄█` 这类块元素按 `CellHeight` 画，加了行距后行与行之间会出现 1–3px 缝隙，
  `btop`/`htop` 的边框能看出来。要彻底解决得按 ghostty 的做法把块字符自己扩高。
- **字距不要贪大**：等宽格子里额外加宽会让 `vim` 的表格、box-drawing 线错位，建议 ≤ 1px。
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
2. **preedit 内联**（见"已知限制"），顺便把候选窗位置在滚动历史时隐藏（`CursorInView` 已具备）。
3. **每会话字号**：`AppSettings.FontSize` 目前是全局的；要按服务器存，需给 `HostEntry` 加 override，
   在 `WorkspaceView.cs:1948` 组装 `TerminalAppearance` 时合并（参考 VelaShell 的 `SessionTerminalSettings`）。
4. **SFTP 打磨**：双击编辑回传、跟随 cwd 已有，缺的是"保存即上传"的可靠性提示与冲突处理。
5. **打包与品牌**：改名、图标、安装器（Inno Setup / MSIX）、签名；`Directory.Build.props` 里有
   `Product/Company/Copyright` 可改。
6. **可选精简**：真要把 `Elio.Sync` / `Elio.Localtonet` 工程从解决方案里摘掉（现在只是界面隐藏），
   删 `Elio.Desktop.csproj` 的 `ProjectReference` 并清理 `MainView.*.cs` 的调用点即可，但会加大跟上游的合并成本。
