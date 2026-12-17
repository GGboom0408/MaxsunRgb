using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MaxsunRgb
{
    public enum ButtonKind
    {
        Primary,
        Secondary,
        Ghost
    }

    /// <summary>Rounded, keyboard-focusable button drawn against a known parent surface.</summary>
    public class GradientButton : Control
    {
        private bool _hover;
        private bool _pressed;
        private ButtonKind _kind;

        public GradientButton(string text, ButtonKind kind, Color parentSurface)
        {
            Text = text;
            _kind = kind;
            BackColor = parentSurface;
            Font = Theme.Font(9.5f, FontStyle.Bold);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public ButtonKind Kind
        {
            get { return _kind; }
            set { _kind = value; Invalidate(); }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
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
            float inset = Theme.S(1.2f);
            RectangleF rect = new RectangleF(inset, inset, Width - inset * 2f, Height - inset * 2f);
            float radius = Math.Min(Theme.S(11), rect.Height / 2f);
            if (!Enabled)
            {
                Theme.FillRound(g, Theme.Mix(BackColor, Theme.SurfaceRaised, 0.55), rect, radius);
                Theme.StrokeRound(g, Theme.BorderSoft, rect, radius, 1f);
                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(rect), Theme.TextMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                return;
            }
            if (_kind == ButtonKind.Primary)
            {
                Color a = _pressed ? Color.FromArgb(43, 178, 215) : (_hover ? Color.FromArgb(105, 231, 255) : Theme.Accent);
                Color b = _pressed ? Color.FromArgb(66, 117, 232) : (_hover ? Color.FromArgb(111, 162, 255) : Theme.AccentBlue);
                if (!_pressed && _hover) Theme.DrawGlow(g, new RectangleF(rect.X - Theme.S(8), rect.Y - Theme.S(2), rect.Width + Theme.S(16), rect.Height + Theme.S(16)), Theme.Accent, 28);
                Theme.FillRoundLinear(g, rect, radius, a, b);
                Theme.StrokeRound(g, Color.FromArgb(100, 215, 244, 255), Inset(rect, 1f), radius - 1f, 1f);
                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(rect), Color.FromArgb(6, 20, 36),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else if (_kind == ButtonKind.Secondary)
            {
                Color fill = _pressed ? Theme.SurfaceInset : (_hover ? Color.FromArgb(32, 49, 81) : Theme.SurfaceRaised);
                Theme.FillRound(g, fill, rect, radius);
                Theme.StrokeRound(g, _hover ? Theme.A(Theme.Accent, 130) : Theme.Border, rect, radius, 1f);
                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(rect), _hover ? Theme.TextPrimary : Theme.TextSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            else
            {
                if (_hover || _pressed)
                    Theme.FillRound(g, Theme.A(Theme.Accent, _pressed ? 22 : 14), rect, radius);
                TextRenderer.DrawText(g, Text, Font, Rectangle.Round(rect), _hover ? Theme.TextPrimary : Theme.TextSecondary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (Focused)
                Theme.StrokeRound(g, Theme.A(Theme.TextPrimary, 170), Inset(rect, -1f), radius + 2f, 1.2f);
        }

        private static RectangleF Inset(RectangleF r, float amount)
        {
            return new RectangleF(r.X + amount, r.Y + amount, r.Width - amount * 2, r.Height - amount * 2);
        }
    }

    /// <summary>Connection status chip with a soft indicator LED.</summary>
    public sealed class StatusPill : Control
    {
        private bool _connected;
        private string _caption = "正在连接…";

        public StatusPill()
        {
            BackColor = Theme.Background;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Font = Theme.Font(8.75f, FontStyle.Bold);
            AccessibleRole = AccessibleRole.StatusBar;
        }

        public void SetStatus(bool connected, string caption)
        {
            _connected = connected;
            _caption = String.IsNullOrEmpty(caption) ? (connected ? "设备已连接" : "未连接") : caption;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            float radius = rect.Height / 2f;
            Color tone = _connected ? Theme.Success : Theme.Warning;
            Theme.FillRound(g, Theme.A(tone, _connected ? 20 : 16), rect, radius);
            Theme.StrokeRound(g, Theme.A(tone, _connected ? 95 : 75), rect, radius, 1f);
            float x = Theme.S(19);
            float y = rect.Height / 2f;
            float r = Theme.S(4);
            Theme.DrawGlow(g, new RectangleF(x - r * 2.6f, y - r * 2.6f, r * 5.2f, r * 5.2f), tone, _connected ? 130 : 80);
            using (SolidBrush b = new SolidBrush(tone)) g.FillEllipse(b, x - r, y - r, r * 2f, r * 2f);
            RectangleF text = new RectangleF(Theme.S(32), 0, Width - Theme.S(40), Height);
            TextRenderer.DrawText(g, _caption, Font, Rectangle.Round(text), _connected ? Color.FromArgb(151, 239, 208) : Color.FromArgb(255, 214, 150),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>An output port card. Each card owns its physical colour order and calibration mark.</summary>
    public sealed class ChannelCard : Control
    {
        private readonly int _index;
        private readonly ContextMenuStrip _menu;
        private bool _checked;
        private string _order;
        private bool _calibrated;
        private int _hover;
        private RectangleF _toggleRect;
        private RectangleF _dropRect;

        public event EventHandler ChannelCheckedChanged;
        public event EventHandler OrderChanged;

        public ChannelCard(int index)
        {
            _index = index;
            _order = LightingSettings.DefaultOrderFor(index);
            BackColor = Theme.Background;
            Font = Theme.Font(9f, FontStyle.Regular);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.CheckButton;
            AccessibleName = LedChannel.Get(index).Name + " 输出通道";

            _menu = new ContextMenuStrip();
            _menu.Font = Theme.Font(9.5f, FontStyle.Regular);
            _menu.BackColor = Theme.SurfaceRaised;
            _menu.ForeColor = Theme.TextPrimary;
            _menu.Renderer = new NightMenuRenderer();
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = false;
            _menu.Padding = new Padding(Theme.S(5));
            _menu.Opening += delegate
            {
                foreach (ToolStripItem item in _menu.Items)
                    item.Font = new Font(Theme.Font(9.5f, FontStyle.Regular), (String)(item.Tag) == _order ? FontStyle.Bold : FontStyle.Regular);
            };
            for (int i = 0; i < LedColorOrder.All.Length; i++)
            {
                string value = LedColorOrder.All[i];
                ToolStripMenuItem item = new ToolStripMenuItem(value + "    物理字节  " + value[0] + " · " + value[1] + " · " + value[2]);
                item.Tag = value;
                item.ForeColor = Theme.TextSecondary;
                item.Padding = new Padding(Theme.S(6), Theme.S(4), Theme.S(10), Theme.S(4));
                item.Click += OrderItemClick;
                _menu.Items.Add(item);
            }
        }

        public int ChannelIndex { get { return _index; } }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                EventHandler handler = ChannelCheckedChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public string Order
        {
            get { return _order; }
            set
            {
                string normalized = LedColorOrder.Normalize(value, LightingSettings.DefaultOrderFor(_index));
                if (_order == normalized) return;
                _order = normalized;
                Invalidate();
                EventHandler handler = OrderChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public bool Calibrated
        {
            get { return _calibrated; }
            set { if (_calibrated != value) { _calibrated = value; Invalidate(); } }
        }

        private void OrderItemClick(object sender, EventArgs e)
        {
            ToolStripItem item = sender as ToolStripItem;
            if (item != null) Order = item.Tag as String;
        }

        private static Color AccentFor(int index)
        {
            switch (index)
            {
                case 0: return Theme.Accent;
                case 1: return Theme.AccentViolet;
                case 2: return Theme.AccentPink;
                default: return Theme.Warning;
            }
        }

        private void LayoutRects()
        {
            _toggleRect = Theme.RF(260, 18, 46, 25);
            _dropRect = Theme.RF(167, 76, 142, 29);
        }

        protected override void OnResize(EventArgs e)
        {
            LayoutRects();
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            LayoutRects();
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);
            LedChannel channel = LedChannel.Get(_index);
            Color accent = AccentFor(_index);
            RectangleF rect = new RectangleF(0.8f, 0.8f, Width - 1.6f, Height - 1.6f);
            float radius = Theme.S(15);
            using (GraphicsPath path = Theme.RoundPath(rect, radius))
            {
                Color top = _checked ? Theme.Mix(Theme.SurfaceRaised, accent, 0.13) : Color.FromArgb(14, 23, 40);
                Color bottom = _checked ? Theme.Mix(Theme.Surface, accent, 0.035) : Color.FromArgb(12, 20, 35);
                using (LinearGradientBrush brush = new LinearGradientBrush(rect, top, bottom, 90f))
                    g.FillPath(brush, path);
            }
            if (_checked)
            {
                Color barA = accent;
                Color barB = Theme.Mix(accent, Theme.AccentBlue, 0.45);
                Theme.FillRoundLinear(g, Theme.RF(0.8f, 19, 3, 78), Theme.S(1.5f), barA, barB);
            }
            Theme.StrokeRound(g, _checked ? Theme.A(accent, _hover == 3 ? 150 : 105) : Theme.BorderSoft, rect, radius, _checked ? 1.35f : 1f);
            if (Focused) Theme.StrokeRound(g, Theme.A(Theme.TextPrimary, 170), new RectangleF(rect.X - 1.5f, rect.Y - 1.5f, rect.Width + 3, rect.Height + 3), radius + 2f, 1.2f);

            Theme.DrawText(g, channel.Name, Theme.Font(11.5f, FontStyle.Bold), _checked ? Theme.TextPrimary : Theme.TextSecondary,
                Theme.S(25), Theme.S(17), Theme.S(220), Theme.S(24), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            Theme.DrawText(g, channel.Subtitle, Theme.Font(8.25f, FontStyle.Regular), _checked ? Theme.TextMuted : Theme.A(Theme.TextMuted, 190),
                Theme.S(25), Theme.S(44), Theme.S(228), Theme.S(18), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            // Toggle track and thumb.
            float tr = _toggleRect.Height / 2f;
            if (_checked)
            {
                Theme.DrawGlow(g, new RectangleF(_toggleRect.X - Theme.S(8), _toggleRect.Y - Theme.S(6), _toggleRect.Width + Theme.S(16), _toggleRect.Height + Theme.S(12)), accent, 48);
                Theme.FillRoundLinear(g, _toggleRect, tr, Theme.Lighten(accent, _hover == 1 ? 0.12 : 0.0), Theme.AccentBlue);
            }
            else
            {
                Theme.FillRound(g, _hover == 1 ? Color.FromArgb(37, 54, 84) : Color.FromArgb(27, 41, 65), _toggleRect, tr);
                Theme.StrokeRound(g, _hover == 1 ? Theme.A(Theme.TextSecondary, 100) : Theme.Border, _toggleRect, tr, 1f);
            }
            float kr = Theme.S(8.3f);
            float kcx = _checked ? _toggleRect.Right - tr : _toggleRect.X + tr;
            float kcy = _toggleRect.Y + tr;
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(55, 0, 0, 0)))
                g.FillEllipse(shadow, kcx - kr + Theme.S(0.6f), kcy - kr + Theme.S(1.4f), kr * 2f, kr * 2f);
            using (SolidBrush knob = new SolidBrush(_checked ? Color.FromArgb(250, 253, 255) : Color.FromArgb(151, 170, 198)))
                g.FillEllipse(knob, kcx - kr, kcy - kr, kr * 2f, kr * 2f);
            if (_checked)
            {
                using (SolidBrush dot = new SolidBrush(Theme.A(Theme.AccentBlue, 105)))
                    g.FillEllipse(dot, kcx - Theme.S(2.1f), kcy - Theme.S(2.1f), Theme.S(4.2f), Theme.S(4.2f));
            }

            using (Pen line = new Pen(Theme.A(Theme.TextMuted, 34), 1f))
                g.DrawLine(line, Theme.S(24), Theme.S(68.5f), Width - Theme.S(24), Theme.S(68.5f));

            Theme.DrawText(g, "色序", Theme.Font(8.25f, FontStyle.Regular), Theme.TextMuted,
                Theme.S(24), Theme.S(81), Theme.S(32), Theme.S(18), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            Color badge = _calibrated ? Theme.Success : Theme.Warning;
            float bx = Theme.S(66), by = Theme.S(90);
            using (SolidBrush dot = new SolidBrush(Theme.A(badge, _checked ? 230 : 150))) g.FillEllipse(dot, bx - Theme.S(2.6f), by - Theme.S(2.6f), Theme.S(5.2f), Theme.S(5.2f));
            Theme.DrawText(g, _calibrated ? "已校准" : "建议值", Theme.Font(8.0f, FontStyle.Regular), Theme.A(badge, _checked ? 225 : 155),
                Theme.S(74), Theme.S(81), Theme.S(82), Theme.S(18), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            Color dropFill = _hover == 2 ? Color.FromArgb(32, 49, 81) : (_checked ? Theme.SurfaceInset : Color.FromArgb(12, 21, 38));
            Theme.FillRound(g, dropFill, _dropRect, Theme.S(9));
            Theme.StrokeRound(g, _hover == 2 ? Theme.A(accent, 150) : (_checked ? Theme.Border : Theme.BorderSoft), _dropRect, Theme.S(9), 1f);
            Theme.DrawText(g, _order, Theme.Latin(10f, FontStyle.Bold), _checked ? Theme.TextPrimary : Theme.TextSecondary,
                _dropRect.X + Theme.S(13), _dropRect.Y, _dropRect.Width - Theme.S(40), _dropRect.Height, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            float cx = _dropRect.Right - Theme.S(18), cy = _dropRect.Y + _dropRect.Height / 2f + Theme.S(1.5f);
            using (Pen chevron = new Pen(_hover == 2 || _checked ? Theme.TextSecondary : Theme.TextMuted, Math.Max(1.4f, Theme.S(1.4f))))
            {
                chevron.StartCap = LineCap.Round;
                chevron.EndCap = LineCap.Round;
                g.DrawLines(chevron, new[] { new PointF(cx - Theme.S(4), cy - Theme.S(2)), new PointF(cx, cy + Theme.S(2.3f)), new PointF(cx + Theme.S(4), cy - Theme.S(2)) });
            }
        }

        private int HitTest(Point point)
        {
            if (_toggleRect.Contains(point)) return 1;
            if (_dropRect.Contains(point)) return 2;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = HitTest(e.Location);
            if (hit != _hover) { _hover = hit; Invalidate(); }
            Cursor = hit == 0 ? Cursors.Default : Cursors.Hand;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover != 0) { _hover = 0; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Focus();
            base.OnMouseDown(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                int hit = HitTest(e.Location);
                if (hit == 1) Checked = !Checked;
                else if (hit == 2) ShowOrderMenu();
            }
            base.OnMouseClick(e);
        }

        private void ShowOrderMenu()
        {
            _menu.Show(this, new Point((int)_dropRect.X, (int)_dropRect.Bottom + Theme.S(4)));
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Space || keyData == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
            else if (e.KeyCode == Keys.Enter) { ShowOrderMenu(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _menu.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Dark toolstrip colors for the per-channel order chooser.</summary>
    public sealed class NightMenuRenderer : ToolStripProfessionalRenderer
    {
        public NightMenuRenderer() : base(new NightColorTable()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(Theme.SurfaceRaised);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen pen = new Pen(Theme.Border, 1f))
                e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected)
            {
                e.Graphics.Clear(e.Item.Bounds.Height > 0 ? Theme.SurfaceRaised : Theme.SurfaceRaised);
                return;
            }
            RectangleF r = new RectangleF(Theme.S(4), 1, e.Item.Width - Theme.S(8), e.Item.Height - 2);
            Theme.FillRound(e.Graphics, Theme.A(Theme.Accent, 30), r, Theme.S(7));
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? Theme.TextPrimary : Theme.TextSecondary;
            base.OnRenderItemText(e);
        }
    }

    public sealed class NightColorTable : ProfessionalColorTable
    {
        public override Color MenuItemSelected { get { return Theme.A(Theme.Accent, 30); } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color ToolStripDropDownBackground { get { return Theme.SurfaceRaised; } }
        public override Color ImageMarginGradientBegin { get { return Theme.SurfaceRaised; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.SurfaceRaised; } }
        public override Color ImageMarginGradientEnd { get { return Theme.SurfaceRaised; } }
    }

    /// <summary>Rounded surface used for right-hand cards.</summary>
    public sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            BackColor = Theme.Background;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(Parent == null ? Theme.Background : Parent.BackColor);
            RectangleF rect = new RectangleF(0.8f, 0.8f, Width - 1.6f, Height - 1.6f);
            Theme.FillRound(g, Theme.Surface, rect, Theme.S(19));
            Theme.StrokeRound(g, Theme.BorderSoft, rect, Theme.S(19), 1f);
        }
    }

    /// <summary>Segmented mode selector: 静态 / 呼吸 / 流光 / 关灯.</summary>
    public sealed class ModeTabs : Control
    {
        private static readonly string[] Labels = { "静态", "呼吸", "流光", "关灯" };
        private int _selected;
        private int _hover = -1;
        public event EventHandler SelectedIndexChanged;

        public ModeTabs()
        {
            BackColor = Theme.Surface;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            Font = Theme.Font(9.5f, FontStyle.Regular);
            AccessibleRole = AccessibleRole.PageTabList;
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set
            {
                int clamped = Math.Max(0, Math.Min(Labels.Length - 1, value));
                if (_selected == clamped) return;
                _selected = clamped;
                Invalidate();
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private RectangleF Inner
        {
            get { return new RectangleF(Theme.S(4), Theme.S(4), Width - Theme.S(8), Height - Theme.S(8)); }
        }

        private int IndexAt(Point p)
        {
            RectangleF inner = Inner;
            if (!inner.Contains(p)) return -1;
            float slice = inner.Width / Labels.Length;
            int i = (int)((p.X - inner.X) / slice);
            return Math.Max(0, Math.Min(Labels.Length - 1, i));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);
            RectangleF outer = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Theme.FillRound(g, Theme.SurfaceInset, outer, Theme.S(13));
            Theme.StrokeRound(g, Theme.BorderSoft, outer, Theme.S(13), 1f);
            RectangleF inner = Inner;
            float slice = inner.Width / Labels.Length;
            for (int i = 0; i < Labels.Length; i++)
            {
                RectangleF seg = new RectangleF(inner.X + i * slice + Theme.S(1.5f), inner.Y, slice - Theme.S(3), inner.Height);
                bool selected = i == _selected;
                if (selected)
                {
                    if (i == 3) Theme.FillRoundLinear(g, seg, Theme.S(9), Color.FromArgb(53, 70, 99), Color.FromArgb(40, 54, 82));
                    else Theme.FillRoundLinear(g, seg, Theme.S(9), Theme.Accent, Theme.AccentBlue);
                }
                else if (i == _hover)
                    Theme.FillRound(g, Color.FromArgb(24, 38, 63), seg, Theme.S(9));
                Color text = selected ? (i == 3 ? Theme.TextPrimary : Color.FromArgb(6, 20, 36)) : (i == _hover ? Theme.TextPrimary : Theme.TextSecondary);
                Font f = selected ? Theme.Font(9.5f, FontStyle.Bold) : Font;
                TextRenderer.DrawText(g, Labels[i], f, Rectangle.Round(seg), text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
            if (Focused) Theme.StrokeRound(g, Theme.A(Theme.TextPrimary, 150), outer, Theme.S(13), 1.2f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = IndexAt(e.Location);
            if (hit != _hover) { _hover = hit; Invalidate(); }
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { if (_hover != -1) { _hover = -1; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Focus(); int hit = IndexAt(e.Location); if (hit >= 0) SelectedIndex = hit; } base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) { SelectedIndex = (_selected + Labels.Length - 1) % Labels.Length; e.Handled = true; }
            else if (e.KeyCode == Keys.Right) { SelectedIndex = (_selected + 1) % Labels.Length; e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    /// <summary>Smooth custom brightness control that does not depend on the OS trackbar theme.</summary>
    public sealed class GlowSlider : Control
    {
        private int _value = 100;
        private bool _dragging;
        private int _hover = -1;
        public event EventHandler ValueChanged;

        public GlowSlider()
        {
            BackColor = Theme.Surface;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.Slider;
        }

        public int Value
        {
            get { return _value; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (_value == clamped) return;
                _value = clamped;
                Invalidate();
                EventHandler handler = ValueChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private float KnobX
        {
            get
            {
                float inset = Theme.S(10);
                return inset + (Width - inset * 2f) * (_value / 100f);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Theme.Setup(g);
            g.Clear(BackColor);
            float cy = Height / 2f;
            float inset = Theme.S(10);
            RectangleF track = new RectangleF(inset, cy - Theme.S(3.5f), Width - inset * 2f, Theme.S(7));
            float rr = track.Height / 2f;
            Theme.FillRound(g, Enabled ? Color.FromArgb(28, 43, 69) : Color.FromArgb(23, 35, 55), track, rr);
            Theme.StrokeRound(g, Enabled ? Theme.A(Theme.TextMuted, 45) : Theme.BorderSoft, track, rr, 1f);
            float kx = KnobX;
            if (Enabled && _value > 0)
            {
                RectangleF filled = new RectangleF(track.X, track.Y, Math.Max(track.Height, kx - track.X), track.Height);
                Theme.FillRoundLinear(g, filled, rr, Theme.Accent, Theme.AccentBlue);
            }
            Color knob = Enabled ? Theme.TextPrimary : Theme.TextMuted;
            if (Enabled)
                Theme.DrawGlow(g, new RectangleF(kx - Theme.S(27), cy - Theme.S(27), Theme.S(54), Theme.S(54)), _dragging || Focused ? Theme.Accent : Theme.AccentBlue, _dragging || Focused ? 120 : 65);
            float kr = Theme.S(_dragging || _hover == 0 ? 9.5f : 8.5f);
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(100, 0, 0, 0)))
                g.FillEllipse(shadow, kx - kr + Theme.S(0.5f), cy - kr + Theme.S(1.4f), kr * 2f, kr * 2f);
            using (SolidBrush fill = new SolidBrush(knob)) g.FillEllipse(fill, kx - kr, cy - kr, kr * 2f, kr * 2f);
            if (Enabled)
            {
                using (Pen ring = new Pen(Theme.AccentBlue, Theme.S(2.2f)))
                    g.DrawEllipse(ring, kx - kr + Theme.S(4.2f), cy - kr + Theme.S(4.2f), kr * 2f - Theme.S(8.4f), kr * 2f - Theme.S(8.4f));
            }
        }

        private void SetFromX(int x)
        {
            float inset = Theme.S(10);
            float ratio = (x - inset) / Math.Max(1f, Width - inset * 2f);
            Value = (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * 100.0);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && Enabled)
            {
                Focus();
                _dragging = true;
                Capture = true;
                SetFromX(e.X);
                Invalidate();
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hit = Math.Abs(e.X - KnobX) <= Theme.S(15) ? 0 : -1;
            if (hit != _hover) { _hover = hit; Invalidate(); }
            if (_dragging) SetFromX(e.X);
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (_dragging) { _dragging = false; Capture = false; Invalidate(); }
            base.OnMouseUp(e);
        }
        protected override void OnMouseLeave(EventArgs e) { if (_hover != -1) { _hover = -1; Invalidate(); } base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (!Enabled) { base.OnKeyDown(e); return; }
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) { Value--; e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) { Value++; e.Handled = true; }
            else if (e.KeyCode == Keys.PageDown) { Value -= 10; e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { Value += 10; e.Handled = true; }
            else if (e.KeyCode == Keys.Home) { Value = 0; e.Handled = true; }
            else if (e.KeyCode == Keys.End) { Value = 100; e.Handled = true; }
            base.OnKeyDown(e);
        }
    }
}
