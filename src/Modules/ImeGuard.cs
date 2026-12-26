using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace GameMate
{
    /// <summary>
    /// 游戏运行时把前台游戏的输入语言锁定为「英语(美国)」，
    /// 让 Shift 只作为游戏按键，不再触发中文输入法的中英文切换。
    ///
    /// 原理：Windows 的输入语言是按线程（窗口）保存的。
    /// 游戏窗口在前台时，把该窗口所属线程的键盘布局请求切换为 en-US；
    /// 离开游戏（Alt+Tab / 退出）后恢复原来的布局。
    /// 其他程序完全不受影响，所以 Shift 切中英文的习惯得以保留。
    /// </summary>
    public class ImeGuard : IGameMateModule
    {
        // ── Win32 ──────────────────────────────────────────────
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadKeyboardLayout(string pwszKLID, uint Flags);

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern bool EnumThreadWindows(uint dwThreadId, EnumThreadWndProc lpfn, IntPtr lParam);

        [DllImport("user32.dll")]
        static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        delegate bool EnumThreadWndProc(IntPtr hWnd, IntPtr lParam);

        const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;
        const uint GA_ROOT = 2;
        const uint GA_ROOTOWNER = 3;
        const string EN_US_KLID = "00000409";

        readonly Config _cfg;
        readonly string logPath;
        readonly string gamesFile;

        readonly object stateLock = new object();
        static readonly object logLock = new object();

        bool enabled;
        bool active;
        string activeGame = "";
        IntPtr lockedHwnd = IntPtr.Zero;
        uint lockedThread;
        uint lockedProcess;
        IntPtr originalHkl = IntPtr.Zero;
        int lastApplyTicks;
        int applyCount;
        bool warned = false;

        volatile string[] games = new string[0];
        DateTime lastReload = DateTime.MinValue;

        Thread watcher;
        volatile bool stopWatcher;

        public ImeGuard(Config cfg)
        {
            _cfg = cfg;
            string appDir = Path.GetDirectoryName(Application.ExecutablePath);
            logPath = Path.Combine(appDir, "gamemate.log");
            gamesFile = Path.Combine(appDir, "ime-games.txt");

            if (!File.Exists(gamesFile))
            {
                File.WriteAllText(gamesFile,
                    "# 游戏时自动把输入法锁成英文（避免 Shift 冲刺触发中文输入法）\r\n" +
                    "# 一行一个进程名，不带 .exe，例如：Cyberpunk2077\r\n" +
                    "# 以 # 开头为注释。需要聊天打中文的联机游戏不要加进来。\r\n" +
                    "Cyberpunk2077\r\n",
                    new UTF8Encoding(false));
            }

            enabled = cfg.GetBool("ImeGuardEnabled", true);
            ReloadGames();
        }

        public string Name { get { return "输入法保护"; } }

        // 不抢托盘变色：托盘变色目前只表示"Win 键屏蔽中"
        public bool HighlightsTray { get { return false; } }

        public string StatusText
        {
            get
            {
                if (!enabled) return "状态：已关闭";
                if (active) return "状态：已锁定英文（" + activeGame + "）";
                return "状态：等待游戏";
            }
        }

        public bool Enabled { get { return enabled; } }
        public bool Active { get { return active; } }

        public void Start()
        {
            Log("MODULE STARTED enabled=" + enabled + " games=[" + string.Join(",", games) + "]");

            stopWatcher = false;
            watcher = new Thread(WatchLoop);
            watcher.IsBackground = true;
            watcher.Name = "ImeGuardWatch";
            watcher.Start();
        }

        public void Stop()
        {
            stopWatcher = true;
            lock (stateLock) { RestoreLocked(); }
            Log("MODULE STOPPED");
        }

        public void Tick()
        {
            if ((DateTime.Now - lastReload).TotalSeconds > 5) ReloadGames();
            Check();
        }

        void WatchLoop()
        {
            while (!stopWatcher)
            {
                Check();
                try { Thread.Sleep(500); } catch { }
            }
        }

        // ── 核心检查 ───────────────────────────────────────────
        void Check()
        {
            if (!Monitor.TryEnter(stateLock)) return;
            try
            {
                if (stopWatcher) return;
                if (!enabled)
                {
                    if (active) RestoreLocked();
                    return;
                }

                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero)
                {
                    if (active) RestoreLocked();
                    return;
                }

                uint pid;
                uint tid = GetWindowThreadProcessId(fg, out pid);
                string proc = ProcessName(pid);

                if (IsGameProcess(proc))
                {
                    if (!active)
                    {
                        Lock(fg, tid, pid, proc);
                    }
                    else if (lockedThread != tid || lockedProcess != pid)
                    {
                        // 真正换了一个游戏（或换了线程）
                        RestoreLocked();
                        Lock(fg, tid, pid, proc);
                    }
                    else
                    {
                        // 同一个游戏线程里的不同窗口：沿用已锁定的英文，避免来回闪
                        lockedHwnd = fg;

                        if (!IsEnglish(tid) && unchecked(Environment.TickCount - lastApplyTicks) > 1000)
                        {
                            // 游戏可能自己把布局改回去了，定期重新请求（最多每秒一次）
                            ApplyEnglish(fg, tid);
                            applyCount++;
                            if (applyCount >= 5 && !warned)
                            {
                                warned = true;
                                Log("WARN: " + activeGame + " did not accept EN layout after " + applyCount + " tries (game may ignore WM_INPUTLANGCHANGEREQUEST)");
                            }
                        }
                    }
                }
                else if (active)
                {
                    RestoreLocked();
                }
            }
            catch (Exception ex)
            {
                Log("CHECK ERROR " + ex.Message);
            }
            finally
            {
                Monitor.Exit(stateLock);
            }
        }

        void Lock(IntPtr hwnd, uint tid, uint pid, string proc)
        {
            lockedHwnd = hwnd;
            lockedThread = tid;
            lockedProcess = pid;
            activeGame = proc;
            originalHkl = GetKeyboardLayout(tid);
            active = true;
            warned = false;
            applyCount = 0;
            lastApplyTicks = Environment.TickCount;

            ApplyEnglish(hwnd, tid);
            Log("GAME FOCUS (" + proc + ") -> IME LOCKED TO EN, original=" + Hex(originalHkl));
        }

        void RestoreLocked()
        {
            if (active && lockedHwnd != IntPtr.Zero && originalHkl != IntPtr.Zero)
            {
                if (BelongsToThread(lockedHwnd, lockedThread, lockedProcess))
                {
                    PostLayout(lockedHwnd, lockedThread, lockedProcess, originalHkl);
                    Log("GAME LOST FOCUS (" + activeGame + ") -> IME RESTORE REQUESTED " + Hex(originalHkl));
                }
            }

            active = false;
            activeGame = "";
            lockedHwnd = IntPtr.Zero;
            lockedThread = 0;
            lockedProcess = 0;
            originalHkl = IntPtr.Zero;
        }

        void ApplyEnglish(IntPtr hwnd, uint tid)
        {
            lastApplyTicks = Environment.TickCount;

            IntPtr en = LoadKeyboardLayout(EN_US_KLID, 0);
            if (en == IntPtr.Zero)
            {
                if (!warned)
                {
                    warned = true;
                    Log("LOAD en-US FAILED err=" + Marshal.GetLastWin32Error());
                }
                return;
            }

            PostLayout(hwnd, tid, lockedProcess, en);
        }

        /// <summary>手动把当前前台窗口切成指定输入语言（菜单里的应急/测试用）。</summary>
        void SetForegroundLayout(string klid, string tag)
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return;

            uint pid;
            uint tid = GetWindowThreadProcessId(fg, out pid);
            IntPtr hkl = LoadKeyboardLayout(klid, 0);
            if (hkl == IntPtr.Zero) return;

            PostLayout(fg, tid, pid, hkl);
            Log(tag + " pid=" + pid + " proc=" + ProcessName(pid) + " -> " + Hex(hkl));
        }

        /// <summary>
        /// 向目标线程的窗口投递「切换输入语言」请求。
        /// 依次发给前台窗口、根窗口、根属主窗口，以及该线程的所有顶层窗口，
        /// 尽量适配不同游戏对消息的处理方式。
        /// </summary>
        static bool BelongsToThread(IntPtr hwnd, uint tid, uint pid)
        {
            uint windowPid;
            return tid != 0 && GetWindowThreadProcessId(hwnd, out windowPid) == tid && windowPid == pid;
        }

        void PostLayout(IntPtr hwnd, uint tid, uint pid, IntPtr hkl)
        {
            if (hkl == IntPtr.Zero || !BelongsToThread(hwnd, tid, pid)) return;

            PostMessage(hwnd, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);

            IntPtr root = GetAncestor(hwnd, GA_ROOT);
            if (root != IntPtr.Zero && root != hwnd && BelongsToThread(root, tid, pid))
                PostMessage(root, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);

            IntPtr owner = GetAncestor(hwnd, GA_ROOTOWNER);
            if (owner != IntPtr.Zero && owner != hwnd && owner != root && BelongsToThread(owner, tid, pid))
                PostMessage(owner, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);

            IntPtr capturedRoot = root;
            IntPtr capturedOwner = owner;
            EnumThreadWindows(tid, delegate(IntPtr w, IntPtr l)
            {
                if (w != hwnd && w != capturedRoot && w != capturedOwner && BelongsToThread(w, tid, pid))
                    PostMessage(w, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);
                return true;
            }, IntPtr.Zero);
        }

        static bool IsEnglish(uint tid)
        {
            IntPtr cur = GetKeyboardLayout(tid);
            return (((ulong)cur) & 0xFFFF) == 0x0409;
        }

        static string ProcessName(uint pid)
        {
            Process p = null;
            try
            {
                p = Process.GetProcessById((int)pid);
                return p.ProcessName;
            }
            catch { return ""; }
            finally { if (p != null) p.Dispose(); }
        }

        bool IsGameProcess(string proc)
        {
            if (string.IsNullOrEmpty(proc)) return false;
            string p = proc.ToLowerInvariant();
            string[] list = games; // 数组引用读取是原子的
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i] == p) return true;
            }
            return false;
        }

        public void ReloadGames()
        {
            try
            {
                List<string> list = new List<string>();
                if (File.Exists(gamesFile))
                {
                    foreach (string line in File.ReadAllLines(gamesFile))
                    {
                        string t = line.Trim();
                        if (t.Length == 0 || t.StartsWith("#")) continue;
                        t = t.ToLowerInvariant();
                        if (t.EndsWith(".exe")) t = t.Substring(0, t.Length - 4);
                        if (t.Length > 0) list.Add(t);
                    }
                }
                games = list.ToArray();
            }
            catch { }
            lastReload = DateTime.Now;
        }

        // ── 菜单 ───────────────────────────────────────────────
        public void BuildMenu(ToolStripItemCollection items)
        {
            var menu = new ToolStripMenuItem(Name);

            var toggle = new ToolStripMenuItem("启用（游戏时自动切英文）");
            toggle.Checked = enabled;
            toggle.Click += delegate { SetEnabled(!enabled, true); };
            menu.DropDownItems.Add(toggle);

            var status = new ToolStripMenuItem(StatusText);
            status.Enabled = false;
            menu.DropDownItems.Add(status);

            menu.DropDownItems.Add(new ToolStripSeparator());
            menu.DropDownItems.Add("编辑游戏列表 (ime-games.txt)", null, delegate
            {
                try { Process.Start("notepad.exe", "\"" + gamesFile + "\""); }
                catch { }
            });
            menu.DropDownItems.Add("当前窗口切英文（测试）", null, delegate
            {
                SetForegroundLayout("00000409", "MANUAL -> EN");
            });
            menu.DropDownItems.Add("当前窗口切回中文", null, delegate
            {
                SetForegroundLayout("00000804", "MANUAL -> ZH");
            });

            items.Add(menu);
            items.Add(new ToolStripSeparator());
        }

        public void SetEnabled(bool on, bool save)
        {
            lock (stateLock)
            {
                enabled = on;
                if (!on) RestoreLocked();
            }

            if (save)
            {
                _cfg.Set("ImeGuardEnabled", on ? "1" : "0");
                _cfg.Save();
            }
            Log("ENABLED=" + on);
        }

        // ── 工具 ───────────────────────────────────────────────
        static string Hex(IntPtr h)
        {
            return "0x" + ((ulong)h).ToString("X8");
        }

        void Log(string s)
        {
            try
            {
                lock (logLock)
                {
                    File.AppendAllText(logPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  [IME] " + s + "\r\n",
                        new UTF8Encoding(false));
                }
            }
            catch { }
        }
    }
}
