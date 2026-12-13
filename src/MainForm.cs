using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MaxsunRgb
{
    // ---------------------------------------------------------------------
    // 主窗体
    // ---------------------------------------------------------------------
    public sealed class MainForm : Form
    {
        readonly LedController _ctl = new LedController();
        readonly CheckedListBox _channels = new CheckedListBox();
        readonly Panel _swatch = new Panel();
        readonly TrackBar _brightness = new TrackBar();
        readonly ComboBox _mode = new ComboBox();
        readonly ComboBox _order = new ComboBox();
        readonly TextBox _log = new TextBox();
        readonly Label _lblDev = new Label();
        readonly Button _btnConnect = new Button();
        readonly Button _btnApply = new Button();
        readonly Button _btnOff = new Button();
        readonly Button _btnScan = new Button();
        readonly Button _btnAutoStart = new Button();
        readonly System.Windows.Forms.Timer _timer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer _debounce = new System.Windows.Forms.Timer();
        NotifyIcon _tray;
        bool _reallyExit;
        bool _loading = true;
        bool _startHidden;
        Color _color = Color.Red;
        int _hue;

        public MainForm(bool startHidden)
        {
            _startHidden = startHidden;
            Text = "铭瑄主板灯控 (MS-ARGB / ENE 0x7750)";
            Size = new Size(560, 580);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;

            _ctl.Log = AppendLog;

            _lblDev.Text = "设备: 未连接";
            _lblDev.SetBounds(12, 10, 380, 20);
            _btnConnect.Text = "连接设备";
            _btnConnect.SetBounds(400, 6, 130, 28);
            _btnConnect.Click += delegate
            {
                if (_ctl.Connected) { _ctl.Disconnect(); _lblDev.Text = "设备: 已断开"; return; }
                if (_ctl.Connect()) { _lblDev.Text = "设备: 已连接"; _ctl.DumpRegisters(); RequestApply(); }
                else _lblDev.Text = "设备: 未连接 (需要以管理员运行)";
            };

            var lblCh = new Label { Text = "通道（可勾选多个）", Left = 12, Top = 44, Width = 200 };
            _channels.SetBounds(12, 64, 200, 86);
            _channels.CheckOnClick = true;
            foreach (var c in LedChannel.All) _channels.Items.Add(c.Name, false);
            _channels.ItemCheck += delegate { if (!_loading) BeginInvoke((Action)RequestApply); };

            var lblColor = new Label { Text = "颜色", Left = 230, Top = 44, Width = 60 };
            _swatch.SetBounds(230, 64, 60, 26);
            _swatch.BackColor = _color;
            _swatch.BorderStyle = BorderStyle.FixedSingle;
            _swatch.Cursor = Cursors.Hand;
            _swatch.Click += delegate
            {
                using (var dlg = new ColorDialog { Color = _color, FullOpen = true })
                    if (dlg.ShowDialog() == DialogResult.OK) { _color = dlg.Color; _swatch.BackColor = _color; RequestApply(); }
            };

            var lblB = new Label { Text = "亮度 %", Left = 300, Top = 44, Width = 60 };
            _brightness.SetBounds(300, 64, 120, 30);
            _brightness.Minimum = 0; _brightness.Maximum = 100; _brightness.Value = 100; _brightness.TickFrequency = 10;
            _brightness.ValueChanged += delegate { if (!_loading) RequestApply(); };

            var lblM = new Label { Text = "模式", Left = 430, Top = 44, Width = 60 };
            _mode.SetBounds(430, 64, 110, 24);
            _mode.DropDownStyle = ComboBoxStyle.DropDownList;
            _mode.Items.AddRange(new object[] { "静态", "呼吸", "彩虹", "关闭" });
            _mode.SelectedIndex = 0;
            _mode.SelectedIndexChanged += delegate { if (!_loading) RequestApply(); };

            var lblO = new Label { Text = "色序", Left = 230, Top = 100, Width = 56 };
            _order.SetBounds(288, 98, 90, 24);
            _order.DropDownStyle = ComboBoxStyle.DropDownList;
            _order.Items.AddRange(new object[] { "RGB", "GRB", "RBG", "BGR", "GBR", "BRG" });
            _order.SelectedIndex = 2; // RBG：本机实测绿/蓝互换
            _order.SelectedIndexChanged += delegate
            {
                if (_loading) return;
                LedController.ColorOrder = _order.SelectedItem as string;
                AppendLog("色序: " + LedController.ColorOrder);
                RequestApply();
            };
            var lblOTip = new Label { Text = "颜色不对就换一个色序", Left = 384, Top = 102, Width = 160, Height = 20, ForeColor = Color.Gray };

            _btnApply.Text = "立即应用";
            _btnApply.SetBounds(12, 158, 90, 30);
            _btnApply.Click += delegate { ApplyNow(); };

            _btnOff.Text = "关闭灯光";
            _btnOff.SetBounds(108, 158, 90, 30);
            _btnOff.Click += delegate
            {
                _mode.SelectedIndex = 3; // 触发实时关闭
                var list = SelectedChannels();
                if (_ctl.Connected) foreach (var ch in list) _ctl.TurnOff(ch);
                AppendLog("已关闭: " + (list.Count == 0 ? "(未勾选)" : string.Join(" + ", NamesOf(list))));
                SaveSettings();
            };

            _btnScan.Text = "扫描通道(逐个点亮)";
            _btnScan.SetBounds(204, 158, 150, 30);
            _btnScan.Click += delegate { ScanChannels(); };

            var btnClear = new Button { Text = "清空日志" };
            btnClear.SetBounds(360, 158, 90, 30);
            btnClear.Click += delegate { _log.Clear(); };

            _btnAutoStart.SetBounds(456, 158, 74, 30);
            _btnAutoStart.Click += delegate { ToggleAutoStart(); };

            _log.SetBounds(12, 196, 528, 320);
            _log.Multiline = true; _log.ScrollBars = ScrollBars.Vertical; _log.ReadOnly = true;
            _log.Font = new Font(FontFamily.GenericMonospace, 8.5f);
            _log.BackColor = Color.White;

            Controls.AddRange(new Control[] { _lblDev, _btnConnect, lblCh, _channels, lblColor, _swatch,
                lblB, _brightness, lblM, _mode, lblO, _order, lblOTip, _btnApply, _btnOff, _btnScan, btnClear, _btnAutoStart, _log });

            _timer.Interval = 50;
            _timer.Tick += delegate { Tick(); };
            _debounce.Interval = 120;
            _debounce.Tick += delegate { _debounce.Stop(); ApplyNow(); };

            SetupTray();
            Load += delegate { OnLoaded(); };
            FormClosing += OnClosingForm;
        }

        // ---------------- 托盘 ----------------
        void SetupTray()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("显示主界面", null, delegate { ShowFromTray(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出", null, delegate { _reallyExit = true; Close(); });
            _tray = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "铭瑄主板灯控",
                Visible = true,
                ContextMenuStrip = menu
            };
            _tray.DoubleClick += delegate { ShowFromTray(); };
        }

        void HideToTray(bool tip)
        {
            Hide();
            ShowInTaskbar = false;
            if (tip && _tray != null)
                _tray.ShowBalloonTip(1500, "铭瑄主板灯控", "已最小化到托盘，双击图标可恢复。", ToolTipIcon.Info);
        }

        void ShowFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        void OnClosingForm(object sender, FormClosingEventArgs e)
        {
            if (!_reallyExit)
            {
                e.Cancel = true;
                HideToTray(true);
                return;
            }
            StopTimer();
            if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
            SaveSettings();
            _ctl.Dispose();
        }

        // ---------------- 启动 ----------------
        void OnLoaded()
        {
            LoadSettings();
            LedController.ColorOrder = (_order.SelectedItem as string) ?? LedController.ColorOrder;
            _loading = false;
            UpdateAutoStartButton();
            if (_startHidden) HideToTray(false);
            AutoConnect();
        }

        void AutoConnect()
        {
            AppendLog("自动连接设备...");
            if (_ctl.Connect())
            {
                _lblDev.Text = "设备: 已连接";
                ApplyNow();
            }
            else
            {
                _lblDev.Text = "设备: 未连接 (需要以管理员运行)";
            }
        }

        // ---------------- 设置持久化 ----------------
        static string SettingsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MaxsunRgb"); }
        }
        static string SettingsFile { get { return Path.Combine(SettingsDir, "settings.ini"); } }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsFile)) return;
                foreach (var line in File.ReadAllLines(SettingsFile))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "Color":
                            try { _color = ColorTranslator.FromHtml("#" + v.TrimStart('#')); } catch { }
                            _swatch.BackColor = _color;
                            break;
                        case "Brightness":
                            int b; if (int.TryParse(v, out b)) _brightness.Value = Math.Max(0, Math.Min(100, b));
                            break;
                        case "Mode":
                            int mi = _mode.Items.IndexOf(v);
                            if (mi >= 0) _mode.SelectedIndex = mi;
                            break;
                        case "ColorOrder":
                            int oi = _order.Items.IndexOf(v);
                            if (oi >= 0) _order.SelectedIndex = oi;
                            break;
                        case "Channels":
                            for (int i = 0; i < _channels.Items.Count; i++) _channels.SetItemChecked(i, false);
                            if (v.Length > 0)
                                foreach (var s in v.Split(','))
                                {
                                    int ci; if (int.TryParse(s.Trim(), out ci) && ci >= 0 && ci < _channels.Items.Count)
                                        _channels.SetItemChecked(ci, true);
                                }
                            break;
                    }
                }
                AppendLog("已载入上次设置: " + _color.Name + " 亮度" + _brightness.Value + "% 模式=" + _mode.SelectedItem);
            }
            catch { }
        }

        void SaveSettings()
        {
            try
            {
                if (!Directory.Exists(SettingsDir)) Directory.CreateDirectory(SettingsDir);
                var sb = new StringBuilder();
                sb.AppendLine("Color=" + _color.R.ToString("X2") + _color.G.ToString("X2") + _color.B.ToString("X2"));
                sb.AppendLine("Brightness=" + _brightness.Value);
                sb.AppendLine("Mode=" + (_mode.SelectedItem as string ?? "静态"));
                sb.AppendLine("ColorOrder=" + (_order.SelectedItem as string ?? "RBG"));
                var chs = new List<string>();
                for (int i = 0; i < _channels.Items.Count; i++) if (_channels.GetItemChecked(i)) chs.Add(i.ToString());
                sb.AppendLine("Channels=" + string.Join(",", chs.ToArray()));
                File.WriteAllText(SettingsFile, sb.ToString());
            }
            catch { }
        }

        // ---------------- 开机自启（计划任务，免 UAC 弹窗） ----------------
        const string TaskName = "MaxsunRgbAutostart";

        static string RunCapture(string exe, string args, out int code)
        {
            code = -1;
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    string so = p.StandardOutput.ReadToEnd();
                    string se = p.StandardError.ReadToEnd();
                    p.WaitForExit(20000);
                    code = p.HasExited ? p.ExitCode : -1;
                    return (so + " " + se).Trim();
                }
            }
            catch (Exception ex) { return ex.Message; }
        }

        static bool TaskExists()
        {
            int rc;
            RunCapture("schtasks.exe", "/query /tn \"" + TaskName + "\"", out rc);
            return rc == 0;
        }

        void UpdateAutoStartButton()
        {
            _btnAutoStart.Text = TaskExists() ? "自启:开" : "自启:关";
        }

        void ToggleAutoStart()
        {
            if (TaskExists())
            {
                int rc;
                RunCapture("schtasks.exe", "/delete /tn \"" + TaskName + "\" /f", out rc);
                AppendLog(rc == 0 ? "已关闭开机自启" : "关闭自启失败, 返回 " + rc);
                UpdateAutoStartButton();
                return;
            }

            string exe = Application.ExecutablePath;

            // 关键修复：/tr 的值整体加引号，内部可执行文件路径的引号要转义成 \"，
            // 否则 "--tray" 会被 schtasks 当成独立参数而报 E_FAIL(0x80004005)。
            string trVal = "\\\"" + exe + "\\\" --tray";
            int code;
            string out1 = RunCapture("schtasks.exe",
                "/create /tn \"" + TaskName + "\" /tr \"" + trVal + "\" /sc onlogon /rl highest /f",
                out code);

            if (code != 0)
            {
                // 回退：用 PowerShell 注册计划任务（对引号/路径更宽容）
                string psCmd =
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" +
                    "$a=New-ScheduledTaskAction -Execute '" + exe.Replace("'", "''") + "' -Argument '--tray';" +
                    "$t=New-ScheduledTaskTrigger -AtLogOn;" +
                    "Register-ScheduledTask -TaskName '" + TaskName + "' -Action $a -Trigger $t -RunLevel Highest -Force | Out-Null";
                string out2 = RunCapture("powershell.exe", psCmd, out code);
                if (code != 0)
                    AppendLog("设置开机自启失败(" + code + "): " + (out1 + " | " + out2).Trim());
            }

            if (code == 0)
                AppendLog("已设置开机自启（登录后静默启动到托盘，无需 UAC）");

            UpdateAutoStartButton();
        }

        // ---------------- 交互 ----------------
        List<LedChannel> SelectedChannels()
        {
            var list = new List<LedChannel>();
            for (int i = 0; i < _channels.Items.Count && i < LedChannel.All.Length; i++)
                if (_channels.GetItemChecked(i)) list.Add(LedChannel.All[i]);
            return list;
        }

        static List<string> NamesOf(List<LedChannel> l)
        {
            var n = new List<string>();
            foreach (var c in l) n.Add(c.Name);
            return n;
        }

        void AppendLog(string s)
        {
            if (InvokeRequired) { try { BeginInvoke((Action)(() => AppendLog(s))); } catch { } return; }
            _log.AppendText(DateTime.Now.ToString("HH:mm:ss ") + s + Environment.NewLine);
        }

        void RequestApply()
        {
            if (!_ctl.Connected) return;
            _debounce.Stop();
            _debounce.Start();
        }

        void ApplyNow()
        {
            var list = SelectedChannels();
            if (list.Count == 0) { AppendLog("请至少勾选一个通道"); return; }
            if (!_ctl.Connected) { AppendLog("未连接设备，请先点“连接设备”"); return; }

            StopTimer();
            LedController.ColorOrder = (_order.SelectedItem as string) ?? LedController.ColorOrder;
            string m = _mode.SelectedItem as string ?? "静态";
            if (m == "关闭") { foreach (var ch in list) _ctl.TurnOff(ch); AppendLog("关闭 " + string.Join(" + ", NamesOf(list))); SaveSettings(); return; }
            if (m == "静态")
            {
                bool ok = true;
                foreach (var ch in list) ok &= _ctl.ApplySolid(ch, _color, _brightness.Value);
                AppendLog((ok ? "已应用 " : "部分失败 ") + string.Join(" + ", NamesOf(list)) + " " + _color.Name + " 亮度" + _brightness.Value + "%");
                SaveSettings();
            }
            else
            {
                _hue = 0;
                _timer.Tag = m;
                _timer.Start();
                SaveSettings();
                AppendLog("动态效果: " + m + " @ " + string.Join(" + ", NamesOf(list)));
            }
        }

        void StopTimer() { _timer.Stop(); }

        void Tick()
        {
            var list = SelectedChannels();
            if (list.Count == 0 || !_ctl.Connected) { StopTimer(); return; }
            string m = _timer.Tag as string ?? "静态";
            int b = _brightness.Value;

            if (m == "呼吸")
            {
                double t = DateTime.Now.TimeOfDay.TotalSeconds;
                int bb = (int)((0.5 - 0.5 * Math.Cos(t * 2.0)) * b);
                foreach (var ch in list) _ctl.ApplySolid(ch, _color, bb);
            }
            else if (m == "彩虹")
            {
                _hue = (_hue + 6) % 360;
                foreach (var ch in list)
                {
                    var data = new byte[ch.LedCount * 3];
                    for (int i = 0; i < ch.LedCount; i++)
                    {
                        var c = HsvToRgb((_hue + i * 360 / Math.Max(1, ch.LedCount)) % 360, 1.0, 1.0 * b / 100.0);
                        data[i * 3] = c.R; data[i * 3 + 1] = c.G; data[i * 3 + 2] = c.B;
                    }
                    _ctl.ApplyFrame(ch, data, 0);
                }
            }
        }

        void ScanChannels()
        {
            if (!_ctl.Connected) { AppendLog("未连接设备"); return; }
            StopTimer();
            var th = new Thread(() =>
            {
                foreach (var ch in LedChannel.All)
                {
                    AppendLog("点亮: " + ch.Name + " (红 3 秒)");
                    _ctl.ApplySolid(ch, Color.Red, 100);
                    Thread.Sleep(3000);
                    _ctl.TurnOff(ch);
                    Thread.Sleep(300);
                }
                AppendLog("扫描结束。哪一个通道让你的灯亮了？");
            });
            th.IsBackground = true;
            th.Start();
        }

        static Color HsvToRgb(double h, double s, double v)
        {
            int i = (int)(h / 60) % 6;
            double f = h / 60 - Math.Floor(h / 60);
            double p = v * (1 - s), q = v * (1 - f * s), t = v * (1 - (1 - f) * s);
            double r = 0, g = 0, b = 0;
            switch (i)
            {
                case 0: r = v; g = t; b = p; break;
                case 1: r = q; g = v; b = p; break;
                case 2: r = p; g = v; b = t; break;
                case 3: r = p; g = q; b = v; break;
                case 4: r = t; g = p; b = v; break;
                default: r = v; g = p; b = q; break;
            }
            return Color.FromArgb((int)(r * 255), (int)(g * 255), (int)(b * 255));
        }
    }
}
