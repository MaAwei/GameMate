# GameMate

桌面常驻小工具：**游戏时自动屏蔽 Win 键** + **游戏时自动切英文输入法** + **一键切换音频输出设备**。

由原来的 `WinBlock` 与 `MiniSoundSwitch` 合并而成，一个进程、一个托盘图标、一个开机自启任务。

> A lightweight Windows tray utility: blocks the Win key and locks the input method to English while a configured game is running, and switches audio output devices with a click.

```
GameMate\
├── GameMate.ico                 应用图标（16/24/32/48/64/128/256 七种尺寸）
├── make_icon.ps1                重新生成图标（改配色/形状后重跑）
├── design\                      图标设计预览（icon-preview.png / icon-sizes.png）
├── build.bat                    编译脚本（系统自带 csc，无需 SDK）
├── dist\
│   ├── GameMate.exe             主程序
│   ├── games.txt                需要屏蔽 Win 键的游戏进程名（一行一个，不带 .exe）
│   ├── ime-games.txt            需要自动切英文输入法的游戏进程名
│   └── gamemate.log             运行日志（>5MB 自动轮转到 .1）
└── src\
    ├── Program.cs               入口（单实例、CLI、异常兜底）
    ├── WidgetForm.cs            主宿主：托盘 + 悬浮小条 + 模块调度
    ├── Audio.cs / Native.cs     音频设备枚举与切换（Core Audio）
    ├── Config.cs                配置读写、开机自启
    ├── Ui.cs                    绘制、托盘图标、提示条
    ├── TrayFold.cs              托盘图标：常驻任务栏 或 收进折叠栏（可切换）
    ├── SettingsForm.cs          设置窗口
    └── Modules\
        ├── IGameMateModule.cs   模块接口
        ├── ModuleRegistry.cs    模块注册表（新增功能只改这里）
        ├── WinGuard.cs          Win 键屏蔽模块
        └── ImeGuard.cs          输入法保护模块（游戏时锁英文）
```

## 使用

双击 `dist\GameMate.exe`。托盘图标 + 桌面悬浮小条。

- **托盘图标**：默认收在任务栏折叠栏（`^`）里，不占任务栏；`^` → 右键即可操作。想让图标直接显示在任务栏上：托盘右键 → 勾选 **`托盘图标常驻任务栏`**，切换即时生效。无论哪种模式，资源管理器若擅自改回去，程序都会在 2 秒内校正。explorer 重启导致图标消失时，程序会监听 `TaskbarCreated` 自动重新注册（开机后 30 秒内还会重试 3 次）。

- **桌面快捷方式 `GameMate.lnk`**：双击 = 通过计划任务静默提权启动（不弹 UAC）。**程序已在运行时再点一次 = 唤回托盘图标和悬浮小条**（图标意外消失时的救援入口）。

- **悬浮小条**：点一下切音频输出，可拖动、可贴边自动隐藏
- **托盘右键**：
  - `Win 键屏蔽 ▶` — 启用开关 / 当前状态 / 编辑 games.txt / 查看日志
  - `输入法保护 ▶` — 启用开关 / 当前状态 / 编辑 ime-games.txt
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
| 输入法保护列表 | `dist\ime-games.txt` |
| 运行日志 | `dist\gamemate.log` |

## 输入法保护（Shift 冲刺不再弹输入法）

很多游戏用左 Shift 冲刺，而微软拼音默认用 Shift 切中英文，导致冲刺时弹出中文输入法，键盘被输入法截走。

GameMate 的「输入法保护」会在你进入 `ime-games.txt` 里的游戏时，把**该游戏窗口**的输入语言切成「英语(美国)」；离开游戏（Alt+Tab 或退出）后自动恢复原来的输入语言。

- 只影响游戏窗口本身，浏览器、聊天软件里 **Shift 切中英文的习惯完全不变**。
- 原理是 Windows 的输入语言按窗口/线程保存，所以不需要改任何系统输入法快捷键。
- 默认列表只有 `Cyberpunk2077`。**需要聊天打中文的联机游戏（LOL、无畏契约）不要加进来**，否则聊天框会变成英文。
- 修改 `ime-games.txt` 后约 5 秒自动生效。
- 离开游戏时会向原游戏窗口请求恢复输入语言；如需手动切回中文，可使用托盘右键 → `输入法保护 ▶` → `当前窗口切回中文`。
- 如果某个游戏忽略切换请求，日志里会出现 `did not accept EN layout` 警告。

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
| `[IME] GAME FOCUS ... -> IME LOCKED TO EN` | 游戏在前台，已把该窗口切成英文输入法 |
| `[IME] GAME LOST FOCUS ... -> IME RESTORE REQUESTED` | 离开游戏，已请求恢复原来的输入法 |
| `[IME] WARN: ... did not accept EN layout` | 该游戏忽略了切换请求（需要换方案） |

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
