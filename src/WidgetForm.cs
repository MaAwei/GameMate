using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Threading;
using Timer = System.Windows.Forms.Timer;
using System.Windows.Forms;

namespace GameMate
{
    class WidgetForm : Form
    {
        const int WM_HOTKEY = 0x0312;
        const uint MOD_NOREPEAT = 0x4000;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW：不出现在 Alt+Tab 后台任务列表
                return cp;
            }
        }

        readonly Config _cfg;
        readonly Timer _poll;
        readonly NotifyIcon _tray;
        readonly ContextMenuStrip _menu;
        readonly List<IGameMateModule> _modules;
        bool _lastHighlight;
        bool _startupNotified;
        readonly Font _nameFont;

        List<AudioDevice> _devices = new List<AudioDevice>();
        string _defaultId;
        string _displayName = "读取设备…";
        float _scale = 1f;

        bool _hover;
        bool _mouseDown;
        bool _dragging;
        bool _exiting;
        Point _downScreen;
        Point _formLocation;

        uint _taskbarCreatedMsg;          // explorer 重启广播，用于自动找回托盘图标
        EventWaitHandle _reshowSignal;    // 桌面快捷方式二次点击 → 唤回图标/小条

        readonly Timer _hideTimer;
        Timer _anim;
        Point _animFrom;
        Point _animTo;
        int _animStep;
        bool _animHides;
        bool _sliding;
        bool _hidden;
        int _edge; // 0=不吸附, 1=左, 2=右, 3=上, 4=下
        Point _flushLocation;
        bool _suppressHide;
        bool _ignoreClick;
        const int AnimSteps = 9;

        public WidgetForm(Config cfg)
        {
            _cfg = cfg;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(24, 24, 30);
            AutoScaleMode = AutoScaleMode.None;
            Text = "GameMate";
            _nameFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);

            _menu = new ContextMenuStrip();
            _menu.ShowCheckMargin = true;
            _menu.ShowImageMargin = false;
            _menu.Opening += MenuOpening;
            _menu.Closed += delegate
            {
                if (_edge != 0 && !_suppressHide && !Bounds.Contains(Cursor.Position))
                    StartHideTimer(600);
            };

            _hideTimer = new Timer();
            _hideTimer.Interval = 700;
            _hideTimer.Tick += delegate { HideTimerTick(); };

            _tray = new NotifyIcon();
            _tray.Icon = Ui.CreateTrayIcon(false);
            _tray.Text = "GameMate";
            _tray.ContextMenuStrip = _menu;
            _tray.Visible = true;
            _tray.MouseDoubleClick += delegate { ToggleWidget(); };

            // 托盘图标按配置常驻任务栏或收进折叠栏（开机时资源管理器登记图标会读这里的状态）
            TrayFold.EnsureState(_cfg.GetBool("TrayPromoted", false));

            _poll = new Timer();
            _poll.Interval = 2000;
            _poll.Tick += delegate { PollDefaultDevice(); };
            _poll.Start();

            _modules = ModuleRegistry.CreateAll(_cfg);
            foreach (IGameMateModule module in _modules)
            {
                try { module.Start(); } catch { }
            }

            // 监听 explorer 重启广播 + 二次启动信号，自动找回托盘图标
            _taskbarCreatedMsg = Native.RegisterWindowMessage("TaskbarCreated");
            try
            {
                bool createdSignal;
                _reshowSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "GameMate_ReshowTray", out createdSignal);
                Thread reshowWatcher = new Thread(ReshowWatcher);
                reshowWatcher.IsBackground = true;
                reshowWatcher.Start();
            }
            catch { }
        }

        /// <summary>等待其他实例发来的"重新显示托盘图标"信号（桌面快捷方式二次点击）。</summary>
        void ReshowWatcher()
        {
            while (true)
            {
                try { _reshowSignal.WaitOne(); }
                catch { return; }

                if (IsDisposed) return;
                try { BeginInvoke(new MethodInvoker(delegate { ReShowTray(true); })); }
                catch { return; }
            }
        }

        /// <summary>重新注册托盘图标（explorer 重启或图标丢失后调用）。</summary>
        void ReShowTray(bool showWidget)
        {
            try
            {
                _tray.Visible = false;
                _tray.Visible = true;
                TrayFold.EnsureState(_cfg.GetBool("TrayPromoted", false));
                if (showWidget) ShowWidget();
            }
            catch { }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            uint dpi = 96;
            try
            {
                uint windowDpi = Native.GetDpiForWindow(Handle);
                if (windowDpi > 0) dpi = windowDpi;
            }
            catch
            {
                dpi = (uint)DeviceDpi;
            }
            _scale = Math.Max(1f, dpi / 96f);
            _devices = Audio.GetActiveDevices();
            _defaultId = Audio.GetDefaultDeviceId();
            Opacity = _cfg.GetOpacity();
            ApplyDefaultName(false);
            RecalcSize();
            RestorePosition();
            ApplyHotkeys(false);
        }

        public void SetTrayVisible(bool visible)
        {
            _tray.Visible = visible;
        }

        public void ApplyConfig()
        {
            ApplyHotkeys(true);
            _devices = Audio.GetActiveDevices();
            _defaultId = Audio.GetDefaultDeviceId();
            Opacity = _cfg.GetOpacity();
            ApplyDefaultName(true);

            if (!_cfg.GetBool("EdgeHide", true) && _edge != 0)
            {
                StopHideTimer();
                _edge = 0;
                AnimateTo(_flushLocation, false);
                SavePosition();
            }
        }

        void SetOpacity(int percent)
        {
            _cfg.SetOpacity(percent / 100f);
            Opacity = _cfg.GetOpacity();
            ToastForm.SetBaseOpacity(_cfg.GetOpacity());
            _cfg.Save();
        }

        void ApplyDefaultName(bool resize)
        {
            string name = null;
            if (!string.IsNullOrEmpty(_defaultId))
            {
                AudioDevice d = _devices.Find(delegate(AudioDevice x) { return x.Id == _defaultId; });
                name = d != null ? d.Name : Audio.GetDeviceName(_defaultId);
            }
            if (string.IsNullOrEmpty(name)) name = "无播放设备";

            _displayName = name;
            if (resize) RecalcSize();
            UpdateTrayText();
            Invalidate();
        }

        void RecalcSize()
        {
            if (!IsHandleCreated) return;

            int textWidth = TextRenderer.MeasureText(_displayName, _nameFont, new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
            int maxText = (int)(238 * _scale);
            if (textWidth > maxText) textWidth = maxText;

            int width = (int)(11 * _scale) + (int)(17 * _scale) + (int)(9 * _scale) + textWidth + (int)(24 * _scale);
            int minWidth = (int)(132 * _scale);
            if (width < minWidth) width = minWidth;

            Size = new Size(width, (int)(38 * _scale));

            if (_edge != 0 && IsHandleCreated)
            {
                _flushLocation = FlushForEdge(_edge, _flushLocation, Screen.FromPoint(_flushLocation).WorkingArea);
                Location = _hidden ? HiddenLocation() : _flushLocation;
            }

            Invalidate();
        }

        void RestorePosition()
        {
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            int x = _cfg.GetInt("X", int.MinValue);
            int y = _cfg.GetInt("Y", int.MinValue);

            if (x == int.MinValue || y == int.MinValue)
            {
                x = wa.Right - Width - (int)(30 * _scale);
                y = wa.Top + (int)(110 * _scale);
            }

            x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
            y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));

            _edge = 0;
            if (_cfg.GetBool("EdgeHide", true))
            {
                int edge = _cfg.GetInt("Edge", 0);
                if (edge >= 1 && edge <= 4) _edge = edge;
            }

            if (_edge != 0)
            {
                wa = Screen.FromPoint(new Point(x + Width / 2, y + Height / 2)).WorkingArea;
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
                y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
                _flushLocation = FlushForEdge(_edge, new Point(x, y), wa);
                Location = _flushLocation;
                StartHideTimer(2200);
            }
            else
            {
                _flushLocation = new Point(x, y);
                Location = _flushLocation;
            }
        }

        Point FlushForEdge(int edge, Point basePoint, Rectangle wa)
        {
            switch (edge)
            {
                case 1: return new Point(wa.Left, basePoint.Y);
                case 2: return new Point(wa.Right - Width, basePoint.Y);
                case 3: return new Point(basePoint.X, wa.Top);
                case 4: return new Point(basePoint.X, wa.Bottom - Height);
            }
            return basePoint;
        }

        void SavePosition()
        {
            _cfg.Set("X", _flushLocation.X.ToString());
            _cfg.Set("Y", _flushLocation.Y.ToString());
            _cfg.Set("Edge", _edge.ToString());
            _cfg.Save();
        }

        void SnapAfterDrag()
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            int threshold = (int)(26 * _scale);
            int dl = Math.Abs(Left - wa.Left);
            int dr = Math.Abs(wa.Right - (Left + Width));
            int dt = Math.Abs(Top - wa.Top);
            int db = Math.Abs(wa.Bottom - (Top + Height));
            int min = Math.Min(Math.Min(dl, dr), Math.Min(dt, db));

            int edge = 0;
            if (_cfg.GetBool("EdgeHide", true) && min <= threshold)
            {
                if (min == dl) edge = 1;
                else if (min == dr) edge = 2;
                else if (min == dt) edge = 3;
                else edge = 4;
            }

            _edge = edge;
            if (edge != 0)
            {
                _flushLocation = FlushForEdge(edge, Location, wa);
                Location = _flushLocation;
            }
            else
            {
                _flushLocation = Location;
            }

            SavePosition();
        }

        Point HiddenLocation()
        {
            Rectangle wa = Screen.FromPoint(_flushLocation).WorkingArea;
            int strip = Math.Max(5, (int)(8 * _scale));
            switch (_edge)
            {
                case 1: return new Point(wa.Left - Width + strip, _flushLocation.Y);
                case 2: return new Point(wa.Right - strip, _flushLocation.Y);
                case 3: return new Point(_flushLocation.X, wa.Top - Height + strip);
                case 4: return new Point(_flushLocation.X, wa.Bottom - strip);
            }
            return _flushLocation;
        }

        void StartHideTimer(int ms)
        {
            _hideTimer.Stop();
            _hideTimer.Interval = ms;
            _hideTimer.Start();
        }

        void StopHideTimer()
        {
            _hideTimer.Stop();
        }

        void HideTimerTick()
        {
            _hideTimer.Stop();
            if (_suppressHide || _menu.Visible || _edge == 0 || _hidden) return;
            AnimateTo(HiddenLocation(), true);
        }

        void AnimateTo(Point target, bool hidden)
        {
            if (_anim == null)
            {
                _anim = new Timer();
                _anim.Interval = 15;
                _anim.Tick += AnimTick;
            }
            _anim.Stop();
            _animFrom = Location;
            _animTo = target;
            _animStep = 0;
            _animHides = hidden;
            _sliding = true;
            _anim.Start();
        }

        void AnimTick(object sender, EventArgs e)
        {
            _animStep++;
            float t = (float)_animStep / AnimSteps;
            if (t > 1f) t = 1f;
            int x = _animFrom.X + (int)Math.Round((_animTo.X - _animFrom.X) * t);
            int y = _animFrom.Y + (int)Math.Round((_animTo.Y - _animFrom.Y) * t);
            Location = new Point(x, y);

            if (_animStep >= AnimSteps)
            {
                _anim.Stop();
                Location = _animTo;
                _sliding = false;
                _hidden = _animHides;
            }
        }

        void PollDefaultDevice()
        {
            if (!IsHandleCreated) return;

            // 托盘图标保持按配置校正（资源管理器会周期性把它改回任务栏）
            TrayFold.EnsureState(_cfg.GetBool("TrayPromoted", false));

            if (!_startupNotified)
            {
                _startupNotified = true;
                try { _tray.ShowBalloonTip(3000, "GameMate", "已启动：游戏时自动屏蔽 Win 键", ToolTipIcon.Info); }
                catch { }
            }

            string id = Audio.GetDefaultDeviceId();
            if (id != _defaultId)
            {
                _defaultId = id;
                _devices = Audio.GetActiveDevices();
                ApplyDefaultName(true);
            }

            bool nowBlocking = false;
            foreach (IGameMateModule module in _modules)
            {
                if (module.HighlightsTray) nowBlocking = true;
                try { module.Tick(); } catch { }
            }

            if (nowBlocking != _lastHighlight)
            {
                _lastHighlight = nowBlocking;
                try
                {
                    Icon old = _tray.Icon;
                    _tray.Icon = Ui.CreateTrayIcon(nowBlocking);
                    if (old != null) old.Dispose();
                }
                catch { }
                UpdateTrayText();
            }
        }

        void UpdateTrayText()
        {
            string text = "GameMate - " + _displayName;
            if (_lastHighlight) text = "GameMate - 屏蔽 Win 键中";
            if (text.Length > 62) text = text.Substring(0, 62);
            _tray.Text = text;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 圆角渐变背景（与圆角区域一致，修掉原来方角描边的违和感）
            using (GraphicsPath path = Ui.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 9f * _scale))
            {
                using (var brush = new LinearGradientBrush(ClientRectangle,
                    Color.FromArgb(44, 45, 55), Color.FromArgb(25, 26, 32), 90f))
                {
                    g.FillPath(brush, path);
                }
                using (var pen = new Pen(_hover ? Color.FromArgb(150, 76, 194, 255) : Ui.Border, 1f))
                    g.DrawPath(pen, path);
            }

            // 收起时在露出的细边上画一条强调色，提示可以从这里拉出
            if (_hidden && _edge != 0)
            {
                float thickness = Math.Max(2f, 2f * _scale);
                using (var brush = new SolidBrush(Ui.Accent))
                {
                    switch (_edge)
                    {
                        case 1: g.FillRectangle(brush, Width - thickness, Height * 0.22f, thickness, Height * 0.56f); break;
                        case 2: g.FillRectangle(brush, 0, Height * 0.22f, thickness, Height * 0.56f); break;
                        case 3: g.FillRectangle(brush, Width * 0.22f, Height - thickness, Width * 0.56f, thickness); break;
                        case 4: g.FillRectangle(brush, Width * 0.22f, 0, Width * 0.56f, thickness); break;
                    }
                }
            }

            float pad = 11f * _scale;
            float iconSize = 17f * _scale;
            Ui.DrawSpeaker(g, new RectangleF(pad, (Height - iconSize) / 2f, iconSize, iconSize),
                Color.FromArgb(236, 237, 241));

            float textX = pad + iconSize + 9f * _scale;
            TextRenderer.DrawText(g, _displayName, _nameFont,
                new Rectangle((int)textX, 0, Width - (int)textX - (int)(21 * _scale), Height),
                Color.FromArgb(236, 237, 242),
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            // 右侧下拉箭头
            using (var pen = new Pen(Color.FromArgb(148, 152, 165), Math.Max(1.4f, 1.4f * _scale)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float cx = Width - 13f * _scale;
                float cy = Height / 2f;
                float r = 3.1f * _scale;
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - r, cy - r * 0.55f),
                    new PointF(cx, cy + r * 0.6f),
                    new PointF(cx + r, cy - r * 0.55f)
                });
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            // 桌面状态下预创建提示窗，之后切换时复用，避免全屏游戏中新建窗口导致游戏被挤回桌面
            ToastForm.Prewarm(_scale);
            ToastForm.SetBaseOpacity(_cfg.GetOpacity());

            // 开机时 explorer 可能还没准备好接收托盘图标：前 30 秒内重试 3 次注册
            int trayRetries = 0;
            var trayRetry = new Timer();
            trayRetry.Interval = 5000;
            trayRetry.Tick += delegate
            {
                trayRetries++;
                if (trayRetries >= 3) { trayRetry.Stop(); trayRetry.Dispose(); }
                ReShowTray(false);
            };
            trayRetry.Start();

            // 启动几秒后回收一次工作集，降低后台常驻内存
            var trim = new Timer();
            trim.Interval = 5000;
            trim.Tick += delegate
            {
                trim.Stop();
                trim.Dispose();
                try
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                    Native.SetProcessWorkingSetSize(Native.GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
                }
                catch
                {
                }
            };
            trim.Start();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateRegion();
        }

        void UpdateRegion()
        {
            if (Width <= 0 || Height <= 0) return;
            using (GraphicsPath path = Ui.RoundRect(new RectangleF(0, 0, Width, Height), 8f * _scale))
                Region = new Region(path);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            Cursor = Cursors.Hand;
            StopHideTimer();

            if (_edge != 0 && (_hidden || (_sliding && _animHides)))
                AnimateTo(_flushLocation, false);

            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            Cursor = Cursors.Default;

            if (_edge != 0 && !_hidden && !_suppressHide)
                StartHideTimer(700);

            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                StopHideTimer();

                if (_hidden || _sliding)
                {
                    if (_anim != null) _anim.Stop();
                    _sliding = false;
                    _hidden = false;
                    AnimateTo(_flushLocation, false);
                    _ignoreClick = true;
                    return;
                }

                _ignoreClick = false;
                _mouseDown = true;
                _dragging = false;
                _downScreen = Cursor.Position;
                _formLocation = Location;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_mouseDown) return;

            Point now = Cursor.Position;
            int dx = now.X - _downScreen.X;
            int dy = now.Y - _downScreen.Y;

            if (!_dragging && (Math.Abs(dx) > 3 || Math.Abs(dy) > 3))
            {
                _dragging = true;
                Cursor = Cursors.SizeAll;
            }
            if (_dragging)
            {
                Rectangle wa = Screen.FromPoint(now).WorkingArea;
                int x = _formLocation.X + dx;
                int y = _formLocation.Y + dy;
                x = Math.Max(wa.Left, Math.Min(x, wa.Right - Width));
                y = Math.Max(wa.Top, Math.Min(y, wa.Bottom - Height));
                Location = new Point(x, y);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.Button == MouseButtons.Right)
            {
                _mouseDown = false;
                _dragging = false;

                if (_hidden || _sliding)
                {
                    if (_anim != null) _anim.Stop();
                    _sliding = false;
                    _hidden = false;
                    AnimateTo(_flushLocation, false);
                    return;
                }

                _menu.Show(Cursor.Position);
                return;
            }

            if (e.Button != MouseButtons.Left) return;

            if (_ignoreClick)
            {
                _ignoreClick = false;
                return;
            }

            bool wasDragging = _dragging;
            _mouseDown = false;
            _dragging = false;

            if (wasDragging)
            {
                Cursor = Cursors.Hand;
                SnapAfterDrag();
            }
            else
            {
                ShowDeviceMenu();
            }
        }

        void ShowDeviceMenu()
        {
            _menu.Show(this, new Point(0, Height + 2));
        }

        void MenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _devices = Audio.GetActiveDevices();
            _defaultId = Audio.GetDefaultDeviceId();

            _menu.Items.Clear();

            foreach (IGameMateModule module in _modules)
                module.BuildMenu(_menu.Items);

            if (_devices.Count == 0)
            {
                var none = new ToolStripMenuItem("（未找到播放设备）");
                none.Enabled = false;
                _menu.Items.Add(none);
            }
            else
            {
                foreach (AudioDevice device in _devices)
                {
                    var item = new ToolStripMenuItem(device.Name);
                    item.Checked = device.Id == _defaultId;
                    AudioDevice captured = device;
                    item.Click += delegate { SwitchTo(captured); };
                    _menu.Items.Add(item);
                }
            }

            _menu.Items.Add(new ToolStripSeparator());

            var opacityMenu = new ToolStripMenuItem("透明度");
            foreach (int preset in Config.OpacityPresets)
            {
                int percent = preset;
                var sub = new ToolStripMenuItem(percent + "%");
                sub.Checked = Math.Abs(Opacity * 100 - percent) < 0.5f;
                sub.Click += delegate { SetOpacity(percent); };
                opacityMenu.DropDownItems.Add(sub);
            }
            _menu.Items.Add(opacityMenu);

            bool edgeHide = _cfg.GetBool("EdgeHide", true);
            var edgeItem = new ToolStripMenuItem("贴边自动隐藏");
            edgeItem.Checked = edgeHide;
            edgeItem.Click += delegate
            {
                bool enable = !_cfg.GetBool("EdgeHide", true);
                _cfg.Set("EdgeHide", enable ? "1" : "0");
                _cfg.Save();

                if (!enable)
                {
                    StopHideTimer();
                    if (_edge != 0)
                    {
                        _edge = 0;
                        AnimateTo(_flushLocation, false);
                        SavePosition();
                    }
                }
                else if (_edge != 0)
                {
                    StartHideTimer(600);
                }
            };
            _menu.Items.Add(edgeItem);

            var trayItem = new ToolStripMenuItem("托盘图标常驻任务栏");
            trayItem.Checked = _cfg.GetBool("TrayPromoted", false);
            trayItem.Click += delegate
            {
                bool on = !_cfg.GetBool("TrayPromoted", false);
                _cfg.Set("TrayPromoted", on ? "1" : "0");
                _cfg.Save();
                TrayFold.EnsureState(on);
            };
            _menu.Items.Add(trayItem);

            _menu.Items.Add("设置…", null, delegate { OpenSettings(); });
            if (Visible)
                _menu.Items.Add("隐藏控件", null, delegate { Hide(); });
            else
                _menu.Items.Add("显示控件", null, delegate { ShowWidget(); });
            _menu.Items.Add("退出", null, delegate { ExitApp(); });
        }

        void OpenSettings()
        {
            _suppressHide = true;
            StopHideTimer();
            try
            {
                using (var form = new SettingsForm(_cfg, this))
                {
                    form.ShowDialog(this);
                }
            }
            finally
            {
                _suppressHide = false;
                if (_edge != 0 && !Bounds.Contains(Cursor.Position))
                    StartHideTimer(500);
            }
        }

        public void SwitchTo(AudioDevice device)
        {
            if (device == null) return;

            bool ok = Audio.SetDefault(device.Id);
            if (!ok)
            {
                // 第一次失败：稍等重试（设备可能正在初始化）
                try { System.Threading.Thread.Sleep(300); } catch { }
                ok = Audio.SetDefault(device.Id);
            }
            if (!ok)
            {
                // 仍失败：按名称模糊重找一遍再试最后一次
                try
                {
                    string baseName = BaseName(device.Name);
                    var fresh = Audio.GetActiveDevices();
                    var alt = fresh.Find(delegate(AudioDevice d)
                    {
                        return d.Id != device.Id && string.Equals(BaseName(d.Name), baseName, StringComparison.OrdinalIgnoreCase);
                    });
                    if (alt != null) ok = Audio.SetDefault(alt.Id);
                }
                catch { }
            }

            if (!ok)
            {
                if (!ToastForm.ShowToast("切换失败：" + device.Name, _scale))
                    PlayFailCue();
                return;
            }

            _defaultId = device.Id;
            _displayName = string.IsNullOrEmpty(device.Name) ? Audio.GetDeviceName(device.Id) : device.Name;
            if (string.IsNullOrEmpty(_displayName)) _displayName = "无播放设备";
            RecalcSize();
            UpdateTrayText();
            Invalidate();

            if (_cfg.GetBool("ShowToast", true))
            {
                // 全屏时弹窗会把游戏挤回桌面，此时用提示音代替：切到第几个设备就响几声
                if (!ToastForm.ShowToast(_displayName, _scale))
                {
                    if (_cfg.GetBool("SoundCue", true)) PlaySwitchCue(device.Id);
                }
            }
        }

        void PlaySwitchCue(string deviceId)
        {
            try
            {
                List<AudioDevice> list = Audio.GetActiveDevices();
                int index = list.FindIndex(delegate(AudioDevice d) { return d.Id == deviceId; });
                int times = index < 0 ? 1 : index + 1;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { SoundCue.PlayDeviceIndex(times); });
            }
            catch
            {
            }
        }

        void PlayFailCue()
        {
            try { SoundCue.PlayFail(); }
            catch { }
        }

        static string BaseName(string friendlyName)
        {
            if (string.IsNullOrEmpty(friendlyName)) return "";
            int i = friendlyName.IndexOf(" (");
            return i > 0 ? friendlyName.Substring(0, i) : friendlyName;
        }

        void SwitchToSlot(int slot)
        {
            string id = _cfg.GetSlotDevice(slot);
            string boundName = _cfg.GetSlotName(slot);
            List<AudioDevice> devices = Audio.GetActiveDevices();

            AudioDevice device = null;
            if (!string.IsNullOrEmpty(id))
                device = devices.Find(delegate(AudioDevice d) { return d.Id == id; });

            if (device == null && !string.IsNullOrEmpty(boundName))
            {
                // 绑定的 ID 已失效（USB 设备重新插拔后会生成新端点 ID）：按名称重新匹配并自动改绑
                string boundBase = BaseName(boundName);
                device = devices.Find(delegate(AudioDevice d) { return d.Name == boundName; });
                if (device == null)
                    device = devices.Find(delegate(AudioDevice d)
                    {
                        return string.Equals(BaseName(d.Name), boundBase, StringComparison.OrdinalIgnoreCase);
                    });
                if (device == null)
                    device = devices.Find(delegate(AudioDevice d)
                    {
                        string db = BaseName(d.Name);
                        return db.Length > 0 && (boundBase.IndexOf(db, StringComparison.OrdinalIgnoreCase) >= 0
                            || db.IndexOf(boundBase, StringComparison.OrdinalIgnoreCase) >= 0);
                    });

                if (device != null)
                {
                    _cfg.Set("Slot" + slot + "Device", device.Id);
                    _cfg.Save();
                }
            }

            if (device == null)
            {
                string msg = string.IsNullOrEmpty(boundName)
                    ? "槽位 " + slot + " 未绑定设备，右键小条 → 设置"
                    : "槽位 " + slot + " 的设备未连接：" + boundName;
                if (!ToastForm.ShowToast(msg, _scale))
                    PlayFailCue();
                return;
            }

            if (string.IsNullOrEmpty(device.Name)) device.Name = Audio.GetDeviceName(device.Id);
            SwitchTo(device);
        }

        void CycleDevice()
        {
            List<AudioDevice> list = Audio.GetActiveDevices();
            if (list.Count == 0)
            {
                ToastForm.ShowToast("未找到播放设备", _scale);
                return;
            }

            string current = Audio.GetDefaultDeviceId();
            int index = list.FindIndex(delegate(AudioDevice d) { return d.Id == current; });
            AudioDevice next = list[(index + 1) % list.Count];
            SwitchTo(next);
        }

        public void ApplyHotkeys(bool reportErrors)
        {
            if (!IsHandleCreated) return;
            UnregisterAllHotkeys();

            var errors = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                Hotkey hk = i < 3 ? _cfg.GetSlotHotkey(i + 1) : _cfg.GetCycleHotkey();
                if (hk.IsEmpty) continue;

                int id = i + 1;
                if (!Native.RegisterHotKey(Handle, id, hk.Mods | MOD_NOREPEAT, hk.Key))
                {
                    string label = i < 3 ? ("槽位 " + (i + 1)) : "循环切换";
                    errors.AppendLine(label + "：" + hk.Format() + " 注册失败（可能被其他程序占用）");
                }
            }

            if (reportErrors && errors.Length > 0)
                MessageBox.Show(this, errors.ToString(), "快捷键注册失败", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void UnregisterAllHotkeys()
        {
            for (int id = 1; id <= 4; id++)
                Native.UnregisterHotKey(Handle, id);
        }

        protected override void WndProc(ref Message m)
        {
            // explorer 重启会广播 TaskbarCreated：托盘图标全部失效，需要重新注册
            if (_taskbarCreatedMsg != 0 && m.Msg == (int)_taskbarCreatedMsg)
            {
                ReShowTray(false);
            }

            if (m.Msg == WM_HOTKEY)
            {
                int id = m.WParam.ToInt32();
                if (id >= 1 && id <= 3) SwitchToSlot(id);
                else if (id == 4) CycleDevice();
                return;
            }
            base.WndProc(ref m);
        }

        void ToggleWidget()
        {
            if (Visible) Hide();
            else ShowWidget();
        }

        void ShowWidget()
        {
            Show();
            TopMost = true;
            if (_edge != 0 && _hidden) AnimateTo(_flushLocation, false);
            Invalidate();
        }

        void ExitApp()
        {
            _exiting = true;
            _poll.Stop();
            foreach (IGameMateModule module in _modules)
            {
                try { module.Stop(); } catch { }
            }
            UnregisterAllHotkeys();
            ToastForm.Shutdown();
            _tray.Visible = false;
            _tray.Dispose();
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            SavePosition();
            UnregisterAllHotkeys();
            base.OnFormClosing(e);
        }
    }
}
