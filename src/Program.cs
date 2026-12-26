using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("GameMate")]
[assembly: AssemblyDescription("极简音频输出设备切换器")]
[assembly: AssemblyProduct("GameMate")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace GameMate
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Native.SetProcessDPIAware(); }
            catch { }

            if (args.Length > 0)
            {
                string command = args[0].ToLowerInvariant();
                if (command == "--list" || command == "--selftest" || command == "--set")
                {
                    RunCommand(args);
                    return;
                }
                if (command == "--settings")
                {
                    OpenSettingsOnly();
                    return;
                }
            }

            bool createdNew;
            using (var mutex = new Mutex(true, "GameMate_SingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    // 已经在运行：通知主实例把托盘图标/悬浮小条唤回来，然后退出
                    SignalReshow();
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { Log(e.Exception); };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) { Log(e.ExceptionObject as Exception); };

                var cfg = new Config();
                bool firstRun = !cfg.Exists;
                cfg.Load();

                if (firstRun)
                    SetupFirstRun(cfg);

                Application.Run(new WidgetForm(cfg));
            }
        }

        static void SignalReshow()
        {
            try
            {
                bool createdNew;
                using (var evt = new EventWaitHandle(false, EventResetMode.AutoReset, "GameMate_ReshowTray", out createdNew))
                {
                    evt.Set();
                }
            }
            catch { }
        }

        static void OpenSettingsOnly()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            var cfg = new Config();
            cfg.Load();

            var widget = new WidgetForm(cfg);
            widget.SetTrayVisible(false);
            using (var settings = new SettingsForm(cfg, widget))
            {
                settings.ShowDialog();
            }
        }

        static void SetupFirstRun(Config cfg)
        {
            string startupError;
            bool startupEnabled = Startup.Set(true, out startupError);
            cfg.Set("AutoStart", startupEnabled ? "1" : "0");
            cfg.Set("ShowToast", "1");

            // 首次运行时把前三个播放设备绑定到 1/2/3 槽位，省去手动配置
            List<AudioDevice> devices = Audio.GetActiveDevices();
            for (int i = 0; i < 3 && i < devices.Count; i++)
            {
                cfg.Set("Slot" + (i + 1) + "Device", devices[i].Id);
                cfg.Set("Slot" + (i + 1) + "Name", devices[i].Name);
            }

            string saveError;
            if (!cfg.Save(out saveError))
                MessageBox.Show(saveError, "GameMate", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (!startupEnabled)
                MessageBox.Show(startupError, "开机自启", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        static void RunCommand(string[] args)
        {
            var output = new StringBuilder();
            string command = args[0].ToLowerInvariant();

            try
            {
                if (command == "--set" && args.Length > 1)
                {
                    bool setOk = Audio.SetDefault(args[1]);
                    output.AppendLine("SET_RESULT:" + setOk);
                }
                else
                {
                    List<AudioDevice> devices = Audio.GetActiveDevices();
                    string current = Audio.GetDefaultDeviceId();
                    output.AppendLine("DEFAULT:" + current);
                    output.AppendLine("COUNT:" + devices.Count);
                    foreach (AudioDevice device in devices)
                        output.AppendLine((device.Id == current ? "* " : "  ") + device.Name + " | " + device.Id);

                    if (command == "--selftest")
                    {
                        bool ok = !string.IsNullOrEmpty(current) && Audio.SetDefault(current);
                        output.AppendLine("SET_DEFAULT_RESULT:" + ok);
                    }
                }

                output.AppendLine("OK");
            }
            catch (Exception ex)
            {
                output.AppendLine("ERROR:" + ex);
            }

            string resultFile = Path.Combine(Path.GetTempPath(), "GameMate_cli.txt");
            try { File.WriteAllText(resultFile, output.ToString(), new UTF8Encoding(false)); }
            catch { }

            try
            {
                Native.AttachConsole(-1);
                Console.WriteLine(output.ToString());
            }
            catch { }
        }

        internal static void Log(Exception ex)
        {
            if (ex == null) return;
            try
            {
                Directory.CreateDirectory(Config.Dir);
                File.AppendAllText(Path.Combine(Config.Dir, "error.log"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch { }
        }
    }
}
