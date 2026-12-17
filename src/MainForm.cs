using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace MaxsunRgb
{
    /// <summary>
    /// v1.1 control surface. Every widget edits one settings snapshot; a
    /// single runtime worker serialises all hardware I/O. No button or paint
    /// handler talks to the controller directly.
    /// </summary>
    public sealed class MainForm : Form
    {
        private readonly bool _startHidden;
        private readonly bool _previewMode;
        private readonly string _settingsPath;
        private readonly LightingSettings _settings;
        private readonly ChannelCard[] _cards = new ChannelCard[LedChannel.All.Length];
        private readonly BrandHeader _brand = new BrandHeader();
        private readonly ColorPreviewCard _preview = new ColorPreviewCard();
        private readonly StatusPill _status = new StatusPill();
        private readonly GradientButton _btnConnect = new GradientButton("连接灯光", ButtonKind.Secondary, Theme.Background);
        private readonly ModeTabs _tabs = new ModeTabs();
        private readonly GlowSlider _slider = new GlowSlider();
        private readonly Label _lblBrightnessValue = new Label();
        private readonly CardPanel _controlsCard = new CardPanel();
        private readonly CardPanel _logCard = new CardPanel();
        private readonly InsetPanel _logWell = new InsetPanel();
        private readonly TextBox _logBox = new TextBox();
        private readonly Label _lblLogTitle = new Label();
        private readonly GradientButton _btnApply = new GradientButton("立即重新应用", ButtonKind.Primary, Theme.Surface);
        private readonly GradientButton _btnScan = new GradientButton("识别通道 · 逐路亮灯", ButtonKind.Secondary, Theme.Background);
        private readonly GradientButton _btnCalibrate = new GradientButton("逐路校色", ButtonKind.Primary, Theme.Background);
        private readonly GradientButton _btnAutostart = new GradientButton("开机自启 · 关", ButtonKind.Secondary, Theme.Background);
        private readonly GradientButton _btnClear = new GradientButton("清空", ButtonKind.Ghost, Theme.Surface);
        private readonly Label _lblChannelsTitle = new Label();
        private readonly Label _lblChannelsHint = new Label();
        private readonly Label _lblPreviewCaption = new Label();
        private readonly Label _lblControlHint = new Label();
        private readonly System.Windows.Forms.Timer _debounce = new System.Windows.Forms.Timer();
        private readonly System.Windows.Forms.Timer _scanTimer = new System.Windows.Forms.Timer();
        private readonly ToolTip _tips = new ToolTip();
        private LightingRuntime _runtime;
        private NotifyIcon _tray;
        private ContextMenuStrip _trayMenu;
        private Icon _trayIcon;
        private bool _ownsTrayIcon;
        private bool _reallyExit;
        private bool _trayHintShown;
        private bool _autostartBusy;
        private bool _loading = true;
        private bool _scanning;
        private int _scanIndex = -1;
        private long _revision;

        public MainForm(bool startHidden, bool previewMode, string settingsPath)
        {
            _startHidden = startHidden;
            _previewMode = previewMode;
            _settingsPath = String.IsNullOrEmpty(settingsPath) ? LightingSettings.DefaultPath : settingsPath;
            _settings = LightingSettings.Load(_settingsPath);

            BuildInterface();
            LoadSettingsIntoUi();
            WireEvents();
            _loading = false;
            UpdatePreview();

            if (!_previewMode)
            {
                try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
                catch { }
                InitializeTray();
            }
            else
            {
                _status.SetStatus(true, "界面预览");
                _btnConnect.Text = "退出预览";
                AppendLog("界面预览模式 · 未访问控制器，也不会写入真实灯光。");
                AppendLog("逐通道色彩引擎就绪：4 路独立色序 / 统一渲染管线。");
            }
        }

        private static Label MakeLabel(string text, float points, FontStyle style, Color foreground, Color background)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = false;
            label.BackColor = background;
            label.ForeColor = foreground;
            label.Font = Theme.Font(points, style);
            label.UseMnemonic = false;
            return label;
        }

        private void BuildInterface()
        {
            SuspendLayout();
            Text = BuildInfo.ProductTitle;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = Theme.R(0, 0, 1060, 790).Size;
            BackColor = Theme.Background;
            ForeColor = Theme.TextPrimary;
            Font = Theme.Font(9.25f, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = true;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyPreview = true;
            Text = BuildInfo.ProductTitle + " " + BuildInfo.DisplayVersion;

            _brand.SetBounds(Theme.R(32, 22, 340, 54).X, Theme.R(32, 22, 340, 54).Y,
                Theme.R(32, 22, 340, 54).Width, Theme.R(32, 22, 340, 54).Height);
            Controls.Add(_brand);

            _status.SetBounds(Theme.R(744, 34, 154, 32).X, Theme.R(744, 34, 154, 32).Y,
                Theme.R(744, 34, 154, 32).Width, Theme.R(744, 34, 154, 32).Height);
            _status.SetStatus(false, _previewMode ? "界面预览" : "正在连接…");
            Controls.Add(_status);

            _btnConnect.SetBounds(Theme.R(910, 31, 118, 38).X, Theme.R(910, 31, 118, 38).Y,
                Theme.R(910, 31, 118, 38).Width, Theme.R(910, 31, 118, 38).Height);
            Controls.Add(_btnConnect);

            _lblChannelsTitle.Text = "灯光通道";
            _lblChannelsTitle.Font = Theme.Font(14.5f, FontStyle.Bold);
            _lblChannelsTitle.ForeColor = Theme.TextPrimary;
            _lblChannelsTitle.BackColor = Theme.Background;
            _lblChannelsTitle.AutoSize = false;
            _lblChannelsTitle.SetBounds(Theme.R(32, 104, 160, 30).X, Theme.R(32, 104, 160, 30).Y,
                Theme.R(32, 104, 160, 30).Width, Theme.R(32, 104, 160, 30).Height);
            Controls.Add(_lblChannelsTitle);

            _lblChannelsHint.Text = "逐路校色  ·  可独立开关";
            _lblChannelsHint.Font = Theme.Font(9.25f, FontStyle.Regular);
            _lblChannelsHint.ForeColor = Theme.TextMuted;
            _lblChannelsHint.BackColor = Theme.Background;
            _lblChannelsHint.AutoSize = false;
            _lblChannelsHint.TextAlign = ContentAlignment.MiddleRight;
            _lblChannelsHint.SetBounds(Theme.R(178, 108, 184, 24).X, Theme.R(178, 108, 184, 24).Y,
                Theme.R(178, 108, 184, 24).Width, Theme.R(178, 108, 184, 24).Height);
            Controls.Add(_lblChannelsHint);

            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i] = new ChannelCard(i);
                Rectangle b = Theme.R(32, 148 + i * 126, 330, 116);
                _cards[i].SetBounds(b.X, b.Y, b.Width, b.Height);
                Controls.Add(_cards[i]);
            }

            _btnScan.SetBounds(Theme.R(32, 660, 330, 42).X, Theme.R(32, 660, 330, 42).Y,
                Theme.R(32, 660, 330, 42).Width, Theme.R(32, 660, 330, 42).Height);
            Controls.Add(_btnScan);

            _btnCalibrate.SetBounds(Theme.R(32, 711, 160, 38).X, Theme.R(32, 711, 160, 38).Y,
                Theme.R(32, 711, 160, 38).Width, Theme.R(32, 711, 160, 38).Height);
            Controls.Add(_btnCalibrate);

            _btnAutostart.Font = Theme.Font(10f, FontStyle.Bold);
            _btnAutostart.SetBounds(Theme.R(202, 711, 160, 38).X, Theme.R(202, 711, 160, 38).Y,
                Theme.R(202, 711, 160, 38).Width, Theme.R(202, 711, 160, 38).Height);
            Controls.Add(_btnAutostart);

            _preview.SetBounds(Theme.R(386, 108, 642, 206).X, Theme.R(386, 108, 642, 206).Y,
                Theme.R(386, 108, 642, 206).Width, Theme.R(386, 108, 642, 206).Height);
            Controls.Add(_preview);

            _controlsCard.SetBounds(Theme.R(386, 328, 642, 250).X, Theme.R(386, 328, 642, 250).Y,
                Theme.R(386, 328, 642, 250).Width, Theme.R(386, 328, 642, 250).Height);
            Controls.Add(_controlsCard);

            Label modeTitle = MakeLabel("灯效模式", 11.25f, FontStyle.Bold, Theme.TextPrimary, Theme.Surface);
            Rectangle modeLabelBounds = Theme.R(24, 24, 140, 22);
            modeTitle.SetBounds(modeLabelBounds.X, modeLabelBounds.Y, modeLabelBounds.Width, modeLabelBounds.Height);
            _controlsCard.Controls.Add(modeTitle);

            _tabs.Font = Theme.Font(10.25f, FontStyle.Regular);
            Rectangle tabBounds = Theme.R(24, 50, 594, 40);
            _tabs.SetBounds(tabBounds.X, tabBounds.Y, tabBounds.Width, tabBounds.Height);
            _controlsCard.Controls.Add(_tabs);

            Label brightnessTitle = MakeLabel("亮度", 11.25f, FontStyle.Bold, Theme.TextPrimary, Theme.Surface);
            Rectangle brightnessBounds = Theme.R(24, 108, 120, 22);
            brightnessTitle.SetBounds(brightnessBounds.X, brightnessBounds.Y, brightnessBounds.Width, brightnessBounds.Height);
            _controlsCard.Controls.Add(brightnessTitle);

            _lblBrightnessValue.Text = "100%";
            _lblBrightnessValue.AutoSize = false;
            _lblBrightnessValue.BackColor = Theme.Surface;
            _lblBrightnessValue.ForeColor = Theme.Accent;
            _lblBrightnessValue.Font = Theme.Font(11.25f, FontStyle.Bold);
            _lblBrightnessValue.TextAlign = ContentAlignment.MiddleRight;
            Rectangle valueBounds = Theme.R(518, 108, 100, 22);
            _lblBrightnessValue.SetBounds(valueBounds.X, valueBounds.Y, valueBounds.Width, valueBounds.Height);
            _controlsCard.Controls.Add(_lblBrightnessValue);

            Rectangle sliderBounds = Theme.R(24, 132, 594, 32);
            _slider.SetBounds(sliderBounds.X, sliderBounds.Y, sliderBounds.Width, sliderBounds.Height);
            _controlsCard.Controls.Add(_slider);

            Panel divider = new Panel();
            divider.BackColor = Theme.BorderSoft;
            Rectangle dividerBounds = Theme.R(24, 181, 594, 1);
            divider.SetBounds(dividerBounds.X, dividerBounds.Y, dividerBounds.Width, dividerBounds.Height);
            _controlsCard.Controls.Add(divider);

            Rectangle applyBounds = Theme.R(24, 194, 170, 38);
            _btnApply.SetBounds(applyBounds.X, applyBounds.Y, applyBounds.Width, applyBounds.Height);
            _controlsCard.Controls.Add(_btnApply);

            _lblControlHint.Text = "调节后自动同步到灯光";
            _lblControlHint.AutoSize = false;
            _lblControlHint.BackColor = Theme.Surface;
            _lblControlHint.ForeColor = Theme.TextSecondary;
            _lblControlHint.Font = Theme.Font(9.25f, FontStyle.Regular);
            _lblControlHint.TextAlign = ContentAlignment.MiddleLeft;
            Rectangle hintBounds = Theme.R(212, 194, 380, 38);
            _lblControlHint.SetBounds(hintBounds.X, hintBounds.Y, hintBounds.Width, hintBounds.Height);
            _controlsCard.Controls.Add(_lblControlHint);

            _logCard.SetBounds(Theme.R(386, 592, 642, 170).X, Theme.R(386, 592, 642, 170).Y,
                Theme.R(386, 592, 642, 170).Width, Theme.R(386, 592, 642, 170).Height);
            Controls.Add(_logCard);

            _lblLogTitle.Text = "运行记录";
            _lblLogTitle.AutoSize = false;
            _lblLogTitle.BackColor = Theme.Surface;
            _lblLogTitle.ForeColor = Theme.TextPrimary;
            _lblLogTitle.Font = Theme.Font(11.5f, FontStyle.Bold);
            Rectangle logTitleBounds = Theme.R(24, 15, 180, 24);
            _lblLogTitle.SetBounds(logTitleBounds.X, logTitleBounds.Y, logTitleBounds.Width, logTitleBounds.Height);
            _logCard.Controls.Add(_lblLogTitle);

            _btnClear.Font = Theme.Font(9.25f, FontStyle.Bold);
            Rectangle clearBounds = Theme.R(554, 12, 64, 28);
            _btnClear.SetBounds(clearBounds.X, clearBounds.Y, clearBounds.Width, clearBounds.Height);
            _logCard.Controls.Add(_btnClear);

            _logWell.Padding = new Padding(Theme.S(12), Theme.S(8), Theme.S(8), Theme.S(8));
            Rectangle wellBounds = Theme.R(24, 46, 594, 106);
            _logWell.SetBounds(wellBounds.X, wellBounds.Y, wellBounds.Width, wellBounds.Height);
            _logBox.Dock = DockStyle.Fill;
            _logBox.Multiline = true;
            _logBox.ReadOnly = true;
            _logBox.BorderStyle = BorderStyle.None;
            _logBox.BackColor = Theme.SurfaceInset;
            _logBox.ForeColor = Color.FromArgb(186, 203, 226);
            _logBox.Font = Theme.Mono(9f);
            _logBox.WordWrap = true;
            // The native Windows scrollbar is bright and clashes with the dark panel.
            // Multiline TextBox still supports the wheel and keyboard; the log
            // follows the latest entry automatically, and this keeps the frame clean.
            _logBox.ScrollBars = ScrollBars.None;
            _logBox.TabStop = false;
            _logWell.Controls.Add(_logBox);
            _logCard.Controls.Add(_logWell);

            _debounce.Interval = 120;
            _scanTimer.Interval = 2400;
            _tips.InitialDelay = 450;
            _tips.ReshowDelay = 150;
            _tips.SetToolTip(_btnConnect, "连接或断开 MaxsunRgb 控制器；软件不会在后台重复打开设备。");
            _tips.SetToolTip(_btnApply, "立即按当前设置重发一次灯光；也可以直接按 Enter。");
            _tips.SetToolTip(_btnScan, "每次只点亮一个输出通道的白光，用来辨认灯带接在哪个接口。");
            _tips.SetToolTip(_btnCalibrate, "按实际看到的红、绿、蓝逐路匹配色序，比反复猜测更可靠。");
            _tips.SetToolTip(_btnAutostart, "登录 Windows 后自动静默启动到托盘，不弹出主窗口。");
            _tips.SetToolTip(_btnClear, "清空当前运行记录（不会清除已保存的设置）。");
            ResumeLayout(false);
        }

        private void LoadSettingsIntoUi()
        {
            for (int i = 0; i < _cards.Length; i++)
            {
                _cards[i].Checked = _settings.Selected[i];
                _cards[i].Order = _settings.Orders[i];
                _cards[i].Calibrated = _settings.Calibrated[i];
            }
            _tabs.SelectedIndex = TabForEffect(_settings.Effect);
            _slider.Value = _settings.Brightness;
            _lblBrightnessValue.Text = _settings.Brightness + "%";
        }

        private void WireEvents()
        {
            _cards_Events();
            _btnConnect.Click += OnConnectClick;
            _tabs.SelectedIndexChanged += OnModeChanged;
            _slider.ValueChanged += OnBrightnessChanged;
            _preview.PresetSelected += ApplyColor;
            _preview.CustomRequested += OnCustomColorRequested;
            _btnApply.Click += OnApplyClick;
            _btnScan.Click += OnScanClick;
            _btnCalibrate.Click += OnCalibrateClick;
            _btnAutostart.Click += OnAutostartClick;
            _btnClear.Click += delegate
            {
                _logBox.Clear();
                AppendLog("运行记录已清空。");
            };
            _debounce.Tick += delegate
            {
                _debounce.Stop();
                SaveSettings();
                PushPlan();
            };
            _scanTimer.Tick += OnScanTick;
        }

        private void _cards_Events()
        {
            for (int i = 0; i < _cards.Length; i++)
            {
                ChannelCard card = _cards[i];
                card.ChannelCheckedChanged += delegate
                {
                    if (_loading) return;
                    CancelScanIfActive(false);
                    _settings.Selected[card.ChannelIndex] = card.Checked;
                    SaveAndPublish();
                };
                card.OrderChanged += delegate
                {
                    if (_loading) return;
                    CancelScanIfActive(false);
                    int index = card.ChannelIndex;
                    if (_settings.Orders[index] == card.Order) return;
                    _settings.Orders[index] = card.Order;
                    _settings.Calibrated[index] = false;
                    card.Calibrated = false;
                    AppendLog("手动设置 " + LedChannel.Get(index).Name + " 色序为 " + card.Order + "（未逐路实测）。");
                    SaveAndPublish();
                };
            }
        }

        private static int TabForEffect(LightingEffect effect)
        {
            switch (effect)
            {
                case LightingEffect.Breathing: return 1;
                case LightingEffect.Rainbow: return 2;
                case LightingEffect.Off: return 3;
                default: return 0;
            }
        }

        private static LightingEffect EffectForTab(int tab)
        {
            switch (tab)
            {
                case 1: return LightingEffect.Breathing;
                case 2: return LightingEffect.Rainbow;
                case 3: return LightingEffect.Off;
                default: return LightingEffect.Static;
            }
        }

        private LightingEffect CurrentEffect()
        {
            return EffectForTab(_tabs.SelectedIndex);
        }

        private LightingPlan BuildPlan()
        {
            LightingPlan plan = _settings.ToPlan(++_revision);
            plan.Effect = CurrentEffect();
            return plan;
        }

        private int SelectedCount()
        {
            int count = 0;
            for (int i = 0; i < _settings.Selected.Length; i++) if (_settings.Selected[i]) count++;
            return count;
        }

        private void UpdatePreview()
        {
            LightingEffect effect = CurrentEffect();
            _preview.SetState(_settings.Color, effect, _settings.Brightness, SelectedCount());
            _lblBrightnessValue.Text = _settings.Brightness + "%";
            _lblBrightnessValue.ForeColor = effect == LightingEffect.Off ? Theme.TextMuted : Theme.Accent;
            _slider.Enabled = effect != LightingEffect.Off;
            _slider.Invalidate();
        }

        private void SaveSettings()
        {
            if (_previewMode) return;
            try { _settings.Save(_settingsPath); }
            catch (Exception ex) { AppendLog("保存设置失败：" + ex.Message); }
        }

        private void PushPlan()
        {
            if (_runtime != null && !_previewMode) _runtime.SetPlan(BuildPlan());
        }

        private void SaveAndPublish()
        {
            _debounce.Stop();
            SaveSettings();
            UpdatePreview();
            PushPlan();
        }

        private void AppendLog(string message)
        {
            if (_logBox.IsDisposed) return;
            string text = (message ?? String.Empty).Replace("\r", " ").Replace("\n", " ").Trim();
            if (text.Length > 320) text = text.Substring(0, 317) + "...";
            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "]  " + text;
            if (_logBox.TextLength == 0) _logBox.Text = line + Environment.NewLine;
            else _logBox.AppendText(line + Environment.NewLine);
            if (_logBox.Lines.Length > 320)
                _logBox.Text = String.Join(Environment.NewLine, _logBox.Lines, _logBox.Lines.Length - 240, 240) + Environment.NewLine;
            _logBox.SelectionStart = _logBox.TextLength;
            _logBox.ScrollToCaret();
        }

        private void PostToUi(Action action)
        {
            if (action == null || IsDisposed || Disposing) return;
            if (IsHandleCreated && InvokeRequired)
            {
                try { BeginInvoke(action); }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            }
            else action();
        }

        // ---------------- Runtime events ----------------
        private void RuntimeConnectionChanged(bool connected, string caption)
        {
            PostToUi(delegate
            {
                _status.SetStatus(connected, String.IsNullOrEmpty(caption) ? (connected ? "设备已连接" : "设备未连接") : caption);
                _btnConnect.Text = connected ? "断开连接" : "连接灯光";
            });
        }

        private void RuntimeLogMessage(string message)
        {
            PostToUi(delegate { AppendLog(message); });
        }

        private void UnsubscribeRuntime()
        {
            if (_runtime == null) return;
            _runtime.ConnectionChanged -= RuntimeConnectionChanged;
            _runtime.Log -= RuntimeLogMessage;
        }

        // ---------------- Control events ----------------
        private void OnConnectClick(object sender, EventArgs e)
        {
            if (_previewMode) { _reallyExit = true; Close(); return; }
            if (_runtime == null) return;
            CancelScanIfActive(false);
            if (_runtime.IsConnected)
            {
                _runtime.Disconnect();
            }
            else
            {
                _status.SetStatus(false, "正在连接…");
                _btnConnect.Text = "连接中…";
                AppendLog("正在请求连接控制器…");
                _runtime.Connect();
                PushPlan();
            }
        }

        private void OnModeChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            CancelScanIfActive(false);
            UpdatePreview();
            SaveAndPublish();
        }

        private void OnBrightnessChanged(object sender, EventArgs e)
        {
            if (_loading) return;
            CancelScanIfActive(false);
            _settings.Brightness = _slider.Value;
            UpdatePreview();
            _debounce.Stop();
            _debounce.Start();
        }

        private void OnCustomColorRequested(object sender, EventArgs e)
        {
            using (ColorDialog dialog = new ColorDialog())
            {
                dialog.AllowFullOpen = true;
                dialog.FullOpen = true;
                dialog.SolidColorOnly = true;
                dialog.Color = _settings.Color;
                if (dialog.ShowDialog(this) == DialogResult.OK) ApplyColor(dialog.Color);
            }
        }

        private void ApplyColor(Color color)
        {
            if (_loading) return;
            CancelScanIfActive(false);
            _settings.Color = color;
            if (_tabs.SelectedIndex != 0)
            {
                _loading = true;
                _tabs.SelectedIndex = 0;
                _loading = false;
            }
            UpdatePreview();
            SaveAndPublish();
        }

        private void OnApplyClick(object sender, EventArgs e)
        {
            CancelScanIfActive(false);
            _debounce.Stop();
            SaveSettings();
            UpdatePreview();
            LightingPlan plan = BuildPlan();
            if (_runtime != null && !_previewMode) _runtime.SetPlan(plan);
            AppendLog("已重新应用当前设置 · Rev " + plan.Revision + " · " + LightingSettings.EffectLabel(plan.Effect));
        }

        // ---------------- Guided channel identification ----------------
        private void OnScanClick(object sender, EventArgs e)
        {
            if (_previewMode)
            {
                AppendLog("界面预览不访问设备；请在实机模式使用通道识别。");
                return;
            }
            if (_runtime == null) return;
            if (_scanning)
            {
                CancelScanIfActive(false);
                PushPlan();
                AppendLog("已停止通道识别，已恢复当前灯光设置。");
                return;
            }
            _debounce.Stop();
            SaveSettings();
            _scanning = true;
            _scanIndex = 0;
            _btnCalibrate.Enabled = false;
            ShowScanChannel();
            _scanTimer.Start();
        }

        private void ShowScanChannel()
        {
            LedChannel channel = LedChannel.Get(_scanIndex);
            LightingPlan plan = _settings.ToPlan(++_revision);
            plan.Effect = LightingEffect.Static;
            plan.Color = Color.White;
            plan.Brightness = 100;
            for (int i = 0; i < plan.Selected.Length; i++) plan.Selected[i] = i == _scanIndex;
            plan.Orders[_scanIndex] = "RGB";
            _runtime.SetPlan(plan);
            _btnScan.Text = "停止识别 · " + channel.Name;
            AppendLog("通道识别 " + (_scanIndex + 1) + "/" + LedChannel.All.Length + " · " + channel.Name + " 单独点亮白光。");
        }

        private void OnScanTick(object sender, EventArgs e)
        {
            if (!_scanning) return;
            _scanIndex++;
            if (_scanIndex >= LedChannel.All.Length)
            {
                CancelScanIfActive(false);
                PushPlan();
                AppendLog("通道识别完成，已恢复当前灯光设置。");
                return;
            }
            ShowScanChannel();
        }

        private void CancelScanIfActive(bool restore)
        {
            if (!_scanning) return;
            _scanTimer.Stop();
            _scanning = false;
            _scanIndex = -1;
            _btnScan.Text = "识别通道 · 逐路亮灯";
            _btnCalibrate.Enabled = true;
            if (restore) PushPlan();
        }

        // ---------------- Guided per-lane colour calibration ----------------
        private void OnCalibrateClick(object sender, EventArgs e)
        {
            if (_scanning)
            {
                CancelScanIfActive(false);
                PushPlan();
            }
            if (!_previewMode && _runtime == null) return;
            _debounce.Stop();
            SaveSettings();
            int initial = 0;
            for (int i = 0; i < _settings.Selected.Length; i++)
            {
                if (_settings.Selected[i]) { initial = i; break; }
            }

            bool changed = false;
            CalibrationForm dialog = new CalibrationForm(_runtime, _settings,
                delegate { return ++_revision; }, initial, _previewMode);
            try
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    int index = dialog.SelectedChannelIndex;
                    string order = dialog.ResultOrder;
                    _settings.Orders[index] = order;
                    _settings.Calibrated[index] = true;
                    _loading = true;
                    _cards[index].Order = order;
                    _cards[index].Calibrated = true;
                    _loading = false;
                    string suffix = _settings.Selected[index] ? "" : " 该通道目前未启用输出。";
                    AppendLog("逐路校色：" + LedChannel.Get(index).Name + " → " + order + "（实测）。" + suffix);
                    SaveAndPublish();
                    changed = true;
                }
                else
                {
                    AppendLog("已取消逐路校色，色序未改动。");
                }
            }
            finally
            {
                dialog.Dispose();
                if (!changed && !_previewMode && _runtime != null) PushPlan();
            }
        }

        // ---------------- Autostart ----------------
        private void OnAutostartClick(object sender, EventArgs e)
        {
            if (_previewMode)
            {
                AppendLog("界面预览不会修改系统启动项。");
                return;
            }
            if (_autostartBusy) return;
            _autostartBusy = true;
            _btnAutostart.Enabled = false;
            _btnAutostart.Text = "正在设置…";
            AppendLog("正在更新开机自启任务…");
            ThreadPool.QueueUserWorkItem(delegate
            {
                AutostartResult result;
                try { result = AutostartManager.Toggle(); }
                catch (Exception ex)
                {
                    result = new AutostartResult();
                    result.Success = false;
                    result.Enabled = false;
                    result.Message = "设置开机自启异常：" + ex.Message;
                }
                PostToUi(delegate
                {
                    _autostartBusy = false;
                    _btnAutostart.Enabled = true;
                    _btnAutostart.Text = result.Enabled ? "开机自启 · 开" : "开机自启 · 关";
                    AppendLog(result.Message);
                });
            });
        }

        // ---------------- Lifecycle and tray ----------------
        protected override void OnLoad(EventArgs e)
        {
            NativeWindowStyle.ApplyDarkTitleBar(Handle);
            base.OnLoad(e);
            if (_previewMode) return;
            try { _btnAutostart.Text = AutostartManager.IsEnabled() ? "开机自启 · 开" : "开机自启 · 关"; }
            catch { _btnAutostart.Text = "开机自启 · 关"; }
            _runtime = new LightingRuntime();
            _runtime.ConnectionChanged += RuntimeConnectionChanged;
            _runtime.Log += RuntimeLogMessage;
            AppendLog("MaxsunRgb " + BuildInfo.DisplayVersion + " · 统一色彩引擎已就绪。");
            // Publish the first plan and start I/O only after subscriptions exist,
            // so an early successful connection cannot be silently missed.
            _runtime.SetPlan(BuildPlan());
            _runtime.Start();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_startHidden && !_previewMode)
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    ShowInTaskbar = false;
                    Hide();
                });
            }
        }

        private void InitializeTray()
        {
            _trayMenu = new ContextMenuStrip();
            _trayMenu.BackColor = Theme.SurfaceRaised;
            _trayMenu.ForeColor = Theme.TextPrimary;
            _trayMenu.Renderer = new NightMenuRenderer();
            _trayMenu.Font = Theme.Font(10f, FontStyle.Regular);
            _trayMenu.ShowImageMargin = false;
            ToolStripMenuItem open = new ToolStripMenuItem("打开控制面板");
            open.Font = Theme.Font(10f, FontStyle.Bold);
            open.ForeColor = Theme.TextPrimary;
            open.Click += delegate { ShowFromTray(); };
            ToolStripMenuItem exit = new ToolStripMenuItem("退出 MaxsunRgb");
            exit.ForeColor = Theme.TextSecondary;
            exit.Click += delegate { _reallyExit = true; Close(); };
            _trayMenu.Items.Add(open);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(exit);

            try
            {
                _trayIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                _ownsTrayIcon = _trayIcon != null;
            }
            catch { }
            if (_trayIcon == null) _trayIcon = SystemIcons.Application;
            _tray = new NotifyIcon();
            _tray.Icon = _trayIcon;
            _tray.Text = "MaxsunRgb · 铭瑄灯控";
            _tray.ContextMenuStrip = _trayMenu;
            _tray.Visible = true;
            _tray.DoubleClick += delegate { ShowFromTray(); };
        }

        private void HideToTray()
        {
            Hide();
            ShowInTaskbar = false;
            if (_tray != null && !_trayHintShown)
            {
                _trayHintShown = true;
                _tray.ShowBalloonTip(2500, "MaxsunRgb 仍在后台运行", "灯光保持当前效果。双击托盘图标可打开面板，右键可退出。", ToolTipIcon.Info);
            }
        }

        private void ShowFromTray()
        {
            ShowInTaskbar = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            BringToFront();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _scanTimer.Stop();
            _debounce.Stop();
            if (!_loading) SaveSettings();
            if (!_reallyExit && !_previewMode && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                UnsubscribeRuntime();
                _scanTimer.Stop();
                _scanTimer.Dispose();
                _debounce.Stop();
                _debounce.Dispose();
                _tips.Dispose();
                if (_runtime != null)
                {
                    _runtime.Dispose();
                    _runtime = null;
                }
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                    _tray = null;
                }
                if (_trayMenu != null)
                {
                    _trayMenu.Dispose();
                    _trayMenu = null;
                }
                if (_ownsTrayIcon && _trayIcon != null) _trayIcon.Dispose();
                _trayIcon = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Rounded inset behind the read-only log text box.</summary>
    public sealed class InsetPanel : Panel
    {
        public InsetPanel()
        {
            BackColor = Theme.SurfaceInset;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Theme.Setup(e.Graphics);
            e.Graphics.Clear(Theme.Surface);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRound(e.Graphics, Theme.SurfaceInset, rect, Theme.S(11));
            Theme.StrokeRound(e.Graphics, Theme.BorderSoft, rect, Theme.S(11), 1f);
        }
    }
}
