# GameMate

桌面常驻小工具：**游戏时自动屏蔽 Win 键** + **一键切换音频输出设备**。

由原来的 `WinBlock` 与 `MiniSoundSwitch` 合并而成，一个进程、一个托盘图标、一个开机自启任务。

> A lightweight Windows tray utility: blocks the Win key automatically while a configured game is running, and switches audio output devices with a click.

```
GameMate\
├── GameMate.ico                 应用图标（16/24/32/48/64/128/256 七种尺寸）
├── make_icon.ps1                重新生成图标（改配色/形状后重跑）
├── design\                      图标设计预览（icon-preview.png / icon-sizes.png）
├── build.bat                    编译脚本（系统自带 csc，无需 SDK）
├── dist\
│   ├── GameMate.exe             主程序
│   ├── games.txt                需要屏蔽 Win 键的游戏进程名（一行一个，不带 .exe）
│   └── gamemate.log             运行日志（>5MB 自动轮转到 .1）
└── src\
    ├── Program.cs               入口（单实例、CLI、异常兜底）
    ├── WidgetForm.cs            主宿主：托盘 + 悬浮小条 + 模块调度
    ├── Audio.cs / Native.cs     音频设备枚举与切换（Core Audio）
    ├── Config.cs                配置读写、开机自启
    ├── Ui.cs                    绘制、托盘图标、提示条
    ├── TrayFold.cs              把自己托盘的图标固定收进折叠栏（^）
    ├── SettingsForm.cs          设置窗口
    └── Modules\
        ├── IGameMateModule.cs   模块接口
        ├── ModuleRegistry.cs    模块注册表（新增功能只改这里）
        └── WinGuard.cs          Win 键屏蔽模块
```

## 使用

双击 `dist\GameMate.exe`。托盘图标 + 桌面悬浮小条。

- **托盘图标**：默认收在任务栏折叠栏（`^`）里，不占任务栏；`^` → 右键即可操作。资源管理器若把它翻回任务栏，程序会在 2 秒内自动收回去。

- **悬浮小条**：点一下切音频输出，可拖动、可贴边自动隐藏
- **托盘右键**：
  - `Win 键屏蔽 ▶` — 启用开关 / 当前状态 / 编辑 games.txt / 查看日志
  - 音频设备列表 — 点选即切换
  - 透明度 / 贴边自动隐藏 / 设置… / 隐藏控件 / 退出

## 必须提权运行

无畏契约国服由 WeGame 提权启动，**游戏进程是管理员权限**。Windows 的 UIPI 规定：低权限进程的键盘钩子，在高权限窗口前台时会被直接绕过。

所以 GameMate 由**计划任务**以最高权限启动（登录触发、无 UAC 弹窗）：

```
任务名: GameMate
运行级别: HighestAvailable
登录类型: InteractiveToken
```

**不要**把它加到 `HKCU\...\Run`，那会起一个非提权实例，Win 键屏蔽等于失效。

设置窗口里的"开机自启"开关实际是在启用/禁用这个计划任务（`schtasks /change /tn GameMate /enable|/disable`）。

## 配置与数据

| 内容 | 位置 |
| --- | --- |
| 配置文件（槽位、快捷键、透明度等） | `%APPDATA%\GameMate\config.ini` |
| 屏蔽列表 | `dist\games.txt` |
| 运行日志 | `dist\gamemate.log` |

## 日志能看出什么

```
APP STARTED pid=... elevated=True guard=on games=[valorant-win64-shipping]
GAME DETECTED (valorant-win64-shipping) -> WIN KEY BLOCKED
DOWN LWIN scan=0x5B flags=0x01 injected=no  fg=VALORANT-Win64-Shipping [VALORANT]
GAME PROCESS EXITED pid=12345 exitcode=0x00000000
FG pid=1234 proc=wegame title=[...]
```

| 现象 | 含义 |
| --- | --- |
| 游戏期间没有 `fg=VALORANT...` | 钩子被 UIPI 绕过（没提权） |
| `injected=no` | 物理按键（键盘/手柄/盖子误触） |
| `injected=YES` | 有软件在模拟按键 |
| `exitcode=0x00000000` | 游戏正常退出 |
| `exitcode=0xC0000005` 等 | 游戏崩溃 |
| `FG pid=.. proc=xxx` | 前台被 xxx 抢走 |

## 新增功能（模块化）

所有功能都是**模块**，宿主不关心具体实现。

### 步骤

1. 在 `src\Modules\` 下新建类，实现 `IGameMateModule`：

```csharp
public class MyModule : IGameMateModule
{
    public string Name { get { return "我的功能"; } }
    public string StatusText { get { return "状态：正常"; } }
    public bool HighlightsTray { get { return false; } }   // 需要托盘变色就返回 true
    public void Start() { }        // 初始化（宿主启动时）
    public void Stop() { }         // 清理（宿主退出时）
    public void Tick() { }         // 每 2 秒回调
    public void BuildMenu(ToolStripItemCollection items)
    {
        var menu = new ToolStripMenuItem(Name);
        menu.DropDownItems.Add("做点什么", null, delegate { /* ... */ });
        items.Add(menu);           // 追加到主托盘菜单
    }
}
```

2. 在 `src\Modules\ModuleRegistry.cs` 注册一行：

```csharp
modules.Add(new MyModule(cfg));
```

3. 重新编译：

```powershell
cmd /c build.bat
```

宿主会自动：启动/停止模块、每 2 秒调 `Tick()`、把菜单项插到托盘菜单、按 `HighlightsTray` 切换图标颜色。**不需要改 WidgetForm。**

### 约定

- 不要自己创建托盘图标（会导致多个图标）
- 需要周期的逻辑放 `Tick()`，不要自己开 Timer（重复调度）
- 重活（文件 I/O、网络）放后台线程，`Tick()` 里只做判断
- 模块内的异常要自己 catch，否则会拖垮整个进程
