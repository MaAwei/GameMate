using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GameMate
{
    class SettingsForm : Form
    {
        readonly Config _cfg;
        readonly WidgetForm _widget;
        readonly float _s;
        readonly Font _font;
        readonly Font _boldFont;
        readonly Font _smallFont;
        readonly Font _monoFont;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x00000080;   // WS_EX_TOOLWINDOW：不出现在 Alt+Tab 后台任务列表
                return cp;
            }
        }

        readonly ComboBox[] _combos = new ComboBox[3];
        readonly List<string>[] _comboIds = new List<string>[3];
        readonly List<string>[] _comboNames = new List<string>[3];
        readonly TextBox[] _boxes = new TextBox[4];
        readonly uint[] _mods = new uint[4];
        readonly uint[] _keys = new uint[4];
        readonly string[] _labels = new string[] { "槽位 1", "槽位 2", "槽位 3", "循环切换" };

        TextBox _capture;
        int _captureIndex = -1;
        CheckBox _chkAuto;
        CheckBox _chkToast;
        CheckBox _chkEdge;
        ComboBox _opacityCombo;
        List<AudioDevice> _devices;

        public SettingsForm(Config cfg, WidgetForm widget)
        {
            _cfg = cfg;
            _widget = widget;

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                _s = Math.Max(1f, g.DpiX / 96f);

            _font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
            _boldFont = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
            _smallFont = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Regular, GraphicsUnit.Point);
            _monoFont = new Font("Consolas", 9.25F, FontStyle.Regular, GraphicsUnit.Point);

            Text = "GameMate 设置";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(P(560), P(498));
            BackColor = Ui.Bg;
            ForeColor = Ui.TextColor;
            Font = _font;
            AutoScaleMode = AutoScaleMode.None;
            KeyPreview = true;

            _devices = Audio.GetActiveDevices();

            Label title = new Label();
            title.Text = "快捷键";
            title.Font = _boldFont;
            title.ForeColor = Ui.TextColor;
            title.AutoSize = true;
            title.Location = new Point(P(24), P(16));
            Controls.Add(title);

            for (int i = 0; i < 4; i++)
            {
                int y = P(48 + i * 42);

                var label = new Label();
                label.Text = _labels[i];
                label.Font = _font;
                label.ForeColor = Ui.TextColor;
                label.AutoSize = true;
                label.Location = new Point(P(24), y + P(5));
                Controls.Add(label);

                if (i < 3)
                {
                    _combos[i] = new ComboBox();
                    _combos[i].DropDownStyle = ComboBoxStyle.DropDownList;
                    _combos[i].FlatStyle = FlatStyle.Flat;
                    _combos[i].BackColor = Ui.Panel;
                    _combos[i].ForeColor = Ui.TextColor;
                    _combos[i].Font = _font;
                    _combos[i].IntegralHeight = false;
                    _combos[i].Width = P(252);
                    _combos[i].Location = new Point(P(96), y);
                    Controls.Add(_combos[i]);
                }
                else
                {
                    var note = new Label();
                    note.Text = "在所有播放设备之间依次切换";
                    note.Font = _smallFont;
                    note.ForeColor = Ui.SubText;
                    note.AutoSize = true;
                    note.Location = new Point(P(96), y + P(6));
                    Controls.Add(note);
                }

                TextBox box = new TextBox();
                box.ReadOnly = true;
                box.ShortcutsEnabled = false;
                box.TextAlign = HorizontalAlignment.Center;
                box.BorderStyle = BorderStyle.FixedSingle;
                box.BackColor = Ui.Panel;
                box.ForeColor = Ui.TextColor;
                box.Font = _monoFont;
                box.Width = P(178);
                box.Location = new Point(P(356), y);
                box.Cursor = Cursors.Hand;
                Controls.Add(box);

                int index = i;
                TextBox capturedBox = box;
                box.MouseDown += delegate { BeginCapture(index, capturedBox); };
                box.Enter += delegate { BeginCapture(index, capturedBox); };
                box.Leave += delegate
                {
                    if (_capture == capturedBox) EndCapture();
                };
                _boxes[i] = box;
            }

            var divider = new Panel();
            divider.BackColor = Ui.Border;
            divider.Location = new Point(P(24), P(218));
            divider.Size = new Size(P(512), 1);
            Controls.Add(divider);

            Label general = new Label();
            general.Text = "常规";
            general.Font = _boldFont;
            general.ForeColor = Ui.TextColor;
            general.AutoSize = true;
            general.Location = new Point(P(24), P(232));
            Controls.Add(general);

            _chkAuto = new CheckBox();
            _chkAuto.Text = "开机自动运行";
            _chkAuto.Font = _font;
            _chkAuto.ForeColor = Ui.TextColor;
            _chkAuto.AutoSize = true;
            _chkAuto.FlatStyle = FlatStyle.Flat;
            _chkAuto.Location = new Point(P(26), P(264));
            Controls.Add(_chkAuto);

            _chkToast = new CheckBox();
            _chkToast.Text = "切换设备时在屏幕下方显示提示";
            _chkToast.Font = _font;
            _chkToast.ForeColor = Ui.TextColor;
            _chkToast.AutoSize = true;
            _chkToast.FlatStyle = FlatStyle.Flat;
            _chkToast.Location = new Point(P(26), P(294));
            Controls.Add(_chkToast);

            _chkEdge = new CheckBox();
            _chkEdge.Text = "贴到屏幕边缘时自动隐藏";
            _chkEdge.Font = _font;
            _chkEdge.ForeColor = Ui.TextColor;
            _chkEdge.AutoSize = true;
            _chkEdge.FlatStyle = FlatStyle.Flat;
            _chkEdge.Location = new Point(P(26), P(324));
            Controls.Add(_chkEdge);

            var opacityLabel = new Label();
            opacityLabel.Text = "控件不透明度";
            opacityLabel.Font = _font;
            opacityLabel.ForeColor = Ui.TextColor;
            opacityLabel.AutoSize = true;
            opacityLabel.Location = new Point(P(26), P(359));
            Controls.Add(opacityLabel);

            _opacityCombo = new ComboBox();
            _opacityCombo.DropDownStyle = ComboBoxStyle.DropDownList;
            _opacityCombo.FlatStyle = FlatStyle.Flat;
            _opacityCombo.BackColor = Ui.Panel;
            _opacityCombo.ForeColor = Ui.TextColor;
            _opacityCombo.Font = _font;
            _opacityCombo.IntegralHeight = false;
            _opacityCombo.Width = P(100);
            _opacityCombo.Location = new Point(P(120), P(354));
            Controls.Add(_opacityCombo);

            var hint = new Label();
            hint.Text = "提示：点一下右侧输入框，然后按下想用的组合键；Backspace 清除，Esc 取消。"
                      + "至少需要一个 Ctrl / Alt / Shift / Win 修饰键（F1–F12 可单独使用）。";
            hint.Font = _smallFont;
            hint.ForeColor = Ui.SubText;
            hint.Location = new Point(P(24), P(394));
            hint.Size = new Size(P(512), P(40));
            Controls.Add(hint);

            Button reset = MakeButton("恢复默认", false);
            reset.Location = new Point(P(24), P(444));
            reset.Size = new Size(P(96), P(30));
            reset.Click += delegate { ResetDefaults(); };
            Controls.Add(reset);

            Button cancel = MakeButton("取消", false);
            cancel.Location = new Point(P(356), P(444));
            cancel.Size = new Size(P(88), P(30));
            cancel.Click += delegate { Close(); };
            Controls.Add(cancel);

            Button save = MakeButton("保存", true);
            save.Location = new Point(P(452), P(444));
            save.Size = new Size(P(88), P(30));
            save.Click += delegate { SaveAndClose(); };
            Controls.Add(save);

            LoadValues();
        }

        int P(int value)
        {
            return (int)Math.Round(value * _s);
        }

        Button MakeButton(string text, bool primary)
        {
            var button = new Button();
            button.Text = text;
            button.Font = _font;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = primary ? Ui.Accent : Ui.Border;
            button.BackColor = primary ? Ui.Accent : Ui.Panel;
            button.ForeColor = primary ? Color.FromArgb(14, 16, 20) : Ui.TextColor;
            button.Cursor = Cursors.Hand;
            button.UseVisualStyleBackColor = false;
            return button;
        }

        void LoadValues()
        {
            for (int i = 0; i < 3; i++)
            {
                _comboIds[i] = new List<string>();
                _comboNames[i] = new List<string>();

                string currentId = _cfg.GetSlotDevice(i + 1);
                string currentName = _cfg.GetSlotName(i + 1);

                _combos[i].Items.Clear();
                _combos[i].Items.Add("（未绑定）");
                _comboIds[i].Add("");
                _comboNames[i].Add("");

                int selected = 0;
                foreach (AudioDevice device in _devices)
                {
                    _combos[i].Items.Add(device.Name);
                    _comboIds[i].Add(device.Id);
                    _comboNames[i].Add(device.Name);
                    if (device.Id == currentId)
                        selected = _combos[i].Items.Count - 1;
                }

                if (!string.IsNullOrEmpty(currentId) && selected == 0)
                {
                    string display = string.IsNullOrEmpty(currentName) ? "已保存的设备" : currentName;
                    _combos[i].Items.Add(display + "（未连接）");
                    _comboIds[i].Add(currentId);
                    _comboNames[i].Add(currentName);
                    selected = _combos[i].Items.Count - 1;
                }

                _combos[i].SelectedIndex = selected;
            }

            for (int i = 0; i < 4; i++)
            {
                Hotkey hk = i < 3 ? _cfg.GetSlotHotkey(i + 1) : _cfg.GetCycleHotkey();
                _mods[i] = hk.Mods;
                _keys[i] = hk.Key;
                _boxes[i].Text = hk.IsEmpty ? "未设置" : hk.Format();
            }

            _chkAuto.Checked = _cfg.GetBool("AutoStart", true);
            _chkToast.Checked = _cfg.GetBool("ShowToast", true);
            _chkEdge.Checked = _cfg.GetBool("EdgeHide", true);

            int currentOpacity = (int)Math.Round(_cfg.GetOpacity() * 100f);
            _opacityCombo.Items.Clear();
            int selectedIndex = 0;
            int bestDiff = int.MaxValue;
            for (int i = 0; i < Config.OpacityPresets.Length; i++)
            {
                int percent = Config.OpacityPresets[i];
                _opacityCombo.Items.Add(percent + "%");
                int diff = Math.Abs(percent - currentOpacity);
                if (diff < bestDiff) { bestDiff = diff; selectedIndex = i; }
            }
            _opacityCombo.SelectedIndex = selectedIndex;
        }

        void BeginCapture(int index, TextBox box)
        {
            if (_capture != null && _capture != box)
                EndCapture();
            if (_capture == box) return;

            _capture = box;
            _captureIndex = index;
            box.BackColor = Color.FromArgb(48, 66, 84);
            box.Text = "按下组合键…";
            if (!box.Focused) box.Focus();
        }

        void EndCapture()
        {
            if (_capture == null) return;

            TextBox box = _capture;
            int index = _captureIndex;
            _capture = null;
            _captureIndex = -1;

            box.BackColor = Ui.Panel;
            var hk = new Hotkey();
            hk.Mods = _mods[index];
            hk.Key = _keys[index];
            box.Text = hk.IsEmpty ? "未设置" : hk.Format();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (_capture != null)
            {
                Keys key = keyData & Keys.KeyCode;

                if (key == Keys.Escape)
                {
                    EndCapture();
                    return true;
                }

                if (key == Keys.Back || key == Keys.Delete)
                {
                    _mods[_captureIndex] = 0;
                    _keys[_captureIndex] = 0;
                    EndCapture();
                    return true;
                }

                if (Hotkey.IsModifierKey(key))
                    return true;

                uint mods = 0;
                if ((keyData & Keys.Control) != 0) mods |= 2;
                if ((keyData & Keys.Alt) != 0) mods |= 1;
                if ((keyData & Keys.Shift) != 0) mods |= 4;
                if (IsWinDown()) mods |= 8;

                if (mods == 0 && (key < Keys.F1 || key > Keys.F24))
                    return true;

                _mods[_captureIndex] = mods;
                _keys[_captureIndex] = (uint)key;
                EndCapture();
                return true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        static bool IsWinDown()
        {
            return (Native.GetAsyncKeyState(0x5B) & 0x8000) != 0
                || (Native.GetAsyncKeyState(0x5C) & 0x8000) != 0;
        }

        void ResetDefaults()
        {
            if (_capture != null) EndCapture();

            var defaults = new Hotkey[4];
            defaults[0] = Hotkey.Parse("3|49");
            defaults[1] = Hotkey.Parse("3|50");
            defaults[2] = Hotkey.Parse("3|51");
            defaults[3] = Hotkey.Parse("3|83");

            for (int i = 0; i < 4; i++)
            {
                _mods[i] = defaults[i].Mods;
                _keys[i] = defaults[i].Key;
                _boxes[i].Text = defaults[i].Format();
            }
        }

        void SaveAndClose()
        {
            if (_capture != null) EndCapture();

            for (int i = 0; i < 4; i++)
            {
                if (_keys[i] == 0) continue;
                for (int j = i + 1; j < 4; j++)
                {
                    if (_keys[j] == 0) continue;
                    if (_keys[i] == _keys[j] && _mods[i] == _mods[j])
                    {
                        var hk = new Hotkey();
                        hk.Mods = _mods[i];
                        hk.Key = _keys[i];
                        MessageBox.Show(this,
                            "“" + hk.Format() + "”被分配给了多个动作，请修改后再保存。",
                            "快捷键重复", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
            }

            bool previousAutoStart = _cfg.GetBool("AutoStart", true);
            bool autoStartChanged = _chkAuto.Checked != previousAutoStart;
            string error;
            if (autoStartChanged && !Startup.Set(_chkAuto.Checked, out error))
            {
                MessageBox.Show(this, error, "开机自启", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            for (int i = 0; i < 3; i++)
            {
                string id = "";
                string name = "";
                int selected = _combos[i].SelectedIndex;
                if (selected > 0 && selected < _comboIds[i].Count)
                {
                    id = _comboIds[i][selected];
                    name = _comboNames[i][selected];
                }
                _cfg.Set("Slot" + (i + 1) + "Device", id);
                _cfg.Set("Slot" + (i + 1) + "Name", name);
            }

            for (int i = 0; i < 4; i++)
            {
                var hk = new Hotkey();
                hk.Mods = _mods[i];
                hk.Key = _keys[i];
                if (i < 3) _cfg.Set("Slot" + (i + 1) + "Hotkey", hk.ToString());
                else _cfg.Set("CycleHotkey", hk.ToString());
            }

            _cfg.Set("AutoStart", _chkAuto.Checked ? "1" : "0");
            _cfg.Set("ShowToast", _chkToast.Checked ? "1" : "0");
            _cfg.Set("EdgeHide", _chkEdge.Checked ? "1" : "0");

            int opacityIndex = _opacityCombo.SelectedIndex;
            if (opacityIndex >= 0 && opacityIndex < Config.OpacityPresets.Length)
                _cfg.SetOpacity(Config.OpacityPresets[opacityIndex] / 100f);

            if (!_cfg.Save(out error))
            {
                _cfg.Load();
                string rollbackError;
                if (autoStartChanged && !Startup.Set(previousAutoStart, out rollbackError))
                    error += Environment.NewLine + "恢复开机自启设置时出错。" + rollbackError;
                MessageBox.Show(this, error, "保存设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _widget.ApplyConfig();

            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_capture != null) EndCapture();
            base.OnFormClosing(e);
        }
    }
}
