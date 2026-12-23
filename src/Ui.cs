using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace GameMate
{
    static class Ui
    {
        public static readonly Color Accent = Color.FromArgb(76, 194, 255);
        public static readonly Color Bg = Color.FromArgb(32, 32, 38);
        public static readonly Color Panel = Color.FromArgb(44, 44, 52);
        public static readonly Color TextColor = Color.FromArgb(232, 233, 236);
        public static readonly Color SubText = Color.FromArgb(146, 149, 158);
        public static readonly Color Border = Color.FromArgb(66, 68, 80);

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void DrawSpeaker(Graphics g, RectangleF r, Color color)
        {
            float w = r.Width;
            float h = r.Height;
            float x = r.X;
            float y = r.Y;

            var body = new PointF[]
            {
                new PointF(x + 0.03f * w, y + 0.36f * h),
                new PointF(x + 0.26f * w, y + 0.36f * h),
                new PointF(x + 0.56f * w, y + 0.11f * h),
                new PointF(x + 0.56f * w, y + 0.89f * h),
                new PointF(x + 0.26f * w, y + 0.64f * h),
                new PointF(x + 0.03f * w, y + 0.64f * h)
            };

            using (var brush = new SolidBrush(color))
                g.FillPolygon(brush, body);

            using (var pen = new Pen(color, Math.Max(1f, 0.085f * w)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawArc(pen, x + 0.50f * w, y + 0.28f * h, 0.28f * w, 0.44f * h, -55f, 110f);
                g.DrawArc(pen, x + 0.56f * w, y + 0.13f * h, 0.43f * w, 0.74f * h, -55f, 110f);
            }
        }

        /// <summary>
        /// 托盘图标 —— 与应用图标（GameMate.ico / make_icon.ps1）同一套画法：
        /// 深色渐变圆角方块 + 白色手柄 + 青色声波。
        /// blocking=true 时在右下角加一个橙色圆点角标，保持"屏蔽中"一眼可见。
        /// </summary>
        public static void DrawGamepadIcon(Graphics g, int s, bool blocking)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // 背景圆角方块（与应用图标同几何、同配色）
            float bx = s * 0.035f, by = s * 0.035f;
            float bw = s * 0.93f, bh = s * 0.93f;
            float rad = s * 0.21f;
            var rect = new RectangleF(bx, by, bw, bh);
            using (var path = RoundRect(rect, rad))
            using (var grad = new LinearGradientBrush(rect,
                Color.FromArgb(255, 46, 54, 72), Color.FromArgb(255, 17, 21, 29), 90f))
            {
                g.FillPath(grad, path);
            }

            // 白色手柄
            using (var brush = new SolidBrush(Color.FromArgb(255, 240, 244, 250)))
            {
                float cy = s * 0.56f;
                float r1 = s * 0.155f;
                float lx = s * 0.185f, rx = s * 0.815f;
                g.FillEllipse(brush, lx - r1, cy - r1, r1 * 2, r1 * 2);
                g.FillEllipse(brush, rx - r1, cy - r1, r1 * 2, r1 * 2);
                g.FillRectangle(brush, lx, cy - s * 0.125f, s * 0.63f, s * 0.25f);
            }

            // 十字键 + 按键（用背景色挖空）
            using (var hole = new SolidBrush(Color.FromArgb(255, 24, 29, 39)))
            {
                float dx = s * 0.305f, dy = s * 0.56f;
                float arm = s * 0.080f, th = s * 0.028f;
                if (s <= 24) { arm = s * 0.105f; th = s * 0.040f; }
                g.FillRectangle(hole, dx - arm, dy - th, arm * 2, th * 2);
                g.FillRectangle(hole, dx - th, dy - arm, th * 2, arm * 2);

                if (s > 24)
                {
                    float br = s * 0.028f;
                    g.FillEllipse(hole, s * 0.675f - br, s * 0.56f - s * 0.055f - br, br * 2, br * 2);
                    g.FillEllipse(hole, s * 0.750f - br, s * 0.56f + s * 0.045f - br, br * 2, br * 2);
                }
            }

            // 青色声波
            using (var pen = new Pen(Color.FromArgb(255, 76, 194, 255), Math.Max(1.2f, s * 0.028f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float wx = s * 0.80f, wy = s * 0.28f;
                float r2 = s * 0.105f;
                g.DrawArc(pen, wx - r2, wy - r2, r2 * 2, r2 * 2, -50f, 100f);
                if (s > 24)
                {
                    float r3 = s * 0.175f;
                    g.DrawArc(pen, wx - r3, wy - r3, r3 * 2, r3 * 2, -50f, 100f);
                }
            }

            // 屏蔽中：右下角橙色圆点角标
            if (blocking)
            {
                float br = Math.Max(3.5f, s * 0.14f);
                float dotX = s - br * 0.72f, dotY = s - br * 0.72f;
                using (var brush = new SolidBrush(Color.FromArgb(255, 255, 168, 56)))
                    g.FillEllipse(brush, dotX - br, dotY - br, br * 2, br * 2);
                using (var pen = new Pen(Color.FromArgb(255, 24, 29, 39), Math.Max(1f, s * 0.03f)))
                    g.DrawEllipse(pen, dotX - br, dotY - br, br * 2, br * 2);
            }
        }

        public static Icon CreateTrayIcon(bool blocking)
        {
            const int size = 32;
            using (var bmp = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(bmp))
                    DrawGamepadIcon(g, size, blocking);

                IntPtr handle = bmp.GetHicon();
                try
                {
                    using (Icon tmp = Icon.FromHandle(handle))
                        return (Icon)tmp.Clone();
                }
                finally
                {
                    Native.DestroyIcon(handle);
                }
            }
        }
    }

    class ToastForm : Form
    {
        static ToastForm _current;

        string _text;
        Font _font;
        readonly Timer _timer;
        float _scale;
        Timer _fade;
        float _fadeTarget;
        float _fadePos;
        Bitmap _layer;
        IntPtr _layerBmp = IntPtr.Zero;
        int _alpha = 255;

        /// <summary>弹窗最终透明度，跟随小条的透明度设置（默认 94%）</summary>
        static float _baseOpacity = 0.94f;

        public static void SetBaseOpacity(float opacity)
        {
            _baseOpacity = Math.Max(0.35f, Math.Min(1f, opacity));
        }

        public static bool ShowToast(string text, float scale)
        {
            try
            {
                // 全屏游戏时不弹窗（新窗口/复用窗口都会把独占全屏游戏挤回桌面），
                // 由调用方用提示音兜底。强行弹窗可在配置加 FullscreenToast=1
                try
                {
                    if (!FullscreenToastAllowed && IsForegroundFullscreen())
                        return false;
                }
                catch
                {
                }

                try
                {
                    if (_current != null && !_current.IsDisposed)
                    {
                        _current.UpdateToast(text, scale);
                        return true;
                    }
                }
                catch
                {
                }

                var toast = new ToastForm(text, scale);
                _current = toast;
                toast.UpdateToast(text, scale);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>启动时（桌面状态下）预先创建提示窗并隐藏，切换时只复用不再新建窗口</summary>
        public static void Prewarm(float scale)
        {
            try
            {
                if (_current != null && !_current.IsDisposed) return;
                var toast = new ToastForm(" ", scale);
                _current = toast;
                toast.PrewarmShow();
            }
            catch
            {
            }
        }

        /// <summary>程序退出时释放常驻提示窗</summary>
        public static void Shutdown()
        {
            try
            {
                if (_current != null && !_current.IsDisposed)
                {
                    _current._timer.Stop();
                    _current.ReleaseLayer();
                    _current.Close();
                }
            }
            catch
            {
            }
            _current = null;
        }

        /// <summary>前台窗口是否铺满整个显示器（独占全屏或无边框全屏都算；系统桌面/外壳除外）</summary>
        public static bool IsForegroundFullscreen()
        {
            try
            {
                IntPtr hwnd = Native.GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;

                // 排除桌面和外壳窗口：它们铺满整个显示器，但不是“全屏应用”
                var className = new StringBuilder(64);
                if (Native.GetClassName(hwnd, className, 64) > 0)
                {
                    string cls = className.ToString();
                    if (cls == "Progman" || cls.StartsWith("WorkerW") || cls == "Shell_TrayWnd")
                        return false;
                }

                IntPtr hMon = Native.MonitorFromWindow(hwnd, 1 /* MONITOR_DEFAULTTONEAREST */);
                if (hMon == IntPtr.Zero) return false;

                Native.MONITORINFO mi = new Native.MONITORINFO();
                mi.cbSize = (uint)Marshal.SizeOf(typeof(Native.MONITORINFO));
                if (!Native.GetMonitorInfo(hMon, ref mi)) return false;

                Native.RECT r;
                if (!Native.GetWindowRect(hwnd, out r)) return false;

                // 窗口覆盖整个显示器即视为全屏（允许 2px 误差）
                bool covers = r.left <= mi.rcMonitor.left + 2 && r.top <= mi.rcMonitor.top + 2
                    && r.right >= mi.rcMonitor.right - 2 && r.bottom >= mi.rcMonitor.bottom - 2;
                if (covers) return true;

                // 兜底：系统报告的独占全屏状态（老游戏独占模式可能拿不到窗口矩形）
                try
                {
                    int quns;
                    if (Native.SHQueryUserNotificationState(out quns) == 0 && quns == 3 /* D3D_FULL_SCREEN */)
                        return true;
                }
                catch { }

                return false;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>独占全屏/演示模式下是否仍显示提示（读取配置，默认关）</summary>
        public static bool FullscreenToastAllowed
        {
            get
            {
                try
                {
                    var cfg = new Config();
                    cfg.Load();
                    return cfg.GetBool("FullscreenToast", false);
                }
                catch { return false; }
            }
        }

        ToastForm(string text, float scale)
        {
            _text = text;
            _scale = scale;
            _font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(22, 22, 27);
            AutoScaleMode = AutoScaleMode.None;

            LayoutToast(text, scale);

            _timer = new Timer();
            _timer.Interval = 1600;
            _timer.Tick += delegate
            {
                _timer.Stop();
                StartFade(0f);
            };
            _timer.Start();
        }

        void LayoutToast(string text, float scale)
        {
            Size textSize = TextRenderer.MeasureText(text, _font);
            int w = textSize.Width + (int)(74 * scale);
            int h = (int)(50 * scale);
            if (w < (int)(170 * scale)) w = (int)(170 * scale);

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Left + (wa.Width - w) / 2, wa.Bottom - h - (int)(76 * scale));
            Size = new Size(w, h);
        }

        /// <summary>复用已有窗口：改字、重新布局、重新渲染并淡入显示（不新建窗口）</summary>
        public void UpdateToast(string text, float scale)
        {
            _text = text;
            _scale = scale;
            LayoutToast(text, scale);

            if (!Visible)
            {
                _fadePos = 0f;
                _alpha = 0;
                RenderLayer();
                Show();
            }
            else
            {
                RenderLayer();
            }

            StartFade(_baseOpacity);
            _timer.Stop();
            _timer.Interval = 1600;
            _timer.Start();
        }

        void StartFade(float target)
        {
            if (_fade == null)
            {
                _fade = new Timer();
                _fade.Interval = 12;
                _fade.Tick += FadeTick;
            }
            _fadeTarget = target;
            _fade.Start();
        }

        void FadeTick(object sender, EventArgs e)
        {
            float step = 0.12f;
            if (_fadePos < _fadeTarget)
            {
                _fadePos = Math.Min(_fadeTarget, _fadePos + step);
                _alpha = (int)(_fadePos * 255f);
                PushLayer((byte)_alpha);
                if (_fadePos >= _fadeTarget) _fade.Stop();
            }
            else
            {
                _fadePos = Math.Max(_fadeTarget, _fadePos - step);
                _alpha = (int)(_fadePos * 255f);
                PushLayer((byte)_alpha);
                if (_fadePos <= _fadeTarget)
                {
                    _fade.Stop();
                    if (_fadeTarget == 0f) Hide();
                }
            }
        }

        /// <summary>渲染当前内容为预乘 alpha 位图并推送给分层窗口</summary>
        void RenderLayer()
        {
            ReleaseLayer();
            if (Width <= 0 || Height <= 0) return;

            try
            {
                Bitmap bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                    PaintPill(g, Width, Height);
                }

                // UpdateLayeredWindow 需要预乘 alpha 的像素
                Rectangle rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
                BitmapData data = bmp.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                try
                {
                    int bytes = Math.Abs(data.Stride) * data.Height;
                    byte[] buffer = new byte[bytes];
                    Marshal.Copy(data.Scan0, buffer, 0, bytes);
                    for (int i = 0; i < bytes; i += 4)
                    {
                        int a = buffer[i + 3];
                        if (a < 255)
                        {
                            buffer[i] = (byte)(buffer[i] * a / 255);
                            buffer[i + 1] = (byte)(buffer[i + 1] * a / 255);
                            buffer[i + 2] = (byte)(buffer[i + 2] * a / 255);
                        }
                    }
                    Marshal.Copy(buffer, 0, data.Scan0, bytes);
                }
                finally
                {
                    bmp.UnlockBits(data);
                }

                _layer = bmp;
                _layerBmp = bmp.GetHbitmap(Color.FromArgb(0));
                PushLayer((byte)_alpha);
            }
            catch
            {
            }
        }

        void PushLayer(byte alpha)
        {
            if (!IsHandleCreated || _layer == null || _layerBmp == IntPtr.Zero) return;

            try
            {
                IntPtr screenDc = Native.GetDC(IntPtr.Zero);
                IntPtr memDc = Native.CreateCompatibleDC(screenDc);
                IntPtr old = Native.SelectObject(memDc, _layerBmp);
                Native.POINT dst = new Native.POINT { X = Location.X, Y = Location.Y };
                Native.SIZE size = new Native.SIZE { W = Width, H = Height };
                Native.POINT src = new Native.POINT { X = 0, Y = 0 };
                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
                {
                    BlendOp = 0, // AC_SRC_OVER
                    BlendFlags = 0,
                    SourceConstantAlpha = alpha,
                    AlphaFormat = 1 // AC_SRC_ALPHA
                };
                Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
                Native.SelectObject(memDc, old);
                Native.DeleteDC(memDc);
                Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
            catch
            {
            }
        }

        void ReleaseLayer()
        {
            if (_layerBmp != IntPtr.Zero)
            {
                try { Native.DeleteObject(_layerBmp); } catch { }
                _layerBmp = IntPtr.Zero;
            }
            if (_layer != null)
            {
                _layer.Dispose();
                _layer = null;
            }
        }

        static GraphicsPath Pill(float w, float h)
        {
            var path = new GraphicsPath();
            // GDI+ 角度为顺时针（y 轴向下）：0°=右，90°=下，180°=左，270°=上。
            // AddArc 参数是外接矩形，两端圆帽直径必须等于高度。
            // 路径从左中点起、左中点收，闭合无缝：
            float d = h;
            path.AddArc(0, 0, d, d, 180, 90);        // 左中 → 上（左帽上半）
            path.AddArc(w - d, 0, d, d, 270, 90);    // 上 → 右（右上四分之一圆）
            path.AddArc(w - d, h - d, d, d, 0, 90);  // 右 → 下（右下四分之一圆）
            path.AddArc(0, h - d, d, d, 90, 90);     // 下 → 左中（左帽下半，回到起点）
            path.CloseFigure();
            return path;
        }

        /// <summary>启动时预渲染并隐藏（不闪烁）</summary>
        public void PrewarmShow()
        {
            _alpha = 0;
            LayoutToast(_text, _scale);
            RenderLayer();
            Show();
            Hide();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000;   // WS_EX_NOACTIVATE
                cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW
                cp.ExStyle |= 0x00080000;   // WS_EX_LAYERED
                return cp;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_current == this) _current = null;
            base.OnFormClosed(e);
        }

        public void ForceClose()
        {
            try
            {
                _timer.Stop();
                Close();
            }
            catch
            {
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintPill(e.Graphics, Width, Height);
        }

        void PaintPill(Graphics g, int w, int h)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 胶囊背景 + 微光描边
            using (GraphicsPath path = Pill(w, h))
            {
                using (var brush = new SolidBrush(Color.FromArgb(238, 24, 25, 31)))
                    g.FillPath(brush, path);
                using (var pen = new Pen(Color.FromArgb(110, 76, 194, 255), 1.4f))
                    g.DrawPath(pen, path);
            }

            // 品牌蓝圆形图标 + 白色扬声器
            float circle = 32f * _scale;
            var iconRect = new RectangleF(11f * _scale, (h - circle) / 2f, circle, circle);
            using (var brush = new SolidBrush(Color.FromArgb(46, 76, 194, 255)))
                g.FillEllipse(brush, iconRect);
            using (var pen = new Pen(Color.FromArgb(140, 76, 194, 255), 1.2f))
                g.DrawEllipse(pen, iconRect);

            float sp = circle * 0.5f;
            Ui.DrawSpeaker(g,
                new RectangleF(iconRect.X + (circle - sp) / 2f, iconRect.Y + (circle - sp) / 2f, sp, sp),
                Ui.Accent);

            float textX = iconRect.Right + 13f * _scale;
            var textRect = new RectangleF(textX, 0, w - textX - 22f * _scale, h);
            using (var brush = new SolidBrush(Ui.TextColor))
            using (var sf = new StringFormat
            {
                LineAlignment = StringAlignment.Center,
                FormatFlags = StringFormatFlags.NoWrap,
                Trimming = StringTrimming.EllipsisCharacter
            })
            {
                g.DrawString(_text, _font, brush, textRect, sf);
            }
        }
    }

    /// <summary>
    /// 切换提示音：内存合成正弦波音阶，柔和悦耳。
    /// 切到第 N 个设备播放前 N 个上行李度音；失败播两声下行低音。
    /// </summary>
    static class SoundCue
    {
        const int RATE = 44100;
        static readonly int[] Notes = { 523, 587, 659, 784, 880, 988 }; // C5 D5 E5 G5 A5 B5

        public static void PlayDeviceIndex(int index)
        {
            int n = Math.Max(1, Math.Min(index, Notes.Length));
            List<short> samples = new List<short>();
            for (int i = 0; i < n; i++)
            {
                if (i > 0) AddSilence(samples, 90);
                AddNote(samples, Notes[i], 160);
            }
            Play(samples);
        }

        public static void PlayFail()
        {
            List<short> samples = new List<short>();
            AddNote(samples, 330, 200);
            AddSilence(samples, 60);
            AddNote(samples, 220, 340);
            Play(samples);
        }

        static void AddNote(List<short> samples, int freq, int ms)
        {
            int count = RATE * ms / 1000;
            int fadeIn = RATE * 14 / 1000;
            int fadeOut = RATE * 80 / 1000;
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / RATE;
                double env = 1.0;
                if (i < fadeIn) env = (double)i / fadeIn;
                else if (i > count - fadeOut) env = (double)(count - i) / fadeOut;

                // 加一点二次谐波，音色更接近“叮”而不是蜂鸣
                double wave = Math.Sin(2 * Math.PI * freq * t) + 0.35 * Math.Sin(2 * Math.PI * freq * 2 * t);
                samples.Add((short)(wave * env * 9500));
            }
        }

        static void AddSilence(List<short> samples, int ms)
        {
            int count = RATE * ms / 1000;
            for (int i = 0; i < count; i++) samples.Add(0);
        }

        static void Play(List<short> samples)
        {
            try
            {
                byte[] wav = BuildWav(samples);
                System.Threading.ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        using (var player = new System.Media.SoundPlayer(new MemoryStream(wav)))
                            player.PlaySync();
                    }
                    catch
                    {
                    }
                });
            }
            catch
            {
                try { Console.Beep(880, 120); }
                catch { }
            }
        }

        static byte[] BuildWav(List<short> samples)
        {
            int dataLen = samples.Count * 2;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(0x46464952u);              // "RIFF"
            w.Write(36 + dataLen);
            w.Write(0x45564157u);              // "WAVE"
            w.Write(0x20746D66u);              // "fmt "
            w.Write(16);
            w.Write((short)1);                 // PCM
            w.Write((short)1);                 // mono
            w.Write(RATE);
            w.Write(RATE * 2);                 // byte rate
            w.Write((short)2);                 // block align
            w.Write((short)16);                // bits
            w.Write(0x61746164u);              // "data"
            w.Write(dataLen);
            foreach (short v in samples) w.Write(v);
            w.Flush();
            return ms.ToArray();
        }
    }
}
