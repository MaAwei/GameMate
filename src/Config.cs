using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GameMate
{
    public struct Hotkey
    {
        public uint Mods; // Alt=1, Ctrl=2, Shift=4, Win=8
        public uint Key;  // 虚拟键码

        public bool IsEmpty
        {
            get { return Key == 0; }
        }

        public static Hotkey Parse(string text)
        {
            var hk = new Hotkey();
            if (string.IsNullOrEmpty(text)) return hk;
            string[] parts = text.Split('|');
            uint mods, key;
            if (parts.Length == 2 && uint.TryParse(parts[0], out mods) && uint.TryParse(parts[1], out key))
            {
                hk.Mods = mods & 0xF;
                hk.Key = key;
            }
            return hk;
        }

        public override string ToString()
        {
            if (IsEmpty) return "";
            return Mods + "|" + Key;
        }

        public string Format()
        {
            if (IsEmpty) return "未设置";
            var sb = new StringBuilder();
            if ((Mods & 2) != 0) sb.Append("Ctrl+");
            if ((Mods & 1) != 0) sb.Append("Alt+");
            if ((Mods & 4) != 0) sb.Append("Shift+");
            if ((Mods & 8) != 0) sb.Append("Win+");
            sb.Append(KeyName((Keys)Key));
            return sb.ToString();
        }

        public static bool IsModifierKey(Keys key)
        {
            return key == Keys.None || key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey
                || key == Keys.ShiftKey || key == Keys.LShiftKey || key == Keys.RShiftKey
                || key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu
                || key == Keys.LWin || key == Keys.RWin;
        }

        public static string KeyName(Keys key)
        {
            if (key >= Keys.D0 && key <= Keys.D9)
                return ((char)('0' + (key - Keys.D0))).ToString();
            if (key >= Keys.NumPad0 && key <= Keys.NumPad9)
                return "Num" + (key - Keys.NumPad0);

            switch (key)
            {
                case Keys.OemMinus: return "-";
                case (Keys)187: return "="; // OemPlus
                case Keys.OemOpenBrackets: return "[";
                case Keys.OemCloseBrackets: return "]";
                case Keys.OemPipe: return "\\";
                case Keys.OemSemicolon: return ";";
                case Keys.OemQuotes: return "'";
                case (Keys)188: return ","; // OemComma
                case Keys.OemPeriod: return ".";
                case Keys.OemQuestion: return "/";
                case Keys.Oemtilde: return "`";
                case Keys.Space: return "Space";
                case Keys.Back: return "Backspace";
                case Keys.Return: return "Enter";
                case Keys.Escape: return "Esc";
                case Keys.Up: return "↑";
                case Keys.Down: return "↓";
                case Keys.Left: return "←";
                case Keys.Right: return "→";
            }
            return key.ToString();
        }
    }

    public class Config
    {
        public static string Dir
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameMate");
            }
        }

        public static string FilePath
        {
            get { return Path.Combine(Dir, "config.ini"); }
        }

        readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public bool Exists
        {
            get { return File.Exists(FilePath); }
        }

        public void Load()
        {
            _values.Clear();
            ReadInto(_values, FilePath);

            // 兜底：主文件读不出内容时，尝试备份
            if (_values.Count == 0)
                ReadInto(_values, FilePath + ".bak");

            // 读到了有效配置就顺手备份一份
            if (_values.Count > 0 && File.Exists(FilePath))
            {
                try { File.Copy(FilePath, FilePath + ".bak", true); }
                catch { }
            }
        }

        static void ReadInto(Dictionary<string, string> target, string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] == '[') continue;
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    target[line.Substring(0, idx).Trim()] = line.Substring(idx + 1).Trim();
                }
            }
            catch
            {
            }
        }

        public string Get(string key, string fallback)
        {
            string v;
            if (_values.TryGetValue(key, out v) && v.Length > 0) return v;
            return fallback;
        }

        public int GetInt(string key, int fallback)
        {
            int v;
            if (int.TryParse(Get(key, ""), out v)) return v;
            return fallback;
        }

        public bool GetBool(string key, bool fallback)
        {
            string v = Get(key, "");
            if (v.Length == 0) return fallback;
            return v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        public void Set(string key, string value)
        {
            _values[key] = value ?? "";
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);

                // 先读回磁盘上已有的键再合并，避免内存未完整加载时把配置覆盖掉
                var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(FilePath))
                {
                    foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == '[') continue;
                        int i = line.IndexOf('=');
                        if (i <= 0) continue;
                        merged[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                    }
                }
                foreach (var kv in _values) merged[kv.Key] = kv.Value;

                var sb = new StringBuilder();
                foreach (var kv in merged)
                    sb.AppendLine(kv.Key + "=" + kv.Value);
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        public Hotkey GetSlotHotkey(int slot)
        {
            string def = slot == 1 ? "3|49" : slot == 2 ? "3|50" : "3|51";
            return Hotkey.Parse(Get("Slot" + slot + "Hotkey", def));
        }

        public Hotkey GetCycleHotkey()
        {
            return Hotkey.Parse(Get("CycleHotkey", "3|83"));
        }

        public string GetSlotDevice(int slot)
        {
            return Get("Slot" + slot + "Device", "");
        }

        public string GetSlotName(int slot)
        {
            return Get("Slot" + slot + "Name", "");
        }

        public static readonly int[] OpacityPresets = new int[] { 100, 95, 90, 85, 80, 70, 60, 50 };

        public float GetOpacity()
        {
            float value;
            if (!float.TryParse(Get("Opacity", "0.95"), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                value = 0.95f;
            if (value < 0.5f) value = 0.5f;
            if (value > 1f) value = 1f;
            return value;
        }

        public void SetOpacity(float value)
        {
            if (value < 0.5f) value = 0.5f;
            if (value > 1f) value = 1f;
            Set("Opacity", value.ToString("0.00", CultureInfo.InvariantCulture));
        }
    }

    public static class Startup
    {
        const string TaskName = "GameMate";

        static string RunSchtasks(string args)
        {
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo("schtasks.exe", args);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                    p.WaitForExit(5000);
                    return output;
                }
            }
            catch { return ""; }
        }

        // 由计划任务（最高权限）负责开机自启，避免写入 HKCU Run 产生非提权实例
        public static void Set(bool enabled)
        {
            RunSchtasks("/change /tn " + TaskName + " " + (enabled ? "/enable" : "/disable"));
        }

        public static bool IsEnabled()
        {
            string o = RunSchtasks("/query /tn " + TaskName + "/xml");
            if (o.IndexOf("<Task", StringComparison.OrdinalIgnoreCase) < 0) return false;
            return o.IndexOf("<Enabled>false</Enabled>", StringComparison.OrdinalIgnoreCase) < 0;
        }
    }
}
