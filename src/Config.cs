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
            get { return File.Exists(FilePath) || File.Exists(FilePath + ".bak"); }
        }

        public void Load()
        {
            _values.Clear();
            TryLoad(FilePath);

            // 兜底：主文件读不出内容时，尝试备份
            if (_values.Count == 0)
                TryLoad(FilePath + ".bak");
        }

        void TryLoad(string path)
        {
            try { ReadInto(_values, path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static void ReadInto(Dictionary<string, string> target, string path)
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

        public bool Save()
        {
            string error;
            if (Save(out error)) return true;
            Program.Log(new IOException(error));
            return false;
        }

        public bool Save(out string error)
        {
            string temporary = null;
            error = null;
            try
            {
                Directory.CreateDirectory(Dir);

                bool exists = File.Exists(FilePath);
                var merged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                ReadInto(merged, FilePath);
                bool keepPrevious = merged.Count > 0;
                if (!keepPrevious)
                {
                    ReadInto(merged, FilePath + ".bak");
                }
                foreach (var kv in _values) merged[kv.Key] = kv.Value;

                var sb = new StringBuilder();
                foreach (var kv in merged)
                    sb.AppendLine(kv.Key + "=" + kv.Value);
                temporary = Path.Combine(Dir, "config-" + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(temporary, sb.ToString(), new UTF8Encoding(false));
                if (exists)
                    File.Replace(temporary, FilePath, keepPrevious ? FilePath + ".bak" : null);
                else
                    File.Move(temporary, FilePath);
                return true;
            }
            catch (Exception ex)
            {
                error = "保存配置失败：" + ex.Message;
                return false;
            }
            finally
            {
                if (temporary != null)
                {
                    try { File.Delete(temporary); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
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

        public static bool Set(bool enabled, out string error)
        {
            error = null;
            try
            {
                string tool = Path.Combine(Environment.SystemDirectory, "schtasks.exe");
                string args = "/change /tn " + TaskName + (enabled ? " /enable" : " /disable");
                var psi = new System.Diagnostics.ProcessStartInfo(tool, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    if (!p.WaitForExit(5000))
                    {
                        try { p.Kill(); } catch (InvalidOperationException) { }
                        error = "更新 GameMate 计划任务超时。";
                        return false;
                    }
                    if (p.ExitCode == 0) return true;
                    error = "更新 GameMate 计划任务失败（退出码 " + p.ExitCode
                        + "）。请检查任务是否存在，以及当前账户是否有权修改它。";
                }
            }
            catch (Exception ex) { error = "更新 GameMate 计划任务失败：" + ex.Message; }
            return false;
        }
    }
}
