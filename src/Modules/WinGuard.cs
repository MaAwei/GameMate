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
    /// 游戏运行时屏蔽 Win 键。
    /// 必须是提权进程（游戏由 WeGame 提权启动，普通权限的钩子会被 UIPI 绕过）。
    /// </summary>
    public class WinGuard : IGameMateModule
    {
        delegate IntPtr LowLevelProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWindowsHookEx(int idHook, LowLevelProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")]
        static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

        const int WH_KEYBOARD_LL = 13;
        const int WM_KEYDOWN = 0x0100;
        const int WM_KEYUP = 0x0101;
        const int WM_SYSKEYDOWN = 0x0104;
        const int WM_SYSKEYUP = 0x0105;
        const uint LLKHF_INJECTED = 0x10;

        readonly Config _cfg;
        readonly string appDir;
        readonly string logPath;
        readonly string gamesFile;

        readonly object logLock = new object();
        readonly Queue<string> logQueue = new Queue<string>();

        LowLevelProc _proc;
        IntPtr _hookId = IntPtr.Zero;

        bool enabled;
        bool blocking;
        bool winDown;
        long blockedCount;
        long winEventCount;
        string lastGame = "";
        string[] games = new string[0];
        DateTime lastReload = DateTime.MinValue;

        public WinGuard(Config cfg)
        {
            _cfg = cfg;
            appDir = Path.GetDirectoryName(Application.ExecutablePath);
            logPath = Path.Combine(appDir, "gamemate.log");
            gamesFile = Path.Combine(appDir, "games.txt");

            if (!File.Exists(gamesFile))
                File.WriteAllText(gamesFile, "VALORANT-Win64-Shipping\r\n", Encoding.ASCII);

            enabled = cfg.GetBool("WinGuardEnabled", true);
            _proc = new LowLevelProc(HookCallback);
            ReloadGames();
        }

        public string GamesFile { get { return gamesFile; } }
        public string LogPath { get { return logPath; } }
        public bool Blocking { get { return blocking; } }
        public bool Enabled { get { return enabled; } }
        public long BlockedCount { get { return blockedCount; } }
        public long WinEventCount { get { return winEventCount; } }

        public string StatusText
        {
            get
            {
                if (!enabled) return "状态：已关闭";
                if (blocking) return "状态：屏蔽中（" + lastGame + "）";
                return "状态：等待游戏";
            }
        }

        public void Start()
        {
            RotateIfNeeded();
            Thread writer = new Thread(LogWriter);
            writer.IsBackground = true;
            writer.Start();

            Thread fg = new Thread(FgWatch);
            fg.IsBackground = true;
            fg.Start();

            Log("APP STARTED pid=" + Process.GetCurrentProcess().Id
                + " elevated=" + IsElevated()
                + " guard=" + (enabled ? "on" : "off")
                + " games=[" + string.Join(",", games) + "]");
        }

        public string Name { get { return "Win 键屏蔽"; } }
        public bool HighlightsTray { get { return blocking; } }

        public void Tick()
        {
            OnTick();

            _ticks++;
            if (_ticks % 150 == 0)   // 每 5 分钟检查一次日志大小
                RotateIfNeeded();
        }

        int _ticks;

        /// <summary>
        /// 日志清理：超过 5MB 归档为 gamemate-yyyyMMdd-HHmmss.log，
        /// 只保留最近 3 份归档，更早的自动删除。
        /// </summary>
        void RotateIfNeeded()
        {
            const long maxBytes = 5 * 1024 * 1024;
            try
            {
                if (!File.Exists(logPath)) return;
                if (new FileInfo(logPath).Length < maxBytes) return;

                string archive = Path.Combine(appDir, "gamemate-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
                File.Move(logPath, archive);
                Log("LOG ROTATED -> " + Path.GetFileName(archive) + " (keep 3)");

                FileInfo[] files = new DirectoryInfo(appDir).GetFiles("gamemate-*.log");
                Array.Sort(files, delegate (FileInfo a, FileInfo b)
                {
                    return b.LastWriteTime.CompareTo(a.LastWriteTime);
                });
                for (int i = 3; i < files.Length; i++)
                {
                    try { files[i].Delete(); } catch { }
                }
            }
            catch { }
        }

        public void Stop()
        {
            if (blocking) { UninstallHook(); blocking = false; }
            Log("APP STOPPED (blocked " + blockedCount + ", win events " + winEventCount + ")");
        }

        public void BuildMenu(ToolStripItemCollection items)
        {
            var guardMenu = new ToolStripMenuItem(Name);

            var guardToggle = new ToolStripMenuItem("启用（游戏时自动屏蔽）");
            guardToggle.Checked = enabled;
            guardToggle.Click += delegate { SetEnabled(!enabled, true); };
            guardMenu.DropDownItems.Add(guardToggle);

            var guardStatus = new ToolStripMenuItem(StatusText);
            guardStatus.Enabled = false;
            guardMenu.DropDownItems.Add(guardStatus);

            guardMenu.DropDownItems.Add(new ToolStripSeparator());
            guardMenu.DropDownItems.Add("编辑屏蔽列表 (games.txt)", null, delegate
            {
                try { Process.Start("notepad.exe", "\"" + gamesFile + "\""); }
                catch { }
            });
            guardMenu.DropDownItems.Add("查看屏蔽日志", null, delegate
            {
                try { Process.Start("notepad.exe", "\"" + logPath + "\""); }
                catch { }
            });

            items.Add(guardMenu);
            items.Add(new ToolStripSeparator());
        }

        public void SetEnabled(bool on, bool save)
        {
            enabled = on;
            if (save)
            {
                _cfg.Set("WinGuardEnabled", on ? "1" : "0");
                _cfg.Save();
            }
            if (!on && blocking)
            {
                UninstallHook();
                blocking = false;
                lastGame = "";
                Log("GUARD DISABLED BY USER -> WIN KEY RESTORED");
            }
        }

        public void ReloadGames()
        {
            try
            {
                if (File.Exists(gamesFile))
                {
                    List<string> list = new List<string>();
                    foreach (string line in File.ReadAllLines(gamesFile))
                    {
                        string t = line.Trim();
                        if (t.Length > 0 && !t.StartsWith("#"))
                            list.Add(t.ToLowerInvariant().Replace(".exe", ""));
                    }
                    games = list.ToArray();
                }
            }
            catch { }
            lastReload = DateTime.Now;
        }

        void OnTick()
        {
            try
            {
                if ((DateTime.Now - lastReload).TotalSeconds > 5) ReloadGames();

                string hit = "";
                if (enabled)
                {
                    foreach (string g in games)
                    {
                        try
                        {
                            Process[] ps = Process.GetProcessesByName(g);
                            if (ps != null && ps.Length > 0) { hit = g; break; }
                        }
                        catch { }
                    }
                }

                if (hit.Length > 0 && !blocking)
                {
                    if (InstallHook())
                    {
                        blocking = true;
                        lastGame = hit;
                        Log("GAME DETECTED (" + hit + ") -> WIN KEY BLOCKED");
                        WatchGameProcesses(hit);
                    }
                    else
                    {
                        Log("HOOK INSTALL FAILED for " + hit);
                    }
                }
                else if (hit.Length == 0 && blocking)
                {
                    UninstallHook();
                    blocking = false;
                    lastGame = "";
                    Log("GAME EXITED -> WIN KEY RESTORED (blocked " + blockedCount + ", win events " + winEventCount + ")");
                }
            }
            catch (Exception ex)
            {
                Log("TICK ERROR " + ex.Message);
            }
        }

        void WatchGameProcesses(string name)
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    int pid = p.Id;
                    Thread t = new Thread(delegate () { WatchGameExit(pid); });
                    t.IsBackground = true;
                    t.Start();
                }
            }
            catch { }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetExitCodeProcess(IntPtr h, out uint code);
        [DllImport("kernel32.dll")]
        static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);

        const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        const uint SYNCHRONIZE = 0x00100000;
        const uint INFINITE = 0xFFFFFFFF;

        void WatchGameExit(int pid)
        {
            IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, false, pid);
            if (h == IntPtr.Zero)
            {
                Log("GAME EXIT WATCH: open failed pid=" + pid + " err=" + Marshal.GetLastWin32Error());
                return;
            }
            try
            {
                WaitForSingleObject(h, INFINITE);
                uint code;
                if (GetExitCodeProcess(h, out code))
                    Log("GAME PROCESS EXITED pid=" + pid + " exitcode=0x" + code.ToString("X8"));
                else
                    Log("GAME EXIT WATCH: getcode failed pid=" + pid);
            }
            catch (Exception ex)
            {
                Log("GAME EXIT WATCH ERROR pid=" + pid + " " + ex.Message);
            }
            finally
            {
                CloseHandle(h);
            }
        }

        bool InstallHook()
        {
            if (_hookId != IntPtr.Zero) return true;
            _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            return _hookId != IntPtr.Zero;
        }

        void UninstallHook()
        {
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }

        IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    KBDLLHOOKSTRUCT info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    int msg = wParam.ToInt32();
                    bool down = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);
                    uint vk = info.vkCode;
                    bool isWin = (vk == 0x5B || vk == 0x5C);

                    if (isWin)
                    {
                        winEventCount++;
                        winDown = down;
                        string nm = vk == 0x5B ? "LWIN" : "RWIN";
                        bool inj = (info.flags & LLKHF_INJECTED) != 0;
                        Log((down ? "DOWN " : "UP   ") + nm
                            + " scan=0x" + info.scanCode.ToString("X2")
                            + " flags=0x" + info.flags.ToString("X2")
                            + " injected=" + (inj ? "YES" : "no  ")
                            + " " + Foreground());
                    }
                    else if (vk == 0x44 && winDown)
                    {
                        Log("DOWN D (WIN IS DOWN!) " + Foreground());
                    }

                    if (isWin && blocking) { blockedCount++; return (IntPtr)1; }
                }
                catch { }
            }
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        void FgWatch()
        {
            IntPtr prev = IntPtr.Zero;
            while (true)
            {
                try
                {
                    IntPtr h = GetForegroundWindow();
                    if (h != prev)
                    {
                        int pid;
                        GetWindowThreadProcessId(h, out pid);
                        StringBuilder sb = new StringBuilder(256);
                        GetWindowText(h, sb, 256);
                        string pn = "?";
                        string path = "";
                        try
                        {
                            Process p = Process.GetProcessById(pid);
                            pn = p.ProcessName;
                            try { path = p.MainModule.FileName; } catch { }
                        }
                        catch { }
                        Log("FG pid=" + pid + " proc=" + pn + " title=[" + sb.ToString() + "]"
                            + (path.Length > 0 ? " path=" + path : ""));
                        prev = h;
                    }
                }
                catch { }
                Thread.Sleep(400);
            }
        }

        void LogWriter()
        {
            while (true)
            {
                Thread.Sleep(200);
                string[] batch = null;
                try
                {
                    lock (logLock)
                    {
                        if (logQueue.Count > 0)
                        {
                            batch = logQueue.ToArray();
                            logQueue.Clear();
                        }
                    }
                }
                catch { }
                if (batch != null && batch.Length > 0)
                {
                    try
                    {
                        File.AppendAllText(logPath, string.Join("\r\n", batch) + "\r\n", new UTF8Encoding(false));
                    }
                    catch { }
                }
            }
        }

        void Log(string s)
        {
            try
            {
                lock (logLock)
                {
                    logQueue.Enqueue(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + s);
                    while (logQueue.Count > 2000) logQueue.Dequeue();
                }
            }
            catch { }
        }

        static string Foreground()
        {
            try
            {
                IntPtr h = GetForegroundWindow();
                if (h == IntPtr.Zero) return "fg=(none)";
                StringBuilder sb = new StringBuilder(256);
                GetWindowText(h, sb, 256);
                int pid;
                GetWindowThreadProcessId(h, out pid);
                string pn = "?";
                try { pn = Process.GetProcessById(pid).ProcessName; }
                catch { }
                return "fg=" + pn + " [" + sb.ToString() + "]";
            }
            catch { return "fg=?"; }
        }

        static bool IsElevated()
        {
            try
            {
                System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent();
                System.Security.Principal.WindowsPrincipal p = new System.Security.Principal.WindowsPrincipal(id);
                return p.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }
}
