using System;
using Microsoft.Win32;

namespace GameMate
{
    /// <summary>
    /// 控制托盘图标显示在任务栏还是收进"折叠栏"（任务栏右下角的 ^ 里）。
    ///
    /// Windows 11 没有"默认全部折叠"的开关，每个图标的状态存在
    ///   HKCU\Control Panel\NotifyIconSettings\&lt;id&gt;\IsPromoted
    /// 1 = 显示在任务栏，0 = 收进折叠栏。
    /// 资源管理器会在图标重新登记、或被点过之后把它改回 1，所以每次轮询都校正一遍。
    /// 实测在当前系统上改注册表即时生效，不需要重启 explorer。
    /// </summary>
    static class TrayFold
    {
        const string Root = @"Control Panel\NotifyIconSettings";

        /// <summary>按配置校正：true = 常驻任务栏，false = 收进折叠栏。</summary>
        public static void EnsureState(bool promoted)
        {
            int want = promoted ? 1 : 0;
            try
            {
                string exe = System.Windows.Forms.Application.ExecutablePath;
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(Root, true))
                {
                    if (root == null) return;

                    foreach (string name in root.GetSubKeyNames())
                    {
                        using (RegistryKey key = root.OpenSubKey(name, true))
                        {
                            if (key == null) continue;

                            string path = key.GetValue("ExecutablePath") as string;
                            if (string.IsNullOrEmpty(path) || !IsSameExe(path, exe)) continue;

                            object current = key.GetValue("IsPromoted");
                            if (current != null && Convert.ToInt32(current) == want) continue;

                            key.SetValue("IsPromoted", want, RegistryValueKind.DWord);
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>把本程序的所有托盘条目（包含旧路径遗留的）都设为折叠。</summary>
        public static void EnsureFolded()
        {
            EnsureState(false);
        }

        static bool IsSameExe(string path, string exe)
        {
            if (string.Equals(path, exe, StringComparison.OrdinalIgnoreCase)) return true;
            // 兼容注册表里带符号链接/短路径等写法
            return path.IndexOf(exe, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
