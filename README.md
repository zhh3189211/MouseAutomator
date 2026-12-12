# MouseAutomator — 鼠标连点器与记录器

Windows 独占，C# / .NET 8 + WPF + Win32 P/Invoke。已交付 Core 最小闭环 + WPF 界面 + 6 语言包 + 15 款皮肤 + 单文件 EXE。

> **完全免费、开源（MIT）**：无广告、无内购、不需要注册登录、不联网上传任何数据。详见[免费说明](#免费说明)。

## 下载

到 [Releases](https://github.com/zhh3189211/MouseAutomator/releases) 取 `MouseAutomator-v1.0-win-x64.exe`，双击即用（需 .NET 8 桌面运行时 x64）。

## 截图

左侧动作列表 + 右侧属性编辑器 + 底部可视化时间轴（拖拽色块即可调整前置延时与时长）：

![动作编辑 — 青竹皮肤，中文界面](docs/screenshots/editor-zh-bamboo.png)

同一份脚本换皮肤、换语言立即生效 —— 深空皮肤 + 英文界面：

![动作编辑 — 深空皮肤，英文界面](docs/screenshots/editor-en-deepspace.png)

内置 15 款皮肤（从「皮肤」下拉随时切换），这里抽三款看配色差异：

| 朱砂（浅色） | 墨玉（深色） | 晨曦（浅色） |
|---|---|---|
| ![朱砂](docs/screenshots/editor-zh-cinnabar.png) | ![墨玉](docs/screenshots/editor-zh-inkjade.png) | ![晨曦](docs/screenshots/editor-zh-dawn.png) |

点关闭按钮时的询问框（「本次运行内不再询问」只对当前进程有效，重启后仍会询问）：

![关闭询问框](docs/screenshots/close-dialog-zh.png)

## 运行

```bash
# 运行单文件 EXE（需 .NET 8 桌面运行时 x64；publish/ 不入库，先按下方命令生成一次）
./publish/MouseAutomator.App.exe

# 或源码运行
dotnet run --project src/App/MouseAutomator.App.csproj
```

打包单文件 EXE（约 1.6MB，framework-dependent）：

```bash
dotnet publish src/App/MouseAutomator.App.csproj -c Release -r win-x64 \
  --self-contained false -p:PublishSingleFile=true -p:DebugType=embedded -o publish
```

默认热键：Ctrl+Shift+R 录制 / S 停止录制 / P 执行 / Space 暂停切换 / X 急停 / C 取点。

命令状态会随「选中动作」「动作数量」「录制/播放状态」实时刷新，删除/上移/下移/开始执行按钮不会灰死。取点模式启动后单击屏幕任意位置即写入当前选中动作。

## 配置文件 config.json

程序状态保存在**可执行文件同目录**的 `config.json`（首次启动自动生成；程序目录不可写时退到 `%LocalAppData%\MouseAutomator\config.json`，并在 `SettingsStore.LastError` 记录原因）。

```json
{
  "language": "en-US",          // 默认英语；可选 zh-CN / es-ES / fr-FR / ru-RU / de-DE
  "theme": "bamboo",            // 皮肤 id，见皮肤 JSON
  "windowWidth": 1180,          // 关窗时记录，启动时恢复（只恢复尺寸，不恢复位置）
  "windowHeight": 780,
  "hotkeys": {
    "EmergencyStop": { "modifiers": ["Ctrl", "Shift"], "key": "X" },
    "StartRecording": { "modifiers": ["Ctrl", "Shift"], "key": "R" }
  }
}
```

改语言/皮肤/热键后立即写回；手改文件后重启即生效。文件损坏时按默认值启动（不崩溃），缺失字段自动补默认。

## 托盘与关闭行为

- **单实例**：程序只允许一份在跑。已经开着（哪怕正缩在托盘里）时再双击 EXE，会把已有窗口唤到前台，新进程自己退出（约 150ms）。
- **最小化即收进托盘**：点标题栏最小化后窗口从任务栏消失，录制/执行热键继续生效，首次会气泡提示一次。
- **点关闭按钮**弹出选择框：「退出程序」或「最小化到托盘」。勾选「不再询问」**只对本次运行有效**，重启后仍会再次询问（不会写进 `config.json`）。
- **托盘图标**：左键单击或双击恢复窗口，右键菜单可「打开主界面 / 退出程序」。托盘图标与 EXE、窗口标题栏同源（`Resources/AppIcon.ico`，10 种尺寸 16–256）。
- Windows 11 默认把新托盘图标收进「隐藏图标」浮层，需要常驻时把它拖到任务栏托盘区即可（操作系统行为，程序无法强制）。

## 分层

| 项目 | 职责 | 依赖 |
|---|---|---|
| `src/Core` | 动作模型、执行引擎、录制归一化、版本化存储 | 无 Win32 依赖 |
| `src/Platform.Windows` | SendInput 注入、低级钩子、DPI、热键、屏幕工具 | 依赖 Core |
| `src/App` | WPF 界面：动作编辑器、脚本库、热键设置、屏幕工具、换肤、多语言 | 依赖前两者 |
| `tests/Core.Tests` | 单元与适配层测试（178 项） | 依赖 Core/Platform/App |
| `tools/Smoke` | 真实 Win32 只读烟雾测试 | 依赖 Core/Platform |

## 扩展点

1. **新动作类型**：继承 `ActionBase`，加 `ActionKind` 枚举值，实现 `IActionHandler`，调用 `HandlerRegistry.Register`。调度器无需改动。
2. **多脚本批量管理**：脚本库在 `ScriptStore` 上扩展；执行队列走 `PlaybackEngine` 串行调度。
3. **换肤 / 多语言**：已实现。15 款皮肤来自嵌入式 `skin-themes.json`（8 维度 Token，默认青竹），运行时切换；6 语言包（zh-CN / en-US / es-ES / fr-FR / ru-RU / de-DE）缺失键回退 en-US。

## 关键设计决策

- 坐标统一为**物理像素的绝对屏幕坐标**，基于**虚拟屏幕**（支持负原点、多显示器）。
- 急停走 `PlaybackEngine.EmergencyStop()`，通过 `CancellationTokenSource` 取消；处理器在 `finally` 中释放按键，不会留下按住状态。
- 倍速用 `ScaledClock` 统一缩放所有延时（含 PressMs、拖拽步进、重复间隔）。
- 热键管理器依赖 `IEventSource` 抽象，不绑定具体钩子实现。

## 运行验证

```bash
dotnet build MouseAutomator.sln
dotnet test MouseAutomator.sln
dotnet run --project tools/Smoke/Smoke.csproj
```

烟雾测试只读光标位置/虚拟屏幕/取色，不移动鼠标、不注入输入。

## 已知限制

- 录制过滤：钩子按 `MSLLHOOKSTRUCT.Flags == 0` 过滤**所有注入输入**（含自身回放），因此回放时不必暂停录制，但也意味着脚本/宏工具合成的点击无法用于「取点」——取点需要真实鼠标点击。
- 快捷键：通过低级键盘钩子实现，进程未获得键盘焦点时同样生效；不调用 `RegisterHotKey`，因此不与其他应用的全局热键注册冲突。
- 脚本批量执行为串行，未实现并行。
- `Easing.EaseInOut` 已实现但默认值为 `Linear`；`PressMs` 仅在 `ClickMode.Click` 下生效。
- 单文件 EXE 为 framework-dependent（约 1.6MB），目标机需安装 **.NET 8 桌面运行时 x64**（Microsoft.WindowsDesktop.App 8.0，非仅 .NET Runtime）；未做 self-contained 全量打包。
- 真实鼠标注入的端到端交互尚未在人工监督下验证；自动化验证仅覆盖 Core 调度（假注入器）与 Win32 只读探测。
- 换肤的色彩/字体/圆角/图标 Token 已接入；插画背景与纹理采用轻量风格键，未渲染完整 7 层插画。

## 免费说明

这个程序**完全免费**，没有付费版，也没有「免费版功能阉割」：

- **不要钱、不要账号**：不注册、不登录、不绑邮箱，下载解压即用，全部功能开箱可用。
- **没有广告和内购**：界面里没有推广位，没有「解锁高级功能」「升级专业版」这类入口。
- **不联网**：源码里没有任何网络调用（可自行 `grep -r "HttpClient\|WebClient\|Socket" src/` 验证），不上传脚本、鼠标轨迹或统计信息。本地只写两处：EXE 同目录的 `config.json`，以及 `%LocalAppData%\MouseAutomator\` 下的脚本文件。
- **可自行编译审计**：全部源码在本仓库，MIT 许可，想确认行为可直接读代码或自己构建（见[运行](#运行)）。
- 如果它帮你省了时间，给个 Star 就够了；没有捐赠要求，也没有任何功能需要付费解锁。

## 许可证

MIT License，版权归 zhh3189211 所有，详见 [LICENSE](LICENSE)。

允许商用、修改、再分发，只需保留版权声明；软件按「现状」提供，不附带任何担保。皮肤背景图与图标均由本仓库内脚本（`tools/generate_backdrops.py`、`tools/make_icon.py`）生成，无第三方素材。

