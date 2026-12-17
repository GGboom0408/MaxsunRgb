using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MaxsunRgb
{
    /// <summary>
    /// Guided per-channel calibration. The dialog never saves or writes the
    /// device by itself: it only asks the runtime to emit one raw byte lane at
    /// a time, then returns the user's observed physical order to MainForm.
    /// </summary>
    public sealed class CalibrationForm : Form
    {
        private readonly LightingRuntime _runtime;
        private readonly LightingSettings _working;
        private readonly Func<long> _revisionProvider;
        private readonly bool _previewOnly;
        private readonly GradientButton[] _channelButtons = new GradientButton[LedChannel.All.Length];
        private readonly LaneColorOption[] _options = new LaneColorOption[3];
        private readonly ProbePanel _probe = new ProbePanel();
        private readonly Label _question = new Label();
        private readonly Label _help = new Label();
        private readonly Label _footer = new Label();
        private readonly GradientButton _btnRetry = new GradientButton("重新测试", ButtonKind.Secondary, Theme.Background);
        private readonly GradientButton _btnCancel = new GradientButton("取消", ButtonKind.Secondary, Theme.Background);
        private readonly GradientButton _btnSave = new GradientButton("保存校准", ButtonKind.Primary, Theme.Background);
        private char[] _observed = { '?', '?', '?' };
        private string _resultOrder;
        private int _channel;
        private int _lane;
        private bool _completed;
        private bool _started;

        public CalibrationForm(LightingRuntime runtime, LightingSettings settings,
            Func<long> revisionProvider, int initialChannel, bool previewOnly)
        {
            if (settings == null) throw new ArgumentNullException("settings");
            if (revisionProvider == null) throw new ArgumentNullException("revisionProvider");
            _runtime = runtime;
            _working = settings.Clone();
            _revisionProvider = revisionProvider;
            _previewOnly = previewOnly;
            _channel = Math.Max(0, Math.Min(LedChannel.All.Length - 1, initialChannel));
            BuildInterface();
            SelectChannel(_channel, false);
        }

        public int SelectedChannelIndex { get { return _channel; } }
        public string ResultOrder { get { return _resultOrder ?? String.Empty; } }

        private static void Place(Control control, int x, int y, int w, int h)
        {
            Rectangle bounds = Theme.R(x, y, w, h);
            control.SetBounds(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        }

        private static Label TextLabel(string text, float size, FontStyle style, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = false;
            label.BackColor = Theme.Background;
            label.ForeColor = color;
            label.Font = Theme.Font(size, style);
            label.UseMnemonic = false;
            return label;
        }

        private void BuildInterface()
        {
            SuspendLayout();
            Text = "逐路校色 · MaxsunRgb";
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = Theme.R(0, 0, 620, 570).Size;
            BackColor = Theme.Background;
            ForeColor = Theme.TextPrimary;
            Font = Theme.Font(9f, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            DoubleBuffered = true;

            Label title = TextLabel("逐路校色", 18f, FontStyle.Bold, Theme.TextPrimary);
            Place(title, 28, 20, 300, 36);
            Controls.Add(title);

            Label intro = TextLabel("下面的颜色以你机箱内实际亮起的灯光为准，程序不会替你猜。", 9.25f, FontStyle.Regular, Theme.TextSecondary);
            Place(intro, 28, 58, 564, 24);
            Controls.Add(intro);

            Label step = TextLabel("第一步  ·  选择要点亮的灯带", 9f, FontStyle.Bold, Theme.Accent);
            Place(step, 28, 96, 564, 18);
            Controls.Add(step);

            for (int i = 0; i < _channelButtons.Length; i++)
            {
                GradientButton button = new GradientButton(LedChannel.Get(i).Name, ButtonKind.Secondary, Theme.Background);
                button.Font = Theme.Font(9f, FontStyle.Bold);
                button.AccessibleName = "校色灯带 " + LedChannel.Get(i).Name;
                Place(button, 28 + i * 143, 118, 133, 38);
                int index = i;
                button.Click += delegate { SelectChannel(index, true); };
                _channelButtons[i] = button;
                Controls.Add(button);
            }

            Place(_probe, 28, 174, 564, 88);
            Controls.Add(_probe);

            _question.Text = "实际亮起的颜色是？";
            _question.AutoSize = false;
            _question.BackColor = Theme.Background;
            _question.ForeColor = Theme.TextPrimary;
            _question.Font = Theme.Font(13f, FontStyle.Bold);
            Place(_question, 28, 282, 564, 32);
            Controls.Add(_question);

            _options[0] = new LaneColorOption("红色", 'R', Color.FromArgb(244, 86, 102));
            _options[1] = new LaneColorOption("绿色", 'G', Color.FromArgb(62, 210, 148));
            _options[2] = new LaneColorOption("蓝色", 'B', Color.FromArgb(84, 150, 255));
            for (int i = 0; i < _options.Length; i++)
            {
                LaneColorOption option = _options[i];
                Place(option, 28 + i * 190, 324, 178, 76);
                option.Click += delegate { Observe(option.Letter); };
                Controls.Add(option);
            }

            _help.Text = "某一路全灭或颜色异常？请切换其他灯带重试。按 Esc 可随时放弃，原灯效会自动恢复。";
            _help.AutoSize = false;
            _help.BackColor = Theme.Background;
            _help.ForeColor = Theme.TextMuted;
            _help.Font = Theme.Font(8.75f, FontStyle.Regular);
            _help.TextAlign = ContentAlignment.MiddleLeft;
            Place(_help, 28, 413, 564, 36);
            Controls.Add(_help);

            Panel divider = new Panel();
            divider.BackColor = Theme.BorderSoft;
            Place(divider, 28, 466, 564, 1);
            Controls.Add(divider);

            _footer.Text = "每次只驱动一种原始颜色；三路都确认后才会给出色序建议。";
            _footer.AutoSize = false;
            _footer.BackColor = Theme.Background;
            _footer.ForeColor = Theme.TextSecondary;
            _footer.Font = Theme.Font(8.5f, FontStyle.Regular);
            _footer.TextAlign = ContentAlignment.MiddleLeft;
            Place(_footer, 28, 494, 430, 40);
            Controls.Add(_footer);

            Place(_btnRetry, 188, 494, 122, 40);
            _btnRetry.Visible = false;
            _btnRetry.Click += delegate { RestartCurrentChannel(); };
            Controls.Add(_btnRetry);

            Place(_btnCancel, 472, 494, 120, 40);
            _btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(_btnCancel);

            Place(_btnSave, 442, 494, 150, 40);
            _btnSave.Visible = false;
            _btnSave.Click += delegate { SaveResult(); };
            Controls.Add(_btnSave);

            ResumeLayout(false);
        }

        private void SelectChannel(int index, bool apply)
        {
            _channel = Math.Max(0, Math.Min(_channelButtons.Length - 1, index));
            for (int i = 0; i < _channelButtons.Length; i++)
                _channelButtons[i].Kind = i == _channel ? ButtonKind.Primary : ButtonKind.Secondary;
            _observed = new char[] { '?', '?', '?' };
            _resultOrder = null;
            _lane = 0;
            EnterProbeView();
            if (apply) ApplyProbe();
        }

        private void RestartCurrentChannel()
        {
            _observed = new char[] { '?', '?', '?' };
            _resultOrder = null;
            _lane = 0;
            EnterProbeView();
            ApplyProbe();
        }

        private void EnterProbeView()
        {
            _completed = false;
            _probe.SetProbe(_lane);
            _question.Text = "实际亮起的颜色是？";
            for (int i = 0; i < _options.Length; i++) _options[i].Visible = true;
            _help.Text = "某一路全灭或颜色异常？请切换其他灯带重试。按 Esc 可随时放弃，原灯效会自动恢复。";
            _footer.Visible = true;
            _btnRetry.Visible = false;
            _btnSave.Visible = false;
            _btnCancel.Text = "取消";
            Place(_btnCancel, 472, 494, 120, 40);
        }

        private void ApplyProbe()
        {
            if (_runtime != null && !_previewOnly)
            {
                long revision = _revisionProvider();
                LightingPlan plan = _working.ToPlan(revision);
                plan.Effect = LightingEffect.LaneProbe;
                plan.ProbeChannel = _channel;
                plan.ProbeLane = _lane;
                plan.Brightness = 100;
                plan.Revision = revision;
                _runtime.SetPlan(plan);
            }
            else
            {
                _revisionProvider();
            }
        }

        private void Observe(char color)
        {
            if (_completed || _observed[_lane] != '?') return;
            _observed[_lane] = color;
            if (_lane < 2)
            {
                _lane++;
                _probe.SetProbe(_lane);
                ApplyProbe();
                return;
            }
            _resultOrder = new string(_observed);
            _completed = true;
            _probe.ShowResult(_resultOrder);
            _question.Text = "校准完成  ·  已为该通道匹配色序";
            for (int i = 0; i < _options.Length; i++) _options[i].Visible = false;
            _help.Text = "色序表示三个物理字节依次对应的颜色。保存后只更新当前通道，其他灯带不受影响。";
            _footer.Visible = false;
            _btnSave.Visible = true;
            _btnRetry.Visible = true;
            _btnCancel.Text = "放弃";
            Place(_btnCancel, 320, 494, 112, 40);
            _btnSave.Focus();
        }

        private void SaveResult()
        {
            if (!_completed || String.IsNullOrEmpty(_resultOrder) || _resultOrder.Length != 3) return;
            _working.Orders[_channel] = _resultOrder;
            _working.Calibrated[_channel] = true;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (_started) return;
            _started = true;
            ApplyProbe();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeWindowStyle.ApplyDarkTitleBar(Handle);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }
    }

    /// <summary>Colour-named response tile; the name and swatch describe the observed light.</summary>
    public sealed class LaneColorOption : Control
    {
        private readonly Color _swatch;
        private bool _hover;
        private bool _pressed;

        public readonly char Letter;
        private readonly string _label;

        public LaneColorOption(string label, char letter, Color swatch)
        {
            _label = label;
            Letter = letter;
            _swatch = swatch;
            BackColor = Theme.Background;
            Font = Theme.Font(10.5f, FontStyle.Bold);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.RadioButton;
            AccessibleName = "实际看到" + label;
            AccessibleDescription = "选择后程序会点亮下一个原始颜色。";
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { Focus(); _pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { _pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);
            RectangleF rect = new RectangleF(Theme.S(1), Theme.S(1), Width - Theme.S(2), Height - Theme.S(2));
            Color fill = _pressed ? Theme.SurfaceInset : (_hover ? Theme.Mix(Theme.SurfaceRaised, _swatch, 0.09) : Theme.Surface);
            Theme.FillRound(g, fill, rect, Theme.S(15));
            Theme.StrokeRound(g, _hover ? Theme.A(_swatch, 205) : Theme.BorderSoft, rect, Theme.S(15), _hover ? 1.4f : 1f);

            float cx = Theme.S(33);
            float cy = Height / 2f;
            float radius = Theme.S(12);
            Theme.DrawGlow(g, new RectangleF(cx - radius * 1.85f, cy - radius * 1.85f, radius * 3.7f, radius * 3.7f), _swatch, _hover ? 115 : 70);
            using (SolidBrush brush = new SolidBrush(_swatch)) g.FillEllipse(brush, cx - radius, cy - radius, radius * 2f, radius * 2f);
            using (Pen rim = new Pen(Color.FromArgb(120, 255, 255, 255), Theme.S(1.2f)))
                g.DrawEllipse(rim, cx - radius + Theme.S(3), cy - radius + Theme.S(3), radius * 2f - Theme.S(6), radius * 2f - Theme.S(6));

            Rectangle textRect = new Rectangle(Theme.S(55), 0, Width - Theme.S(71), Height);
            TextRenderer.DrawText(g, _label, Font, textRect, _hover ? Theme.TextPrimary : Color.FromArgb(226, 236, 250),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            if (Focused) Theme.StrokeRound(g, Theme.A(Theme.TextPrimary, 160), rect, Theme.S(15), 1.3f);
        }
    }

    /// <summary>Displays which raw lane is being driven without suggesting a colour.</summary>
    public sealed class ProbePanel : Control
    {
        private int _lane;
        private bool _completed;
        private string _result = String.Empty;

        public ProbePanel()
        {
            BackColor = Theme.Background;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.StatusBar;
        }

        public void SetProbe(int lane)
        {
            _lane = Math.Max(0, Math.Min(2, lane));
            _completed = false;
            _result = String.Empty;
            AccessibleName = "正在探测原始字节 " + (_lane + 1) + "，共 3 路";
            Invalidate();
        }

        public void ShowResult(string order)
        {
            _completed = true;
            _result = order ?? String.Empty;
            AccessibleName = "校准完成，实测色序 " + _result;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);
            RectangleF rect = new RectangleF(Theme.S(0.8f), Theme.S(0.8f), Width - Theme.S(1.6f), Height - Theme.S(1.6f));
            Theme.FillRoundLinear(g, rect, Theme.S(18), Color.FromArgb(22, 36, 62), Color.FromArgb(17, 27, 48));
            Theme.StrokeRound(g, _completed ? Theme.A(Theme.Success, 105) : Theme.A(Theme.AccentBlue, 92), rect, Theme.S(18), 1.15f);

            float cx = Theme.S(57);
            float cy = Height / 2f;
            float radius = Theme.S(24);
            RectangleF orb = new RectangleF(cx - radius, cy - radius, radius * 2f, radius * 2f);
            Color tone = _completed ? Theme.Success : Theme.Accent;
            Theme.DrawGlow(g, new RectangleF(cx - radius * 1.9f, cy - radius * 1.9f, radius * 3.8f, radius * 3.8f), tone, _completed ? 96 : 82);
            using (SolidBrush fill = new SolidBrush(_completed ? Theme.Success : Color.FromArgb(32, 106, 144))) 
                g.FillEllipse(fill, orb);
            Theme.StrokeRound(g, _completed ? Color.FromArgb(110, 255, 255, 255) : Theme.A(Theme.Accent, 175), orb, radius, Theme.S(1.4f));

            if (_completed)
            {
                using (Pen check = new Pen(Color.FromArgb(7, 35, 38), Theme.S(3.1f)))
                {
                    check.StartCap = LineCap.Round;
                    check.EndCap = LineCap.Round;
                    check.LineJoin = LineJoin.Round;
                    PointF[] points =
                    {
                        new PointF(cx - Theme.S(10), cy + Theme.S(0.5f)),
                        new PointF(cx - Theme.S(3), cy + Theme.S(7.5f)),
                        new PointF(cx + Theme.S(11), cy - Theme.S(8))
                    };
                    g.DrawLines(check, points);
                }
                using (Font captionFont = Theme.Font(9.5f, FontStyle.Bold))
                    Theme.DrawText(g, "实测色序", captionFont, Theme.TextSecondary, Theme.S(106), Theme.S(14), Theme.S(230), Theme.S(22));
                using (Font orderFont = Theme.Latin(25f, FontStyle.Bold))
                    Theme.DrawText(g, _result, orderFont, Theme.TextPrimary, Theme.S(105), Theme.S(31), Theme.S(220), Theme.S(46));
                using (Font badgeFont = Theme.Font(9f, FontStyle.Bold))
                    Theme.DrawText(g, "已匹配", badgeFont, Theme.Success, Width - Theme.S(134), Theme.S(31), Theme.S(104), Theme.S(25),
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
            else
            {
                using (Font numberFont = Theme.Latin(15f, FontStyle.Bold))
                    Theme.DrawText(g, (_lane + 1).ToString(), numberFont, Color.FromArgb(5, 23, 38), cx - radius, cy - radius,
                        radius * 2f, radius * 2f, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                using (Font captionFont = Theme.Font(12f, FontStyle.Bold))
                    Theme.DrawText(g, "原始字节 " + (_lane + 1), captionFont, Theme.TextPrimary, Theme.S(106), Theme.S(18), Theme.S(300), Theme.S(26));
                using (Font detailFont = Theme.Font(8.5f, FontStyle.Regular))
                    Theme.DrawText(g, "仅驱动这一路，请以灯带实际发光为准。", detailFont, Theme.TextSecondary,
                        Theme.S(106), Theme.S(47), Theme.S(350), Theme.S(20));
                using (Font progressFont = Theme.Latin(11f, FontStyle.Bold))
                    Theme.DrawText(g, (_lane + 1) + " / 3", progressFont, Theme.Accent, Width - Theme.S(94), Theme.S(30), Theme.S(64), Theme.S(26),
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
